using HarmonyLib;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LostAndFound
{
    /// <summary>Keeping an item when its area unloads, with the game's own switch.</summary>
    internal static class Keep
    {
        /// <summary>The scenes patch group.</summary>
        internal static void Install(PatchGroup g)
        {
            g.Patch(g.Method(typeof(WorldManager), "UnloadSpecialScene", typeof(LoadUnloadSceneData)),
                prefix: new HarmonyMethod(typeof(Keep), nameof(UnloadScenePrefix)));
        }

        /// <summary>Scenes asked to unload and not yet gone: the game takes a sub scene apart over many frames.</summary>
        internal static readonly System.Collections.Generic.HashSet<string> Leaving = new System.Collections.Generic.HashSet<string>();

        /// <summary>Every frame: a path leaves the set once its scene has really gone.</summary>
        internal static void SweepLeaving()
        {
            if (Leaving.Count == 0) return;
            Leaving.RemoveWhere(path =>
            {
                var scene = SceneManager.GetSceneByPath(path);
                return !(scene.IsValid() && scene.isLoaded);
            });
        }

        // The scene is still whole here. The game's method always runs.
        private static void UnloadScenePrefix(WorldManager __instance, LoadUnloadSceneData __0) =>
            ModSafe.Run(Plugin.Instance, "room unload", () =>
            {
                if (!Plugin.Active || __0 == null) return;
                // The game unloads nothing then.
                if (!__instance.IsSpecialSceneLoaded(__0)) return;
                var scene = __0.GetLoadedScene();
                if (!scene.IsValid() || string.IsNullOrEmpty(scene.path)) return;
                var path = scene.path;
                Leaving.Add(path);
                foreach (var record in Tracker.ByItem.Values)
                {
                    if (!record.Item || record.Dying || record.Parked || !record.Kept || record.KeepFailed
                        || !record.Managed || record.Item.HasGrabbers())
                        continue;
                    ModSafe.Run(Plugin.Instance, "item park", () =>
                    {
                        // Where it is now: it may have been thrown in, or have ridden out in something,
                        // with no dry point stored either way.
                        bool here = Game.AreaPathAt(record.Position) == path || WetIn(record, path);
                        if (here)
                        {
                            record.AreaPath = path;
                            Park(record);
                        }
                        else if (record.AreaPath == path) record.AreaPath = null;
                    });
                }
            });

        private static bool WetIn(Record record, string path)
        {
            if (!record.Wet) return false;
            foreach (var water in record.Waters)
                if (water && water.gameObject.scene.path == path) return true;
            return false;
        }

        /// <summary>Holds an item where it lies, so that it survives its room unloading.</summary>
        internal static void Park(Record record)
        {
            if (record.Parked) return;
            var body = record.Body;
            record.ParkKinematic = body.isKinematic;
            record.ParkMoveScene = record.World.IsMoveSceneOnChunkChanged();
            if (!body.isKinematic)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = true;
            // With the switch off the game's destroy-on-unload leaves it alone.
            record.World.SetMoveSceneOnChunkChanged(false);
            record.Parked = true;
            record.RoomSeen = 0;
        }

        internal static void Unpark(Record record)
        {
            if (!record.Parked) return;
            record.Parked = false;
            if (!record.Item) return;
            record.Body.isKinematic = record.ParkKinematic;
            record.World.SetMoveSceneOnChunkChanged(record.ParkMoveScene);
        }

        internal static void Hold(Record record)
        {
            // Nothing unloads by square without a WorldManager.
            if (!Game.HasWorld)
            {
                record.KeepFailed = true;
                return;
            }
            record.WasAllowed = record.World.IsAllowedSceneChange();
            record.World.SetAllowedSceneChanged(false);
            record.Kept = true;
            if (record.Item.gameObject.scene == SceneManager.GetActiveScene()) return;

            // An item inside another object stays in that object's scene.
            record.KeepFailed = true;
            var parent = record.Item.transform.parent;
            Plugin.LogLines.LogInfo($"Can't keep {Game.NameOf(record.Item)}: it is inside {(parent ? parent.name : "nothing")}.");
            record.World.SetAllowedSceneChanged(record.WasAllowed);
        }

        internal static void Release(Record record)
        {
            record.World.SetAllowedSceneChanged(record.WasAllowed);
            record.Kept = false;
        }

        /// <summary>The game and other mods switch it back on behind us.</summary>
        internal static void Reassert(Record record)
        {
            if (record.World.IsAllowedSceneChange()) record.World.SetAllowedSceneChanged(false);
        }
    }
}
