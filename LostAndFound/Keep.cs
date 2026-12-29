using UnityEngine.SceneManagement;

namespace LostAndFound
{
    /// <summary>Keeping an item when its area unloads, with the game's own switch.</summary>
    internal static class Keep
    {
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
