using UnityEngine;

namespace LostAndFound
{
    /// <summary>A scene that loads again brings a fresh original while our copy of it still exists.</summary>
    internal static class Twins
    {
        internal static void Find(Record original)
        {
            foreach (var record in Tracker.ByItem.Values)
            {
                if (record == original || !record.Item || !record.Managed || record.AssetId != original.AssetId) continue;
                if (Vector3.Distance(record.Spawn, original.Spawn) > Tuning.TwinRadius) continue;
                record.Twin = original.Item;
                Plugin.LogLines.LogInfo($"{Game.NameOf(record.Item)}: a fresh original appeared at {original.Spawn}");
            }
        }

        /// <summary>A grabbed fresh one becomes a copy of its own and stops being a twin.</summary>
        internal static bool Alive(Record record)
        {
            var twin = record.Twin;
            if (!twin || !twin.gameObject.activeInHierarchy) return false;
            var world = twin.GetComponent<WorldDynamicObject>();
            return world && Game.IsOriginal(world);
        }
    }
}
