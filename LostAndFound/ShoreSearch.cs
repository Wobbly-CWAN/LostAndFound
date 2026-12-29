using UnityEngine;

namespace LostAndFound
{
    /// <summary>The nearest dry ground for an item that hit a kill barrier.</summary>
    internal static class ShoreSearch
    {
        /// <summary>For the self-test: what the last search used, and which of its steps answered (4 = the origin).</summary>
        internal static int LastRays, LastChecks, LastStep;

        private static bool noGroundLogged;

        /// <summary>False when the origin is all that is left.</summary>
        internal static bool Find(Vector3 contact, Record record, out Vector3 point)
        {
            LastRays = LastChecks = 0;
            LastStep = 4;
            point = default;
            int mask = Game.GroundMask;
            if (mask == 0)
            {
                if (!noGroundLogged) Plugin.LogLines.LogError("No ground layers on this game version: rescued items go to their origin.");
                noGroundLogged = true;
                return false;
            }

            var from = new P3(contact.x, contact.y, contact.z);
            float now = Time.time;
            if (record.Trail.Pick(now, Tuning.TrailAge, from, Tuning.TrailNear, out var near)) return Answer(1, V(near), out point);
            if (Ring(contact, record, mask, out var ring)) return Answer(2, ring, out point);
            if (record.Trail.Pick(now, Tuning.TrailAge, from, Tuning.TrailMax, out var far)) return Answer(3, V(far), out point);
            return false;
        }

        private static bool Answer(int step, Vector3 found, out Vector3 point)
        {
            LastStep = step;
            point = found;
            return true;
        }

        private static bool Ring(Vector3 contact, Record record, int mask, out Vector3 point)
        {
            var newest = record.Trail.Newest;
            float top = Mathf.Max(contact.y, newest.HasValue ? (float)newest.Value.Y : contact.y) + 30;
            float length = top - (contact.y + 0.5f);
            foreach (var column in ShorePlan.Columns())
            {
                LastRays++;
                var start = new Vector3(contact.x + (float)column.dx, top, contact.z + (float)column.dz);
                if (!Physics.Raycast(start, Vector3.down, out var hit, length, mask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.normal.y < 0.7f) continue;
                if (LastChecks >= Tuning.MaxChecks) break;
                LastChecks++;
                if (!Passes(hit.point)) continue;
                point = hit.point;
                return true;
            }
            point = default;
            return false;
        }

        // Dry, with room above, loaded, and clear of anything that would take the item again.
        private static bool Passes(Vector3 point)
        {
            if (ModdingToolkit.ModWorld.WaterDepth(point) > 0 || !Game.SquareLoaded(point)) return false;
            if (Physics.CheckCapsule(point + Vector3.up * 0.4f, point + Vector3.up * 2.4f, 0.3f, ~0, QueryTriggerInteraction.Ignore))
                return false;
            foreach (var hit in Physics.OverlapSphere(point + Vector3.up, 1, ~0, QueryTriggerInteraction.Collide))
                if (hit.GetComponentInParent<DestroyBarrier>() || hit.GetComponentInParent<UndermapTrigger>()) return false;
            return true;
        }

        private static Vector3 V(P3 p) => new Vector3((float)p.X, (float)p.Y, (float)p.Z);
    }
}
