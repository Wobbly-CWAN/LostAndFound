using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HawkNetworking;
using LostAndFound;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LostAndFoundSelfTest
{
    // Sections 0 (the places and objects the rest goes by) and 2 (the item list against the loaded scenes).
    public partial class SelfTest
    {
        private const string Barrel = "7a470d58bac632146ad99d46a9a2e84a", Bag = "Game/Prefabs/Props/MoneyBag.prefab";
        private static readonly Vector3 RingPlace = new Vector3(-220.7f, 43.5f, -345.2f);
        private static readonly Vector3 FlyTrapPlace = new Vector3(1031.9f, 9.0f, 222.6f);

        private Vector3 start, shore, sea, inland, surf, far;
        /// <summary>The horizontal direction from the sea to the land.</summary>
        private Vector3 landward;
        private bool hasShore, hasInland, hasSurf, hasFar;
        private string artifact, plain, listed;
        private Vector3 ringPlace;

        private static bool TryGround(Vector3 at, out Vector3 ground)
        {
            bool hit = ModWorldObjects.Ground(new Vector3(at.x, 500, at.z), 1000, out var height);
            ground = new Vector3(at.x, height, at.z);
            return hit;
        }

        private static IEnumerable<Water> DeepWaters() => Object.FindObjectsOfType<Water>().Where(w => w.IsDeep() && w.GetWaterAnchorTransform());

        /// <summary>The height of the deep water over a point, NaN for none.</summary>
        private static float SeaLevel(Vector3 position)
        {
            foreach (var water in DeepWaters())
                foreach (var trigger in water.GetComponentsInChildren<WaterTrigger>())
                    foreach (var collider in trigger.GetComponents<Collider>())
                    {
                        var bounds = collider.bounds;
                        if (position.x >= bounds.min.x && position.x <= bounds.max.x && position.z >= bounds.min.z && position.z <= bounds.max.z)
                            return water.GetWaterAnchorTransform().position.y;
                    }
            return float.NaN;
        }

        // Over ground, the depth at the ground. A loaded square with no ground is open sea. False where nothing can be said.
        private static bool TryDepth(Vector3 at, out float depth, out Vector3 ground)
        {
            depth = 0;
            if (TryGround(at, out ground))
            {
                depth = ModWorld.WaterDepth(ground);
                return true;
            }
            var level = SeaLevel(at);
            if (SquareGone(at) || float.IsNaN(level)) return false;
            ground = new Vector3(at.x, level - 2, at.z);
            depth = ModWorld.WaterDepth(ground);
            return true;
        }

        private void FindShore()
        {
            float nearest = float.PositiveInfinity;
            for (int d = 0; d < 16; d++)
            {
                var direction = Quaternion.Euler(0, d * 22.5f, 0) * Vector3.forward;
                var dry = Vector3.zero;
                bool hasDry = false;
                for (int r = 10; r <= 600 && r < nearest; r += 10)
                {
                    if (!TryDepth(start + direction * r, out var depth, out var ground)) break;
                    if (depth == 0)
                    {
                        dry = ground;
                        hasDry = true;
                    }
                    if (depth <= 1.5f) continue;
                    // The last dry sample before the deep one.
                    if (hasDry)
                    {
                        nearest = r;
                        shore = dry;
                        sea = ground;
                        hasShore = true;
                    }
                    break;
                }
            }
            if (!hasShore) return;
            landward = shore - sea;
            landward.y = 0;
            landward.Normalize();
        }

        private void FindSurf()
        {
            float length = Flat(shore, sea);
            for (float r = 1; r < length; r++)
            {
                if (!TryGround(shore - landward * r, out var ground)) continue;
                float depth = ModWorld.WaterDepth(ground);
                if (depth <= 0 || depth >= 0.3f) continue;
                surf = ground;
                hasSurf = true;
                return;
            }
        }

        private IEnumerator FindFar()
        {
            yield return FindDry(shore, shore.y, landward, at => { far = at; hasFar = true; });
        }

        // 600 m out nothing is loaded, so the player goes to look. Leaves the player there.
        private IEnumerator FindDry(Vector3 from, float height, Vector3 first, Action<Vector3> found)
        {
            for (int turn = 0; turn < 12; turn++)
            {
                var at = from + Quaternion.Euler(0, turn * 30, 0) * first * 600;
                ModMoveResult moved = null;
                Player.Teleport(this, new Vector3(at.x, height + 150, at.z), null, r => moved = r);
                var o = new Outcome();
                yield return Until(() => moved != null && !SquareGone(at), 40f, o);
                var ground = default(Vector3);
                var hit = new Outcome();
                if (o.Ok) yield return Until(() => TryGround(at, out ground), 5f, hit);
                if (!o.Ok || !hit.Ok || ModWorld.WaterDepth(ground) > 0)
                {
                    Info($"600 m candidate {at}: {(o.Ok && hit.Ok ? "wet" : "no ground")}");
                    continue;
                }
                yield return Go(ground);
                found(ground);
                yield break;
            }
        }

        private static DynamicObject SceneArtifact(Vector3 at, float range) =>
            Object.FindObjectsOfType<MuseumArtifact>()
                .Select(a => a.GetComponent<DynamicObject>())
                .Where(o => o && o.IsSceneObject() && o.GetComponent<WorldDynamicObject>()
                            && o.GetComponent<WorldDynamicObject>().IsOrignalObject()
                            && Vector3.Distance(o.transform.position, at) <= range)
                .OrderBy(o => Vector3.Distance(o.transform.position, at))
                .FirstOrDefault();

        private static string AddressOf(DynamicObject item) =>
            HawkNetworkManager.DefaultInstance.GetNetworkAssetReference(item.GetAssetId()).AssetGUID;

        private IEnumerator FindArtifact()
        {
            foreach (var place in new[] { RingPlace, FlyTrapPlace })
            {
                var there = new Outcome();
                yield return Go(place, there);
                if (!there.Ok) continue;
                DynamicObject found = null;
                yield return Until(() => found = SceneArtifact(place, 30), 10f);
                if (found)
                {
                    artifact = AddressOf(found);
                    ringPlace = place;
                    Info($"RING {found.name} at {found.transform.position}, ARTIFACT {artifact}");
                    yield break;
                }
                foreach (var other in Object.FindObjectsOfType<MuseumArtifact>())
                    if (Vector3.Distance(other.transform.position, place) <= 100)
                        Info($"artifact near {place}: {other.name} at {other.transform.position}");
            }
        }

        private IEnumerator FindPlain()
        {
            foreach (var address in new[] { Barrel, Bag })
            {
                var prop = new Spawned();
                yield return Make(address, shore + Vector3.up, prop, "the plain prop " + address);
                if (!prop.Called) continue;
                var item = prop.Item;
                yield return Until(() => !Tracker.Fresh.Contains(item), 5f);
                bool fine = item && !prop.Go.GetComponentsInChildren<Component>().Any(c => c && c.GetType().Name == "WaterObject")
                            && !prop.Go.GetComponent<MuseumArtifact>() && !prop.Go.GetComponent<RespawnPropWhenDestroyed>()
                            && Tracker.Of(item) == null;
                if (!fine) continue;
                plain = address;
                yield break;
            }
        }

        private IEnumerator FindListed()
        {
            string text;
            using (var reader = new StreamReader(typeof(Plugin).Assembly.GetManifestResourceStream("items.txt")))
                text = reader.ReadToEnd();
            foreach (var line in text.Split('\n'))
            {
                var parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 3 || parts[0].StartsWith("#") || parts[1] != "spawn") continue;
                var spawned = new Spawned();
                yield return Make(parts[0], shore + Vector3.up, spawned, "listed item " + parts[2]);
                if (!spawned.Called) continue;
                listed = parts[0];
                Info($"LISTED {parts[2]} {listed}");
                yield break;
            }
        }

        private IEnumerator Places()
        {
            var character = new Outcome();
            yield return Until(() => Player.Position.HasValue, 30f, character);
            Check("START: the local player has a position", character.Ok);
            if (!character.Ok) yield break;
            start = Player.Position.Value;

            FindShore();
            Check("SHORE and SEA are found", hasShore, hasShore ? $"shore {shore}, sea {sea}" : "no deep water with dry ground before it within 600 m of " + start);
            if (hasShore && float.IsNaN(SeaLevel(sea)))
            {
                Check("SEA has a water surface", false, "no deep water trigger over " + sea);
                hasShore = false;
            }
            if (hasShore)
            {
                yield return Go(shore);
                hasInland = TryGround(shore + landward * 45, out inland) && ModWorld.WaterDepth(inland) == 0;
                Check("INLAND is dry ground 45 m past SHORE", hasInland, inland.ToString());
                FindSurf();
                Check("SURF is found", hasSurf, surf.ToString());

                var names = Enumerable.Range(0, 32).Where(i => (Game.GroundMask & (1 << i)) != 0).Select(LayerMask.LayerToName);
                Info($"SHORE to SEA {Flat(shore, sea):F1} m flat");
                Info($"START {start}, SHORE {shore}, SEA {sea}, SURF {surf}, INLAND {inland}; ground mask {string.Join(", ", names.ToArray())}");
                Info($"loaded squares with the player at SHORE: SEA {!SquareGone(sea)}, SHORE {!SquareGone(shore)}, INLAND {!SquareGone(inland)}");
                Check("the sea's square is loaded with the player at SHORE", !SquareGone(sea));

                yield return FindFar();
                Check("FAR is dry ground 600 m from SHORE", hasFar, far.ToString());
            }

            yield return FindArtifact();
            Check("RING is a placed artifact, ARTIFACT its address", artifact != null);

            if (!hasShore) yield break;
            yield return Go(shore);
            yield return FindPlain();
            Check("PLAIN is a prop that doesn't count", plain != null, plain ?? "no plain test prop");
            yield return FindListed();
            Check("LISTED is a listed mission item that spawns", listed != null);
        }

        // ================================================================== 2: the list

        private static readonly (string type, string[] path)[] Spawners =
        {
            ("MissionCommonComponentTriggerSpawnItems", new[] { "spawnItemsDatas", "prefab" }),
            ("MissionCommonComponentActionInteractSpawnItemMissionDialog", new[] { "spawnItems", "prefab" }),
            ("MissionCommonComponentPlaceItemsAll", new[] { "placeItemsData", "dynamicObjectPrefabs" }),
            ("MissionCommonComponentDynamicObjectTrigger", new[] { "dynamicObjectDatas", "dynamicObjectPrefabs" }),
        };

        private static FieldInfo FieldOf(Type type, string name)
        {
            for (; type != null; type = type.BaseType)
            {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            return null;
        }

        // Follows a field path, through arrays and lists, down to the asset references at its end.
        private static void Guids(object value, string[] path, int step, ICollection<string> into)
        {
            if (value == null) return;
            if (value is IEnumerable many && !(value is string))
            {
                foreach (var one in many) Guids(one, path, step, into);
                return;
            }
            if (step == path.Length)
            {
                var guid = value.GetType().GetProperty("AssetGUID");
                if (guid == null) throw new MissingMemberException(value.GetType().Name, "AssetGUID");
                var text = (string)guid.GetValue(value);
                if (!string.IsNullOrEmpty(text)) into.Add(ItemRules.Normalize(text));
                return;
            }
            var field = FieldOf(value.GetType(), path[step]);
            if (field == null) throw new MissingFieldException(value.GetType().Name, path[step]);
            Guids(field.GetValue(value), path, step + 1, into);
        }

        private IEnumerator List()
        {
            if (!Need("2", (hasShore, "SHORE"))) yield break;
            foreach (var (name, path) in Spawners)
            {
                var type = typeof(DynamicObject).Assembly.GetType(name);
                if (type == null)
                {
                    Check("2: the game has the type " + name, false);
                    continue;
                }
                var components = Object.FindObjectsOfType(type);
                var guids = new HashSet<string>();
                foreach (var component in components) Guids(component, path, 0, guids);
                Info($"{name}: {components.Length} components, {guids.Count} prefabs");
                var unknown = guids.Where(g => !ItemRules.Items.Contains(g) && !ItemRules.Excluded.Contains(g)).ToArray();
                Check($"2: every prefab of {name} is listed or excluded", unknown.Length == 0, string.Join(", ", unknown));
            }

            if (Need("2", (listed != null, "LISTED")))
            {
                var item = new Spawned();
                yield return MakeItem(listed, shore + Vector3.up, item, "the listed item");
            }

            var records = Tracker.ByItem.Values.Where(r => r.Item).ToArray();
            var kept = records.Where(r => r.Kept).ToArray();
            Info($"records: {records.Length}, artifacts {records.Count(r => Game.IsArtifact(r.Item))}, marked {records.Count(r => Game.HasRespawnMark(r.Item))}, " +
                 $"managed {records.Count(r => r.Managed)}, kept {kept.Length}");
            foreach (var group in kept.GroupBy(r => Game.NameOf(r.Item)).OrderByDescending(g => g.Count()))
                Info($"kept copies of {group.Key}: {group.Count()}");
            Info($"kept copies in total: {kept.Length}");
            Counts("at section 2");
            Survey();
        }
    }
}
