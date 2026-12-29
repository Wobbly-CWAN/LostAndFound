using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace LostAndFound
{
    /// <summary>A kill barrier doesn't destroy a managed item: it is put on dry ground.</summary>
    internal static class Barrier
    {
        private static FieldInfo destroysProps;

        private sealed class Waiting
        {
            internal Record Record;
            internal Vector3 Contact;
            internal bool WasKinematic;
        }

        private static readonly Queue<Waiting> Queue = new Queue<Waiting>();

        /// <summary>The barrier patch group.</summary>
        internal static void Install(PatchGroup g)
        {
            destroysProps = g.Field(typeof(DestroyBarrier), "bDestroyProps");
            g.Patch(g.Method(typeof(DestroyBarrier), "OnTriggerEnter", typeof(Collider)),
                prefix: new HarmonyMethod(typeof(Barrier), nameof(Prefix)));
        }

        // False skips the game's method, its SetActive(false) included.
        private static bool Prefix(DestroyBarrier __instance, Collider __0) =>
            ModSafe.Get(Plugin.Instance, "kill barrier", () =>
            {
                if (!Plugin.Active || __0.isTrigger) return true;
                var record = Tracker.Of(Game.BarrierTarget(__0));
                if (record == null || record.Dying || !record.Managed || !(bool)destroysProps.GetValue(__instance)) return true;
                Add(record);
                return false;
            }, true);

        // An item has several colliders, and they keep hitting while it waits.
        private static void Add(Record record)
        {
            foreach (var waiting in Queue)
                if (waiting.Record == record) return;
            Queue.Enqueue(new Waiting { Record = record, Contact = record.Position, WasKinematic = record.Body.isKinematic });
            record.Body.isKinematic = true;
        }

        /// <summary>At most one rescue each frame.</summary>
        internal static void Step()
        {
            while (Queue.Count > 0)
            {
                var waiting = Queue.Dequeue();
                var record = waiting.Record;
                // Gone, or given up on, since it hit.
                if (!record.Item) continue;
                // Parked meanwhile: the park gives it back.
                if (record.Parked) record.ParkKinematic = waiting.WasKinematic;
                else record.Body.isKinematic = waiting.WasKinematic;
                if (record.Dying || Tracker.Of(record.Item) != record) continue;
                if (!ModSafe.Run(Plugin.Instance, "rescue", () => Rescue(record, waiting.Contact)))
                    ModSafe.Run(Plugin.Instance, "item give up", () => Tracker.GiveUp(record));
                // Given up on: the barrier's own end for it, which also lets a marked item respawn.
                ModSafe.Run(Plugin.Instance, "barrier destroy", () =>
                {
                    var item = record.Item;
                    if (!item || record.Dying || Tracker.Of(item) == record) return;
                    var net = item.networkObject;
                    if (net == null) return;
                    net.Destroy();
                    item.gameObject.SetActive(false);
                });
                return;
            }
        }

        private static void Rescue(Record record, Vector3 contact)
        {
            record.ReturnedAt = 0;
            // A second hit soon after a rescue goes straight home.
            bool again = Time.time - record.LastRescue <= Tuning.BarrierLoop;
            if (again || !ShoreSearch.Find(contact, record, out var point))
            {
                Tracker.GoHome(record, again ? "barrier, second hit" : "barrier, no dry ground");
                return;
            }
            var name = Game.NameOf(record.Item);
            Mover.Place(record, point);
            Plugin.LogLines.LogInfo($"{name}: rescued from {contact} to {point}, search step {ShoreSearch.LastStep}");
            record.Rescued = true;
            record.LastRescue = Time.time;
            Tracker.Tell(Texts.Rescued(name));
        }

        /// <summary>Switched off: give the waiting items their physics back.</summary>
        internal static void TurnOff()
        {
            foreach (var waiting in Queue)
            {
                var record = waiting.Record;
                if (!record.Item) continue;
                if (record.Parked) record.ParkKinematic = waiting.WasKinematic;
                else record.Body.isKinematic = waiting.WasKinematic;
            }
            Clear();
        }

        internal static void Clear() => Queue.Clear();
    }
}
