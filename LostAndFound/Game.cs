using System.Collections.Generic;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LostAndFound
{
    /// <summary>The direct calls into the game, each safe with a missing singleton or a destroyed object.</summary>
    internal static class Game
    {
        private static readonly string[] GroundLayers = { "Terrain", "World", "WorldLarge", "Road", "Building" };
        private static int? groundMask;

        internal static bool HasWorld => UnitySingleton<WorldManager>.InstanceExists;

        /// <summary>True without a WorldManager: nothing unloads by square there.</summary>
        internal static bool SquareLoaded(Vector3 position) =>
            !HasWorld || UnitySingleton<WorldManager>.GetRawInstance().IsChunkLoaded(WorldManager.WorldToChunkSpace(position));

        /// <summary>
        /// The path of a scene that is neither the active one nor the island's square at that place: a cave or
        /// an interior. Null for any other, and without a WorldManager.
        /// </summary>
        internal static string OwnScenePath(Scene scene, Vector3 at)
        {
            if (!HasWorld || !scene.IsValid() || scene == SceneManager.GetActiveScene()) return null;
            var world = UnitySingleton<WorldManager>.GetRawInstance();
            return scene == world.GetSceneByChunk(WorldManager.WorldToChunkSpace(at)) ? null : scene.path;
        }

        /// <summary>The scene of its own that the ground under a point belongs to, null for none.</summary>
        internal static string AreaPathAt(Vector3 point)
        {
            var ground = default(RaycastHit);
            float nearest = float.PositiveInfinity;
            foreach (var hit in Physics.RaycastAll(point + Vector3.up * 0.3f, Vector3.down, (float)Tuning.AreaRay, GroundMask,
                         QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.attachedRigidbody || hit.distance >= nearest) continue;
                ground = hit;
                nearest = hit.distance;
            }
            return float.IsPositiveInfinity(nearest) ? null : OwnScenePath(ground.collider.gameObject.scene, ground.point);
        }

        // By path: a scene that is loaded again has a new handle.
        internal static bool SceneLoaded(string path)
        {
            if (Keep.Leaving.Contains(path)) return false;
            var scene = SceneManager.GetSceneByPath(path);
            return scene.IsValid() && scene.isLoaded;
        }

        internal static bool IsOriginal(WorldDynamicObject world) => world.IsOrignalObject();

        internal static bool IsSceneObject(DynamicObject item) => item.IsSceneObject();

        internal static string AssetId(DynamicObject item) => ItemRules.Normalize(item.GetAssetIdRaw());

        internal static bool HasRespawnMark(DynamicObject item) => item.GetComponent<RespawnPropWhenDestroyed>();

        internal static bool IsArtifact(DynamicObject item) => item.GetComponent<MuseumArtifact>();

        internal static bool Counts(DynamicObject item) =>
            ItemRules.Counts(IsArtifact(item), HasRespawnMark(item), AssetId(item));

        /// <summary>Whether a water the item entered can still lift it.</summary>
        internal static bool WaterLive(Water water) =>
            water && water.isActiveAndEnabled && water.IsDeep() && water.GetWaterAnchorTransform();

        internal static float SurfaceOf(Water water) => water.GetWaterAnchorTransform().position.y;

        /// <summary>The game's own mark for an item inside a water mask. A destroyed mask counts as none, as in the game.</summary>
        internal static bool InWaterMask(DynamicObject item, System.Reflection.FieldInfo waterMask) =>
            waterMask.GetValue(item) as Object;

        /// <summary>The layers that count as ground; those the game doesn't have are left out. 0 for none.</summary>
        internal static int GroundMask
        {
            get
            {
                if (groundMask == null)
                {
                    int mask = 0;
                    foreach (var name in GroundLayers)
                    {
                        int layer = LayerMask.NameToLayer(name);
                        if (layer >= 0) mask |= 1 << layer;
                    }
                    groundMask = mask;
                }
                return groundMask.Value;
            }
        }

        internal static string NameOf(DynamicObject item) => item.name.Replace("(Clone)", "").Trim();

        /// <summary>The object a kill barrier would act on, found as the game finds it.</summary>
        internal static DynamicObject BarrierTarget(Collider other) =>
            other.GetComponentElseParent<HawkNetworkBehaviour>() as DynamicObject;

        /// <summary>Height of the item's solid colliders, 0 with none.</summary>
        internal static float HeightOf(DynamicObject item)
        {
            bool found = false;
            var bounds = new Bounds();
            foreach (var collider in item.GetComponentsInChildren<Collider>())
            {
                if (collider.isTrigger || !collider.enabled) continue;
                if (found) bounds.Encapsulate(collider.bounds);
                else bounds = collider.bounds;
                found = true;
            }
            return found ? bounds.size.y : 0;
        }

        /// <summary>Where every player with a character is.</summary>
        internal static List<Vector3> PlayerPositions()
        {
            var positions = new List<Vector3>();
            foreach (var player in Net.Players)
            {
                var position = player.Position;
                if (position.HasValue) positions.Add(position.Value);
            }
            return positions;
        }
    }
}
