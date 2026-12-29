using System.Collections.Generic;
using HawkNetworking;
using ModdingToolkit;
using UnityEngine;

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
