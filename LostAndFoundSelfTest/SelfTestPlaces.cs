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
        private Vector3 ringPlace, ringOrigin;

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

        private sealed class Beach
        {
            internal Vector3 Shore, Sea, Surf, Inland, Landward;
            internal bool HasInland, HasSurf;
            internal float OverSea, Step;
            internal string From;
        }

        // Flat ground just over the sea, with a surf to wade into and dry land behind it.
        private IEnumerator FindBeach()
        {
            var seeds = new[] { FlyTrapPlace, new Vector3(653.35f, 7.0f, 161.91f), start };
            Beach chosen = null, waterOnly = null;
            for (int seed = 0; seed < seeds.Length && chosen == null; seed++)
            {
                yield return Go(seeds[seed]);
                yield return Wait(3f);
                for (int d = 0; d < 16 && chosen == null; d++)
                {
                    var direction = Quaternion.Euler(0, d * 22.5f, 0) * Vector3.forward;
                    var lastDry = Vector3.zero;
                    bool hasDry = false;
                    for (int r = 5; r <= 300; r++)
                    {
                        if (!TryDepth(seeds[seed] + direction * r, out var depth, out var ground)) break;
                        if (depth == 0)
                        {
                            lastDry = ground;
                            hasDry = true;
                        }
                        if (depth < 2f) continue;
                        if (!hasDry) break;
                        var beach = new Beach { Sea = ground, From = $"seed {seed}, direction {d}" };
                        bool water = Candidate(beach, lastDry, out var failed);
                        bool land = water && LandBehind(beach, out failed);
                        if (land) chosen = beach;
                        else
                        {
                            Info($"beach: {beach.From} rejected: {failed}");
                            if (water && waterOnly == null) waterOnly = beach;
                        }
                        break;
                    }
                }
            }
            if (chosen == null && waterOnly != null)
            {
                chosen = waterOnly;
                Info("beach: no candidate with land behind it");
            }
            if (chosen == null) yield break;
            shore = chosen.Shore;
            sea = chosen.Sea;
            surf = chosen.Surf;
            inland = chosen.Inland;
            landward = chosen.Landward;
            hasShore = true;
            hasSurf = chosen.HasSurf;
            hasInland = chosen.HasInland;
            Info($"beach: {chosen.From}, SHORE {shore}, SURF {surf}, SEA {sea}, INLAND {inland}, shore y minus sea level {chosen.OverSea:F2}, "
                 + $"largest 1 m step {chosen.Step:F2}");
        }

        private static bool Dry(Vector3 at, out Vector3 ground) => TryGround(at, out ground) && ModWorld.WaterDepth(ground) == 0;

        // B1 to B6: what the water sections need.
        private static bool Candidate(Beach beach, Vector3 lastDry, out string failed)
        {
            var seaPoint = beach.Sea;
            var back = lastDry - seaPoint;
            back.y = 0;
            back.Normalize();
            beach.Landward = back;
            float level = SeaLevel(seaPoint);
            bool grounded = TryGround(lastDry + back * 3, out var shorePoint);
            beach.Shore = shorePoint;
            beach.OverSea = shorePoint.y - level;
            float depth = grounded ? ModWorld.WaterDepth(shorePoint) : -1;
            if (!grounded || depth != 0 || !(beach.OverSea >= 0.2f && beach.OverSea <= 2.5f))
            {
                failed = $"B1 shore: ground {grounded}, water depth {depth:F2}, {beach.OverSea:F2} m over the sea";
                return false;
            }
            float length = Flat(shorePoint, seaPoint);
            if (length > 40)
            {
                failed = $"B2 length: {length:F1} m";
                return false;
            }
            float last = shorePoint.y;
            for (float r = 1; ; r++)
            {
                bool end = r >= length;
                var at = end ? seaPoint : shorePoint - back * r;
                if (!TryDepth(at, out _, out var ground))
                {
                    failed = $"B3 cliff: nothing known at {r:F0} m";
                    return false;
                }
                float step = Mathf.Abs(ground.y - last);
                if (step > 0.45f)
                {
                    failed = $"B3 cliff: a step of {step:F2} m at {r:F0} m";
                    return false;
                }
                beach.Step = Mathf.Max(beach.Step, step);
                last = ground.y;
                if (end) break;
            }
            for (float r = 0.5f; r < length && !beach.HasSurf; r += 0.5f)
            {
                if (!TryGround(shorePoint - back * r, out var ground)) continue;
                float wade = ModWorld.WaterDepth(ground);
                if (wade < 0.05f || wade >= 0.3f) continue;
                beach.Surf = ground;
                beach.HasSurf = true;
            }
            if (!beach.HasSurf)
            {
                failed = $"B4 surf: no depth of 0.05 to 0.3 m in {length:F1} m";
                return false;
            }
            if (float.IsNaN(level) || SquareGone(seaPoint))
            {
                failed = $"B5 sea: level {level:F2}, square gone {SquareGone(seaPoint)}";
                return false;
            }
            var across = Vector3.Cross(Vector3.up, back);
            foreach (var offset in new[] { back, -back, across, -across })
            {
                bool there = TryGround(shorePoint + offset, out var ground);
                float step = Mathf.Abs(ground.y - shorePoint.y);
                if (there && step <= 0.45f) continue;
                failed = $"B6 standable: ground {there}, {step:F2} m off 1 m away";
                return false;
            }
            // For a beach taken without B7 and B8.
            beach.HasInland = Dry(shorePoint + back * 45, out beach.Inland);
            failed = null;
            return true;
        }

        // B7 and B8: what the land sections ask for through Along and at SHORE.
        private static bool LandBehind(Beach beach, out string failed)
        {
            var back = beach.Landward;
            if (!beach.HasInland || beach.Inland.y - beach.Shore.y > 15)
            {
                failed = $"B7 inland: dry {beach.HasInland}, {beach.Inland.y - beach.Shore.y:F2} m above SHORE";
                return false;
            }
            foreach (var metres in new[] { -25, -15, -5, 5, 20, 40, 60, 100 })
            {
                if (Dry(beach.Inland + back * metres, out _)) continue;
                failed = $"B7 land behind: no dry ground at INLAND{metres:+0;-0} m";
                return false;
            }
            foreach (var metres in new[] { 10, 35 })
            {
                if (TryGround(beach.Shore + back * metres, out _)) continue;
                failed = $"B8 ground: none at SHORE+{metres} m";
                return false;
            }
            failed = null;
            return true;
        }

        /// <summary>The dry points already found 600 m out, by where the search started.</summary>
        private readonly Dictionary<Vector3, Vector3> dryFrom = new Dictionary<Vector3, Vector3>();

        private IEnumerator FindFar()
        {
            yield return FindDry(shore, shore.y, landward, at => { far = at; hasFar = true; });
        }

        // 600 m out nothing is loaded, so the player goes to look. Leaves the player there.
        private IEnumerator FindDry(Vector3 from, float height, Vector3 first, Action<Vector3> found)
        {
            foreach (var known in dryFrom)
            {
                if (Vector3.Distance(known.Key, from) > 1) continue;
                yield return Go(known.Value);
                found(known.Value);
                yield break;
            }
            for (int turn = 0; turn < 12; turn++)
            {
                var at = from + Quaternion.Euler(0, turn * 30, 0) * first * 600;
                if (!UnitySingleton<WorldManager>.Instance.IsChunkValid(WorldManager.WorldToChunkSpace(at)))
                {
                    Info($"600 m candidate {at}: outside the world");
                    continue;
                }
                ModMoveResult moved = null;
                Player.Teleport(this, new Vector3(at.x, height + 30, at.z), null, r => moved = r);
                var o = new Outcome();
                yield return Until(() => moved != null && !SquareGone(at), 15f, o);
                var ground = default(Vector3);
                var hit = new Outcome();
                if (o.Ok) yield return Until(() => TryGround(at, out ground), 5f, hit);
                if (!o.Ok || !hit.Ok || ModWorld.WaterDepth(ground) > 0)
                {
                    Info($"600 m candidate {at}: {(o.Ok && hit.Ok ? "wet" : "no ground")}");
                    continue;
                }
                yield return Go(ground);
                dryFrom[from] = ground;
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
                    ringOrigin = found.GetRigidbody().transform.position;
                    Info($"RING {found.name} at {found.transform.position}, ARTIFACT {artifact}");
                    yield break;
                }
                foreach (var other in Object.FindObjectsOfType<MuseumArtifact>())
                    if (Vector3.Distance(other.transform.position, place) <= 100)
                        Info($"artifact near {place}: {other.name} at {other.transform.position}");
            }
        }

        // As the game's own search by type does, a subclass counts.
        private static bool IsA(Type type, string name)
        {
            for (; type != null; type = type.BaseType)
                if (type.Name == name) return true;
            return false;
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
                bool fine = item && !prop.Go.GetComponentsInChildren<Component>(true).Any(c => c && IsA(c.GetType(), "WaterObject"))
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

            yield return FindBeach();
            Check("SHORE and SEA are found", hasShore, hasShore ? $"shore {shore}, sea {sea}" : "no beach near the three seeds, START " + start);
            if (hasShore && float.IsNaN(SeaLevel(sea)))
            {
                Check("SEA has a water surface", false, "no deep water trigger over " + sea);
                hasShore = false;
            }
            if (hasShore)
            {
                yield return Go(shore);
                yield return Wait(6f);
                var at = Player.Position;
                Check("SHORE: the player is still within 3 m after 6 s",
                      at.HasValue && Flat(at.Value, shore) <= 3 && Mathf.Abs(at.Value.y - shore.y) <= 2,
                      at.HasValue ? $"{Flat(at.Value, shore):F2} m flat, {at.Value.y - shore.y:+0.00;-0.00} m up" : "no position");
                Check("SHORE: the player is alive", Player.IsDead == false, "dead " + Player.IsDead);
                Check("INLAND is dry ground 45 m past SHORE", hasInland, inland.ToString());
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
            if (artifact != null && hasShore)
            {
                // Once, for sections 10 and 10b.
                bool hasFarp = false;
                var farp = default(Vector3);
                yield return FindDry(ringOrigin, ringOrigin.y, landward, at => { farp = at; hasFarp = true; });
                Check("FARP is dry ground 600 m from RING", hasFarp, farp.ToString());
            }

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
