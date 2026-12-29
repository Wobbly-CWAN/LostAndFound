using System.Collections;
using System.Linq;
using LostAndFound;
using ModdingToolkit;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LostAndFoundSelfTest
{
    // Section 8p: an item in a cave is parked while the cave is unloaded.
    public partial class SelfTest
    {
        private const string CaveName = "WobblyIsland_Special_Cave_Crystal";
        private static readonly Vector3 CaveDoor = new Vector3(1166.0f, 51.3f, -1107.4f);
        private static readonly Vector3 CaveWall = new Vector3(1109.9f, 49.9f, -1093.4f);

        private static bool SceneThere(string path)
        {
            var scene = SceneManager.GetSceneByPath(path);
            return scene.IsValid() && scene.isLoaded;
        }

        private static Scene CaveScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.name == CaveName && scene.isLoaded) return scene;
            }
            return default;
        }

        private static bool CaveFloor(Scene cave, out Vector3 floor)
        {
            foreach (var offset in new[] { Vector3.zero, Vector3.right * 2, Vector3.left * 2, Vector3.forward * 2, Vector3.back * 2 })
                if (Physics.Raycast(CaveWall + offset + Vector3.up, Vector3.down, out var hit, 6, Game.GroundMask, QueryTriggerInteraction.Ignore)
                    && hit.collider.gameObject.scene == cave)
                {
                    floor = hit.point;
                    return true;
                }
            floor = default;
            return false;
        }

        /// <summary>Ground close under a point's own height; the point itself where there is none.</summary>
        private static Vector3 Near(Vector3 at) =>
            Physics.Raycast(at + Vector3.up, Vector3.down, out var hit, 6, Game.GroundMask, QueryTriggerInteraction.Ignore) ? hit.point : at;

        private IEnumerator Cave()
        {
            if (!Need("8p", (hasShore, "SHORE and SEA"), (artifact != null, "ARTIFACT"))) yield break;

            var home = default(Vector3);
            bool hasHome = false;
            yield return Go(start);
            yield return Until(() => TryGround(start, out _), 20f);
            for (int d = 0; d < 8 && !hasHome; d++)
            {
                var at = start + Quaternion.Euler(0, d * 45, 0) * landward * 45;
                hasHome = TryGround(at, out home) && ModWorld.WaterDepth(home) == 0;
            }
            if (!hasHome) { Check("8p: no dry point 45 m from START", false, start.ToString()); yield break; }
            Info($"8p: START {start}, HOME8P {home}, {Vector3.Distance(start, home):F1} m apart");

            Tuning.TimeoutOverride = 300;
            try { yield return CaveSteps(home); }
            finally { Tuning.TimeoutOverride = 300; }
        }

        private IEnumerator CaveSteps(Vector3 home)
        {
            yield return Go(CaveDoor);
            var loaded = new Outcome();
            yield return Until(() => CaveScene().IsValid(), 40f, loaded);
            var cave = CaveScene();
            var floor = default(Vector3);
            if (!loaded.Ok || !CaveFloor(cave, out floor))
            {
                var names = Enumerable.Range(0, SceneManager.sceneCount).Select(i => SceneManager.GetSceneAt(i).name).ToArray();
                Check("8p: the cave and its floor are found", false, (loaded.Ok ? "no cave floor" : "cave not loaded") + "; loaded: " + string.Join(", ", names));
                yield break;
            }
            var path = cave.path;
            Info($"8p: CAVE_SCENE '{path}', {cave.rootCount} roots, CAVE_FLOOR {floor}, loaded after {loaded.Seconds:F1} s");

            float fromFloor = Vector3.Distance(floor, home), fromDoor = Vector3.Distance(CaveDoor, home);
            bool apart = fromFloor > 60 && fromDoor > 60;
            Check("8p: the cave is over 60 m from HOME8P", apart, $"floor {fromFloor:F1} m, door {fromDoor:F1} m");
            if (!apart) yield break;

            var x = new Spawned();
            var y = new Spawned();
            var stand = Player.Position.Value;
            yield return MakeItem(artifact, Near(stand + landward * 2) + Vector3.up * 0.5f, x, "artifact X");
            yield return MakeItem(artifact, Near(stand - landward * 2) + Vector3.up * 0.5f, y, "artifact Y");
            var items = new[] { x, y };
            if (items.Any(i => i.Record == null)) yield break;
            foreach (var item in items)
            {
                item.Record.Origin = home;
                item.Record.OriginAreaPath = null;
                item.Record.OriginSafe = true;
            }

            yield return Go(floor);
            Mover.Place(x.Record, floor);
            Mover.Place(y.Record, Near(floor + Vector3.right * 2));
            foreach (var item in items)
            {
                var rest = new Outcome();
                yield return AtRest(item, 10f, rest);
                Info($"8p: {(item == x ? "X" : "Y")} at rest {rest.Ok}, {Where(item)}");
            }
            if (items.Any(i => i.Record == null)) { Check("8p: both are alive in the cave", false); yield break; }
            Check("8p: both are in the cave's area", items.All(i => i.Record.AreaPath == path), $"X '{x.Record.AreaPath}', Y '{y.Record.AreaPath}'");
            var kept = new Outcome();
            yield return Until(() => x.Record.Kept && y.Record.Kept, 5f, kept);
            Check("8p: both are kept", kept.Ok, $"X {x.Record.Kept} (failed {x.Record.KeepFailed}), Y {y.Record.Kept} (failed {y.Record.KeepFailed})");
            var lay = new[] { x.Record.Position, y.Record.Position };

            // First leave: the player goes, the items are parked, the cave unloads under them.
            yield return Go(start);
            var parked = new Outcome();
            yield return Until(() => x.Record.Parked && y.Record.Parked, 40f, parked);
            Check("8p: both are parked", parked.Ok, $"{parked.Seconds:F1} s after arriving at START");
            int frame = Time.frameCount, roots = -1, changes = 0;
            var gone = new Outcome();
            yield return Until(() =>
            {
                if (!SceneThere(path)) return true;
                int now = SceneManager.GetSceneByPath(path).rootCount;
                if (now != roots && changes++ % 50 == 0) Info($"8p: unload frame {Time.frameCount - frame}: {now} roots, parked X {x.Record?.Parked} Y {y.Record?.Parked}");
                roots = now;
                return false;
            }, 120f, gone);
            Check("8p: the cave's scene really unloads", gone.Ok, $"{gone.Seconds:F1} s, {Time.frameCount - frame} frames after both were seen parked");
            StillParked(items, lay, "at the moment the scene is gone");
            var still = new Outcome();
            yield return Stays(() => x.Record.Parked && y.Record.Parked && Vector3.Distance(x.Record.Position, lay[0]) <= 0.5f
                                     && Vector3.Distance(y.Record.Position, lay[1]) <= 0.5f, 3f, still);
            Check("8p: both stay parked where they lay for 3 s", still.Ok, $"X {Where(x)}; Y {Where(y)}");

            // Back in.
            var times = new float[] { -1, -1 };
            var watch = StartCoroutine(Watch(path, x, y, times));
            yield return Go(CaveDoor);
            var again = new Outcome();
            yield return Until(() => SceneThere(path), 40f, again);
            Check("8p: the cave loads again with the same path", again.Ok, $"stored '{path}', loaded now '{CaveScene().path}'");
            // Clear of both items, so that they are not bumped as they come loose.
            var spot = default(Vector3);
            bool clear = false;
            foreach (var side in new[] { -6f, 6f })
            {
                spot = Near(floor + landward * side);
                clear = items.All(i => i.Record != null && Vector3.Distance(spot, i.Record.Position) >= 6);
                if (clear) break;
            }
            if (clear) yield return Go(spot);
            var loose = new Outcome();
            yield return Until(() => !x.Record.Parked && !y.Record.Parked, 30f, loose);
            yield return Frames(1);
            StopCoroutine(watch);
            Check("8p: both are loose again", loose.Ok);
            Info($"8p: unparked {(times[0] >= 0 && times[1] >= 0 ? (times[1] - times[0]).ToString("F2") + " s" : "not seen")} after the scene was loaded again");
            var stays = new Outcome();
            yield return Stays(() => x.Go && y.Go, 3f, stays);
            Check("8p: both are alive after the reload", stays.Ok);
            if (!stays.Ok) yield break;
            for (int i = 0; i < 2; i++)
            {
                var record = items[i].Record;
                float moved = Flat(record.Position, lay[i]), up = record.Position.y - lay[i].y;
                string which = i == 0 ? "X" : "Y";
                Info($"8p: the player is {Vector3.Distance(Player.Position ?? Vector3.zero, record.Position):F1} m from {which}");
                Check($"8p: {which} is loose, within 1 m flat and 0.5 m up or down of where it lay, clock zero",
                      !record.Body.isKinematic && record.World.IsMoveSceneOnChunkChanged() && moved <= 1.0f && Mathf.Abs(up) <= 0.5f && record.Clock == 0,
                      $"kinematic {record.Body.isKinematic}, move scene {record.World.IsMoveSceneOnChunkChanged()}, {moved:F2} m flat, {up:+0.00;-0.00} m up, clock {record.Clock:F1}");
            }

            // Second leave: now the timer.
            Told.Clear();
            var name = Game.NameOf(x.Item);
            yield return Go(start);
            var second = new Outcome();
            yield return Until(() => x.Record.Parked && y.Record.Parked, 40f, second);
            Check("8p: both are parked again", second.Ok, $"{second.Seconds:F1} s");
            Info($"8p: clocks when the timeout is set to 20 s: X {x.Record.Clock:F1}, Y {y.Record.Clock:F1}");
            Tuning.TimeoutOverride = 20;
            var sent = new Outcome();
            yield return Until(() => items.All(i => Vector3.Distance(i.Record.Position, home) <= 3), 60f, sent);
            Check("8p: the timer sends both home", sent.Ok, $"{sent.Seconds:F1} s after setting 20 s; X {Where(x)}; Y {Where(y)}");
            Check("8p: they are loose at home", items.All(i => i.Record != null && !i.Record.Parked && !i.Record.Body.isKinematic
                                                             && i.Record.World.IsMoveSceneOnChunkChanged()));
            Check("8p: the feed says so", Told.Contains(Texts.BackHome(name)), string.Join(" | ", Told.ToArray()));
            float player = Vector3.Distance(start, home);
            Check("8p: the timer did it, not a player at the origin", player > 30, $"START to HOME8P {player:F1} m");
            yield return Arrived("8p X", x);
            yield return Arrived("8p Y", y);
        }

        private void StillParked(Spawned[] items, Vector3[] lay, string when)
        {
            for (int i = 0; i < 2; i++)
            {
                var item = items[i];
                string which = i == 0 ? "X" : "Y";
                if (!item.Go || item.Record == null) { Check($"8p: {which} is alive {when}", false); continue; }
                var record = item.Record;
                float moved = Vector3.Distance(record.Position, lay[i]);
                Check($"8p: {which} is parked and still {when}",
                      record.Parked && record.Body.isKinematic && moved <= 0.5f && !record.World.IsMoveSceneOnChunkChanged(),
                      $"parked {record.Parked}, kinematic {record.Body.isKinematic}, move scene {record.World.IsMoveSceneOnChunkChanged()}, "
                      + $"{moved:F2} m away, y {lay[i].y:F2} then {record.Position.y:F2}");
            }
        }

        // times[0]: when the scene was loaded again; times[1]: when neither item was parked any more.
        private static IEnumerator Watch(string path, Spawned x, Spawned y, float[] times)
        {
            while (times[1] < 0)
            {
                if (times[0] < 0 && SceneThere(path)) times[0] = Time.time;
                if (times[0] >= 0 && x.Record != null && y.Record != null && !x.Record.Parked && !y.Record.Parked) times[1] = Time.time;
                yield return null;
            }
        }
    }
}
