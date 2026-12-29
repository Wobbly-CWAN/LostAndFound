using UnityEngine;

namespace LostAndFound
{
    /// <summary>Moving and destroying a counted item.</summary>
    internal static class Mover
    {
        /// <summary>Puts an item down at a point, as the game's own trigger under the map does.</summary>
        internal static void Place(Record record, Vector3 point, Quaternion? rotation = null)
        {
            Keep.Unpark(record);
            var item = record.Item;
            item.ForceUngrabAll();
            foreach (var body in item.GetComponentsInChildren<Rigidbody>())
            {
                if (body.isKinematic) continue;
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            point = Clear(point);
            var root = record.Body.transform;
            root.position = point + Vector3.up * (Game.HeightOf(item) / 2 + 0.1f);
            if (rotation.HasValue) root.rotation = rotation.Value;
            Physics.SyncTransforms();
            // Into an unloaded square it is pinned now, not when the game's manager gets to it.
            record.World.ManagerUpdate();
            ReadWater(record);
            record.AreaPath = Game.AreaPathAt(point);
        }

        // Not on top of a player: 1 m further from them, if there is ground.
        private static Vector3 Clear(Vector3 target)
        {
            foreach (var player in Game.PlayerPositions())
            {
                if (Vector3.Distance(player, target) > Tuning.PlaceClear) continue;
                var away = target - player;
                away.y = 0;
                away = away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.right;
                var aside = target + away * (float)Tuning.PlaceClear;
                return Physics.Raycast(aside + Vector3.up, Vector3.down, 2, Game.GroundMask, QueryTriggerInteraction.Ignore)
                    ? aside
                    : target;
            }
            return target;
        }

        // The game's water trigger keeps its own count: an item put inside a water it was already in gets no new entry.
        internal static void ReadWater(Record record)
        {
            record.Waters.Clear();
            record.MaskHint = false;
            record.MaskHintAt = Time.fixedTime;
            record.Wet = false;
            foreach (var hit in Physics.OverlapSphere(record.Body.worldCenterOfMass, record.Half, ~0, QueryTriggerInteraction.Collide))
            {
                if (hit.GetComponent<WaterTrigger>())
                {
                    var water = hit.GetComponentInParent<Water>();
                    if (water && water.IsDeep()) record.Waters.Add(water);
                }
                if (hit.GetComponent<WaterMask>()) record.MaskHint = true;
            }
        }

        /// <summary>The first step of destroying an item. The tracker does the second a frame later.</summary>
        internal static void Destroy(Record record)
        {
            Keep.Unpark(record);
            var mark = record.Item.GetComponent<RespawnPropWhenDestroyed>();
            if (mark) Object.Destroy(mark);
            record.Dying = true;
            record.DyingFrame = Time.frameCount;
            record.DisposeClaim();
            record.Wet = false;
            Tracker.DyingNow.Add(record);
        }
    }
}
