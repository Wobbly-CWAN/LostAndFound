using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;

namespace LostAndFound
{
    /// <summary>The records of the counted items, and what happens to each as time passes.</summary>
    internal static class Tracker
    {
        internal static readonly Dictionary<int, Record> ByItem = new Dictionary<int, Record>();

        /// <summary>Records of items that are gone, for a respawn that loads a few frames late.</summary>
        internal static readonly Dictionary<int, (Record record, float since)> Graves = new Dictionary<int, (Record, float)>();

        internal static readonly Queue<DynamicObject> Fresh = new Queue<DynamicObject>();

        /// <summary>Items given up on: left to the game's rules until the world goes.</summary>
        internal static readonly HashSet<int> Ignored = new HashSet<int>();

        internal static readonly List<Record> DyingNow = new List<Record>();

        private static float lastDecide;

        // The queue holds a sweep of the world, whose items may be in water already.
        private static bool sweeping;

        /// <summary>The origin patch group: how the tracker hears of items.</summary>
        internal static void Install(PatchGroup g)
        {
            g.Patch(g.Method(typeof(DynamicObject), "NetworkStart", typeof(HawkNetworkObject)),
                postfix: new HarmonyMethod(typeof(Tracker), nameof(NetworkStartPostfix)));
            g.Patch(g.Method(typeof(WorldDynamicObject), "OnReplacement", typeof(HawkNetworkObject)),
                postfix: new HarmonyMethod(typeof(Tracker), nameof(OnReplacementPostfix)));
            g.Patch(g.Method(typeof(DynamicObject), "OnPlayerArmGrab", typeof(PlayerCharacter), typeof(RagdollHandJoint)),
                postfix: new HarmonyMethod(typeof(Tracker), nameof(GrabPostfix)));
            g.Patch(g.Method(typeof(DynamicObject), "OnPlayerArmRelease", typeof(PlayerCharacter), typeof(RagdollHandJoint)),
                postfix: new HarmonyMethod(typeof(Tracker), nameof(ReleasePostfix)));
        }

        private static void NetworkStartPostfix(DynamicObject __instance) =>
            ModSafe.Run(Plugin.Instance, "item spawn", () => { if (Plugin.Active) Fresh.Enqueue(__instance); });

        private static void OnReplacementPostfix(WorldDynamicObject __instance, HawkNetworkObject __0) =>
            ModSafe.Run(Plugin.Instance, "item replacement", () => { if (Plugin.Active) Moved(__instance, __0); });

        private static void GrabPostfix(DynamicObject __instance) =>
            ModSafe.Run(Plugin.Instance, "item grab", () => { if (Plugin.Active) Grabbed(__instance); });

        private static void ReleasePostfix(DynamicObject __instance) =>
            ModSafe.Run(Plugin.Instance, "item release", () => { if (Plugin.Active) Released(__instance); });

        /// <summary>The record of an item, null if it has none.</summary>
        internal static Record Of(DynamicObject item) =>
            item && ByItem.TryGetValue(item.GetInstanceID(), out var record) ? record : null;

        internal static void Tick()
        {
            float now = Time.time;
            Keep.SweepLeaving();
            FinishDying();
            Drain(now);
            Bury(now);
            if (now - lastDecide < Tuning.DecideEvery) return;
            float dt = lastDecide > 0 ? now - lastDecide : 0;
            lastDecide = now;
            if (ByItem.Count == 0) return;
            var players = Game.PlayerPositions();
            foreach (var record in ByItem.Values.ToArray())
            {
                if (!record.Item || record.Dying) continue;
                if (!ModSafe.Run(Plugin.Instance, "item tick", () => Decide(record, players, now, dt)))
                    ModSafe.Run(Plugin.Instance, "item give up", () => GiveUp(record));
            }
        }

        // The second step of destroying an item: its respawn mark is gone by the frame after the first.
        private static void FinishDying()
        {
            for (int i = DyingNow.Count - 1; i >= 0; i--)
            {
                var record = DyingNow[i];
                if (Time.frameCount <= record.DyingFrame) continue;
                DyingNow.RemoveAt(i);
                ByItem.Remove(record.Id);
                ModSafe.Run(Plugin.Instance, "item destroy", () => { if (record.Item) record.Item.networkObject.Destroy(); });
            }
        }

        private static void Drain(float now)
        {
            while (Fresh.Count > 0)
            {
                var item = Fresh.Dequeue();
                ModSafe.Run(Plugin.Instance, "item record", () =>
                {
                    var record = Add(item, now);
                    if (record == null || !sweeping) return;
                    // No new entry call comes for a water it is already in.
                    Mover.ReadWater(record);
                    if (record.Waters.Count > 0) record.Item.SetOverrideDestroyInWater(true);
                });
            }
            sweeping = false;
        }

        /// <summary>The record of an item still in the queue, made on the spot. Null for any other.</summary>
        internal static Record RecordNow(DynamicObject item)
        {
            if (!Fresh.Contains(item)) return null;
            Add(item, Time.time);
            return Of(item);
        }

        // The record it made, null for none.
        private static Record Add(DynamicObject item, float now)
        {
            if (!item) return null;
            int id = item.GetInstanceID();
            if (Ignored.Contains(id) || ByItem.ContainsKey(id) || !Game.Counts(item)) return null;
            var world = item.GetComponent<WorldDynamicObject>();
            var body = item.GetRigidbody();
            if (!world || !body) return null;

            var record = new Record { Id = id };
            Bind(record, item, world, body);
            record.Origin = record.Position;
            record.Spawn = record.Origin;
            record.OriginTurn = body.transform.rotation;
            record.FromScene = Game.IsSceneObject(item);
            if (record.FromScene) record.OriginScene = item.gameObject.scene;
            record.OriginSafe = SafeOrigin(record.Origin);
            record.OriginAreaPath = Game.AreaPathAt(record.Origin);
            ByItem[id] = record;
            if (record.FromScene && Game.IsOriginal(world)) Twins.Find(record);
            return record;
        }

        private static void Bind(Record record, DynamicObject item, WorldDynamicObject world, Rigidbody body)
        {
            record.Id = item.GetInstanceID();
            record.Item = item;
            record.World = world;
            record.Body = body;
            record.AssetId = Game.AssetId(item);
            record.Name = Game.NameOf(item);
            record.Half = Game.HeightOf(item) / 2;
        }

        // Not over water, and ground within 5 m below. The ray starts a little up: an origin can lie on the ground itself.
        private static bool SafeOrigin(Vector3 origin) =>
            ModWorld.WaterDepth(origin) <= 0
            && Physics.Raycast(origin + Vector3.up * 0.3f, Vector3.down, 5.3f, Game.GroundMask, QueryTriggerInteraction.Ignore);

        /// <summary>The game swapped or respawned an item: the record goes to the new object.</summary>
        private static void Moved(WorldDynamicObject oldWorld, HawkNetworkObject replacement)
        {
            var behaviour = replacement?.GetNetworkBehaviour();
            var fresh = behaviour ? behaviour.GetComponent<DynamicObject>() : null;
            if (!fresh) return;

            // By reference: the old object may be destroyed already.
            Record old = ByItem.Values.FirstOrDefault(r => ReferenceEquals(r.World, oldWorld));
            if (old != null) ByItem.Remove(old.Id);
            else
            {
                foreach (var grave in Graves.ToArray())
                {
                    if (!ReferenceEquals(grave.Value.record.World, oldWorld)) continue;
                    old = grave.Value.record;
                    Graves.Remove(grave.Key);
                    break;
                }
            }
            if (old == null) return;

            var world = fresh.GetComponent<WorldDynamicObject>();
            var body = fresh.GetRigidbody();
            if (!world || !body) return;

            bool fromScene = old.FromScene || (old.Item && Game.IsSceneObject(old.Item));
            old.DisposeClaim();
            DyingNow.Remove(old);
            var record = new Record
            {
                Origin = old.Origin,
                Spawn = old.Spawn,
                OriginTurn = old.OriginTurn,
                OriginSafe = old.OriginSafe,
                OriginScene = old.OriginScene,
                OriginAreaPath = old.OriginAreaPath,
                AreaPath = old.AreaPath,
                TrailAreaPath = old.TrailAreaPath,
                Trail = old.Trail,
                Clock = old.Clock,
                Rescued = old.Rescued,
                FromScene = fromScene,
            };
            Bind(record, fresh, world, body);
            record.LastSeen = old.LastSeen;
            // The hand takes hold of the new object before this runs, when it had no record yet.
            if (fresh.HasGrabbers()) record.Rescued = false;
            ByItem[record.Id] = record;
        }

        private static void Grabbed(DynamicObject item)
        {
            var record = Of(item);
            if (record == null) return;
            record.Rescued = false;
            record.ReturnedAt = 0;
            record.DisposeClaim();
            Keep.Unpark(record);
        }

        // Nothing depends on a release. The patch stays, so the origin group doesn't change.
        private static void Released(DynamicObject item)
        {
        }

        private static void Bury(float now)
        {
            List<Record> gone = null;
            foreach (var record in ByItem.Values)
                if (!record.Item && !record.Dying) (gone ?? (gone = new List<Record>())).Add(record);
            if (gone != null)
                foreach (var record in gone)
                {
                    if (record.Kept)
                        Plugin.LogLines.LogInfo($"{record.Name}: gone, and not by this mod; last seen at {record.LastSeen}, clock {record.Clock:F0}, parked {record.Parked}, "
                                                + $"from scene {record.FromScene}, its square loaded {Game.SquareLoaded(record.LastSeen)}, players {string.Join(" ", Game.PlayerPositions())}");
                    record.DisposeClaim();
                    ByItem.Remove(record.Id);
                    Graves[record.Id] = (record, now);
                }
            if (Graves.Count == 0) return;
            foreach (var grave in Graves.ToArray())
                if (now - grave.Value.since > Tuning.GraveAge) Graves.Remove(grave.Key);
        }

        private static void Decide(Record record, List<Vector3> players, float now, float dt)
        {
            var item = record.Item;
            // Originals belong to their scene: they only float.
            if (!record.Managed) return;

            if (record.Kept && !record.KeepFailed) Keep.Reassert(record);
            if (record.Parked)
            {
                // Half a second with its room back, so its floor is there.
                record.RoomSeen = Game.SceneLoaded(record.AreaPath) ? record.RoomSeen + 1 : 0;
                if (record.RoomSeen >= 2) Keep.Unpark(record);
            }
            var position = record.Position;
            record.LastSeen = position;
            bool held = item.HasGrabbers();
            float speed = record.Body.velocity.magnitude;
            Trail(record, position, held, speed, now);
            if (record.Wet) ReadWaterArea(record, position);

            bool home = Vector3.Distance(position, record.Origin) <= Tuning.HomeRadius;
            bool loaded = Game.SquareLoaded(position);
            if (home && !held && loaded && speed < 0.2f)
            {
                if (record.AtRestSince < 0) record.AtRestSince = now;
            }
            else record.AtRestSince = -1;

            if (record.ReturnedAt > 0 && !CheckReturn(record, now)) return;

            double nearest = double.PositiveInfinity;
            bool atOrigin = false;
            foreach (var player in players)
            {
                nearest = System.Math.Min(nearest, Vector3.Distance(player, position));
                if (Vector3.Distance(player, record.Origin) <= Tuning.OriginNear) atOrigin = true;
            }

            bool twin = Twins.Alive(record);
            var facts = new Facts
            {
                Managed = true,
                Held = held,
                Home = home,
                HomeAtRest = record.AtRestSince >= 0 && now - record.AtRestSince >= 2,
                Wet = record.Wet,
                Rescued = record.Rescued,
                AreaLoaded = !record.Parked && loaded && (record.AreaPath == null || Game.SceneLoaded(record.AreaPath)),
                OriginAreaLoaded = OriginAreaLoaded(record),
                Kept = record.Kept,
                KeepFailed = record.KeepFailed,
                FromScene = record.FromScene,
                TwinAlive = twin,
                NearestPlayerToItem = nearest,
                PlayerAtOrigin = atOrigin,
                Clock = record.Clock,
                Dt = dt,
                Timeout = Tuning.TimeoutSeconds(Plugin.TimeoutMinutes.Value),
            };
            var verdict = Clock.Decide(facts, out record.Clock);
            if (verdict == Verdict.Hold) Keep.Hold(record);
            else if (verdict == Verdict.Release) Keep.Release(record);
            else if (verdict == Verdict.GoHome) GoHome(record, facts.TwinAlive ? "twin" : record.Clock >= facts.Timeout ? "timeout" : "player at origin");
        }

        private static bool OriginAreaLoaded(Record record) =>
            Game.SquareLoaded(record.Origin) && (record.OriginAreaPath == null || Game.SceneLoaded(record.OriginAreaPath));

        // A floating item lies in the area of its highest water.
        private static void ReadWaterArea(Record record, Vector3 position)
        {
            Water highest = null;
            float surface = float.NegativeInfinity;
            foreach (var water in record.Waters)
            {
                if (!Game.WaterLive(water) || Game.SurfaceOf(water) <= surface) continue;
                highest = water;
                surface = Game.SurfaceOf(water);
            }
            if (highest) record.AreaPath = Game.OwnScenePath(highest.gameObject.scene, position);
        }

        // The last dry places of an item that is being carried or is on the move.
        private static void Trail(Record record, Vector3 position, bool held, float speed, float now)
        {
            if (record.Parked || (!held && speed <= 0.2f)) return;
            if (record.Wet || System.Math.Abs(record.Body.velocity.y) >= 3) return;
            if (!Physics.Raycast(position + Vector3.up * 0.3f, Vector3.down, out var hit, 2.5f, Game.GroundMask, QueryTriggerInteraction.Ignore)) return;
            if (hit.normal.y < 0.7f || hit.collider.attachedRigidbody) return;
            // A carried item never reads as wet: the ground under it may be a sea floor.
            if (ModWorld.WaterDepth(hit.point) > 0) return;
            record.Trail.Add(new P3(hit.point.x, hit.point.y, hit.point.z), now);
            record.AreaPath = Game.OwnScenePath(hit.collider.gameObject.scene, hit.point);
            record.TrailAreaPath = record.AreaPath;
            if (record.OriginSafe) return;
            record.Origin = hit.point;
            record.OriginSafe = true;
            record.OriginAreaPath = Game.AreaPathAt(record.Origin);
        }

        // The floor isn't there yet: it waits for the room.
        private static void ParkIfRoomGone(Record record)
        {
            if (!record.Kept || record.KeepFailed || record.OriginAreaPath == null || Game.SceneLoaded(record.OriginAreaPath)) return;
            record.AreaPath = record.OriginAreaPath;
            Keep.Park(record);
        }

        /// <summary>Sends an item home the way its case calls for.</summary>
        internal static void GoHome(Record record, string why)
        {
            bool sceneLoaded = record.OriginScene.IsValid() && record.OriginScene.isLoaded;
            var step = Clock.HomeAction(Twins.Alive(record), record.FromScene, sceneLoaded, record.OriginSafe);
            var name = Game.NameOf(record.Item);
            Plugin.LogLines.LogInfo($"{name}: {step} ({why}); clock {record.Clock:F0} of {Tuning.TimeoutSeconds(Plugin.TimeoutMinutes.Value):F0} s, at {record.Position}, origin {record.Origin}, "
                + $"from scene {record.FromScene}, origin scene loaded {sceneLoaded}, twin {Twins.Alive(record)}, item square {Game.SquareLoaded(record.Position)}, "
                + $"origin square {Game.SquareLoaded(record.Origin)}, players {string.Join(" ", Game.PlayerPositions())}");
            if (step == HomeStep.GiveUp)
            {
                GiveUp(record);
                return;
            }
            if (step == HomeStep.Move)
            {
                Mover.Place(record, record.Origin, record.OriginTurn);
                record.ReturnedAt = Time.time;
                record.ReturnTries = 0;
                ParkIfRoomGone(record);
            }
            else Mover.Destroy(record);
            record.Clock = 0;
            record.Rescued = false;
            Tell(Texts.BackHome(name));
        }

        // False when the item was given up on. Counts from when the origin's square is loaded.
        private static bool CheckReturn(Record record, float now)
        {
            if (!OriginAreaLoaded(record))
            {
                record.ReturnedAt = now;
                return true;
            }
            if (now - record.ReturnedAt < Tuning.ReturnCheck) return true;
            record.ReturnedAt = 0;
            if (Vector3.Distance(record.Position, record.Origin) <= Tuning.ReturnMiss) return true;
            var dry = record.Trail.Newest;
            if (record.ReturnTries > 0 || !dry.HasValue)
            {
                GiveUp(record);
                return false;
            }
            record.Origin = new Vector3((float)dry.Value.X, (float)dry.Value.Y, (float)dry.Value.Z);
            record.OriginSafe = true;
            record.OriginAreaPath = record.TrailAreaPath;
            Mover.Place(record, record.Origin, record.OriginTurn);
            ParkIfRoomGone(record);
            record.ReturnedAt = now;
            record.ReturnTries = 1;
            return true;
        }

        internal static void Tell(string text)
        {
            foreach (var player in Net.LocalPlayers) ModNotify.Show(Plugin.Instance, player, ModNotifyPlace.Feed, text);
        }

        internal static void GiveUp(Record record)
        {
            if (record.Item) Plugin.LogLines.LogInfo($"{Game.NameOf(record.Item)}: given up");
            Keep.Unpark(record);
            if (record.Kept && record.Item) Keep.Release(record);
            record.DisposeClaim();
            ByItem.Remove(record.Id);
            Ignored.Add(record.Id);
        }

        /// <summary>Queues everything already in the world, for the mod being switched on in it.</summary>
        internal static void Sweep()
        {
            foreach (var item in Object.FindObjectsOfType<DynamicObject>()) Fresh.Enqueue(item);
            sweeping = true;
        }

        /// <summary>Switched off in a world: let go of every item. The water flag stays, so they sink and are never deleted.</summary>
        internal static void TurnOff()
        {
            foreach (var record in DyingNow)
                ModSafe.Run(Plugin.Instance, "item destroy", () => { if (record.Item) record.Item.networkObject.Destroy(); });
            foreach (var record in ByItem.Values)
                ModSafe.Run(Plugin.Instance, "item release", () =>
                {
                    if (!record.Item || record.Dying) return;
                    Keep.Unpark(record);
                    if (record.Kept) Keep.Release(record);
                });
            Clear();
        }

        /// <summary>Forgets everything and touches no object.</summary>
        internal static void Clear()
        {
            foreach (var record in ByItem.Values) record.DisposeClaim();
            ByItem.Clear();
            Graves.Clear();
            Fresh.Clear();
            Ignored.Clear();
            DyingNow.Clear();
            Keep.Leaving.Clear();
            sweeping = false;
            lastDecide = 0;
        }
    }
}
