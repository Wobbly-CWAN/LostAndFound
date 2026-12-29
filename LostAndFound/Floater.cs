using HarmonyLib;
using ModdingToolkit;
using UnityEngine;

namespace LostAndFound
{
    /// <summary>Stops the game's water delete and holds counted items at the surface with our own force.</summary>
    internal static class Floater
    {
        private const string ClaimReason = "floating a lost item";

        /// <summary>The water patch group.</summary>
        internal static void Install(PatchGroup g)
        {
            g.Patch(g.Method(typeof(DynamicObject), "OnEnteredWater", typeof(Water), typeof(Collider)),
                prefix: new HarmonyMethod(typeof(Floater), nameof(EnteredWaterPrefix)));
            g.Patch(g.Method(typeof(DynamicObject), "OnExitedWater", typeof(Water), typeof(Collider)),
                postfix: new HarmonyMethod(typeof(Floater), nameof(ExitedWaterPostfix)));
            g.Patch(g.Method(typeof(DynamicObject), "OnEnteredWaterMask", typeof(WaterMask), typeof(Collider)),
                postfix: new HarmonyMethod(typeof(Floater), nameof(EnteredMaskPostfix)));
            g.Patch(g.Method(typeof(DynamicObject), "OnExitedWaterMask", typeof(WaterMask), typeof(Collider)),
                postfix: new HarmonyMethod(typeof(Floater), nameof(ExitedMaskPostfix)));
        }

        private static void EnteredWaterPrefix(DynamicObject __instance, Water __0) =>
            ModSafe.Run(Plugin.Instance, "water entry", () =>
            {
                var record = Plugin.Active ? (Tracker.Of(__instance) ?? Tracker.RecordNow(__instance)) : null;
                if (record == null) return;
                // Before the game reads it, on every entry, and never back to false.
                __instance.SetOverrideDestroyInWater(true);
                if (__0) record.Waters.Add(__0);
            });

        private static void ExitedWaterPostfix(DynamicObject __instance, Water __0) =>
            ModSafe.Run(Plugin.Instance, "water exit", () => { if (Plugin.Active) Tracker.Of(__instance)?.Waters.Remove(__0); });

        private static void EnteredMaskPostfix(DynamicObject __instance) => SetMask(__instance, true);

        private static void ExitedMaskPostfix(DynamicObject __instance) => SetMask(__instance, false);

        private static void SetMask(DynamicObject item, bool inMask) =>
            ModSafe.Run(Plugin.Instance, "water mask", () =>
            {
                var record = Plugin.Active ? Tracker.Of(item) : null;
                if (record != null) record.InMask = inMask;
            });

        /// <summary>One physics step's lift for every item in a live water.</summary>
        internal static void Step()
        {
            System.Collections.Generic.List<Record> failed = null;
            foreach (var record in Tracker.ByItem.Values)
            {
                // Most items are dry: no closure for them.
                if (record.Waters.Count == 0 && record.Claim == null)
                {
                    record.Wet = false;
                    continue;
                }
                if (!ModSafe.Run(Plugin.Instance, "floating", () => Float(record)))
                    (failed ?? (failed = new System.Collections.Generic.List<Record>())).Add(record);
            }
            if (failed != null)
                foreach (var record in failed) ModSafe.Run(Plugin.Instance, "item give up", () => Tracker.GiveUp(record));
        }

        private static void Float(Record record)
        {
            record.Wet = false;
            var push = default(FloatPush);
            if (record.Item && !record.Dying && !record.Parked && record.Waters.Count > 0) push = Push(record);
            if (push.Share <= 0)
            {
                record.DisposeClaim();
                return;
            }
            if (record.Claim == null || !record.Claim.Open)
                record.Claim = ModPhysics.Claim(Plugin.Instance, record.Body, ClaimReason);
            record.Body.AddForce(Vector(push.Acceleration), ForceMode.Acceleration);
            record.Body.AddTorque(Vector(push.AngularAcceleration), ForceMode.Acceleration);
            record.Wet = push.Share >= Tuning.WetShare;
        }

        // Nothing to apply (Share 0) with no live water or a reason to leave the item alone.
        private static FloatPush Push(Record record)
        {
            record.Waters.RemoveWhere(water => !water);
            float surface = float.NegativeInfinity;
            foreach (var water in record.Waters)
                if (Game.WaterLive(water)) surface = Mathf.Max(surface, Game.SurfaceOf(water));
            var body = record.Body;
            if (float.IsNegativeInfinity(surface) || body.isKinematic || record.InMask || record.Item.HasGrabbers()
                || !Game.SquareLoaded(record.Position))
                return default;
            if (ModPhysics.IsClaimed(body, out var by, out _) && by != Plugin.Instance) return default;
            return FloatMath.Step(surface, body.worldCenterOfMass.y, record.Half, V(body.velocity), V(body.angularVelocity),
                -Physics.gravity.y);
        }

        private static V3 V(Vector3 v) => new V3(v.x, v.y, v.z);

        private static Vector3 Vector(V3 v) => new Vector3((float)v.X, (float)v.Y, (float)v.Z);
    }
}
