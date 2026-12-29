using System.Collections;
using LostAndFound;
using ModdingToolkit;
using UnityEngine;

namespace LostAndFoundSelfTest
{
    // Sections 7 to 9: keeping across an unload, the timer and the origin rule.
    public partial class SelfTest
    {
        private static bool Home(Spawned item) => Vector3.Distance(item.Record.Position, item.Record.Origin) <= 3;

        private static string Where(Spawned item) => item.Record != null
            ? $"at {item.Record.Position}, {Vector3.Distance(item.Record.Position, item.Record.Origin):F1} m from its origin, clock {item.Record.Clock:F1}"
            : item.Go ? "no record" : "destroyed";

        /// <summary>A point on the ray through INLAND, that far further inland (or shoreward when negative).</summary>
        private bool Along(float metres, out Vector3 point, string what)
        {
            bool found = TryGround(inland + landward * metres, out point) && ModWorld.WaterDepth(point) == 0;
            if (!found) Check(what + " is dry ground", false, point.ToString());
            return found;
        }

        private static IEnumerator Follow(Spawned spawned, System.Action<Vector3> seen)
        {
            while (spawned.Go)
            {
                seen(spawned.Go.transform.position);
                yield return null;
            }
        }

        private IEnumerator KeepAcrossUnload()
        {
            if (!Need("7", (hasShore, "SHORE"), (hasFar, "FAR"), (artifact != null, "ARTIFACT"), (plain != null, "PLAIN"))) yield break;
            yield return Go(shore);
            if (!TryGround(shore + landward * 10, out var place)) { Check("7: ground 10 m inland", false); yield break; }
            var item = new Spawned();
            var prop = new Spawned();
            yield return MakeItem(artifact, place + Vector3.up, item, "the artifact");
            yield return Make(plain, place + Vector3.Cross(Vector3.up, landward) * 2 + Vector3.up, prop, "the plain prop");
            if (item.Record == null || !prop.Called) yield break;
            var kept = new Outcome();
            yield return Until(() => item.Record.Kept, 10f, kept);
            Check("7: the artifact is kept", kept.Ok, "from a scene: " + item.Record.FromScene);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var lay = item.Record.Position;

            var propAt = prop.Go ? prop.Go.transform.position : Vector3.zero;
            var follow = StartCoroutine(Follow(prop, at => propAt = at));
            yield return Go(far);
            var unloaded = new Outcome();
            yield return Until(() => SquareGone(lay), 60f, unloaded);
            Check("7: its square unloads", unloaded.Ok);
            // The first sight of the game's pin.
            for (int second = 1; second <= 5 && item.Go && item.Record != null; second++)
            {
                yield return Wait(1f);
                if (!item.Go || item.Record == null) break;
                Info($"7: {second} s after the unload: Physics Holder {(bool)item.Go.transform.Find("Physics Holder")}, "
                     + $"kinematic {item.Record.Body.isKinematic}, y {item.Record.Position.y:F2} (lay {lay.y:F2})");
            }
            var gone = new Outcome();
            yield return Until(() => !prop.Go, 30f, gone);
            StopCoroutine(follow);
            Info($"7: the plain prop was last at {propAt}");
            Check("7: the game unloads the plain prop", gone.Ok && unloaded.Ok);
            Check("7: the artifact is alive in the active scene and was kept", item.Go && item.Record != null && !item.Record.KeepFailed
                  && item.Go.scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene(), Where(item));
            var held = new Outcome();
            yield return Until(() => item.Go.transform.Find("Physics Holder"), 10f, held);
            Check("7: the game pins it", held.Ok);

            yield return Go(shore);
            var freed = new Outcome();
            yield return Until(() => !item.Go.transform.Find("Physics Holder"), 30f, freed);
            Check("7: it is loose again", freed.Ok);
            Check("7: it is where it was", item.Go && Vector3.Distance(item.Record.Position, lay) <= 2, Where(item));
        }

        // ================================================================== 8: the timer

        private IEnumerator Timer()
        {
            if (!Need("8", (hasShore, "SHORE and SEA"), (hasInland, "INLAND"), (hasFar, "FAR"), (artifact != null, "ARTIFACT"))) yield break;
            Tuning.TimeoutOverride = 20;
            try
            {
                yield return Stamped("8a goes home", TimerHome(), 200f);
                yield return Clean();
                yield return Stamped("8b a player near a floating item", TimerNearWater(), 150f);
                yield return Clean();
                yield return Stamped("8c a loaded area", TimerLoaded(), 150f);
                yield return Clean();
                yield return Stamped("8d the area loads again", TimerCancel(), 250f);
            }
            finally { Tuning.TimeoutOverride = 300; }
        }

        private IEnumerator TimerHome()
        {
            yield return Go(shore);
            if (!Along(40, out var away, "8a: the point 40 m further inland")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            var name = Game.NameOf(item.Item);
            Mover.Place(item.Record, away);
            Told.Clear();
            yield return Go(far);
            var unloaded = new Outcome();
            yield return Until(() => SquareGone(item.Record.Position), 60f, unloaded);
            Check("8a: its square unloads", unloaded.Ok, Where(item));
            Info($"8a: at the unload check clock {item.Record?.Clock:F2}, time {Time.time:F2}, real time {Time.realtimeSinceStartup:F2}");
            var home = new Outcome();
            yield return Until(() => Home(item), 40f, home);
            Check("8a: the timer sends it home", home.Ok, $"{home.Seconds:F1} s after the unload, {Where(item)}");
            Info($"8a: after the wait for home, time {Time.time:F2}, real time {Time.realtimeSinceStartup:F2}");
            Check("8a: the feed says so", Told.Contains(Texts.BackHome(name)), string.Join(" | ", Told.ToArray()));
            // The check of a move home waits for the origin's square.
            if (TryGround(inland + landward * 5, out var back)) yield return Go(back);
            yield return Arrived("8a", item);
        }

        private IEnumerator TimerNearWater()
        {
            yield return Go(shore);
            var deep = Vector3.zero;
            bool found = false;
            for (float r = 1; r <= Flat(shore, sea) && !found; r++)
                found = TryDepth(shore - landward * r, out var depth, out deep) && depth > 1.5f;
            if (!found) { Check("8b: deep water toward SEA", false); yield break; }
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, Under(deep));
            var calm = new Outcome();
            yield return Until(() => item.Record.Wet && AtSurface(item) && item.Record.Body.velocity.magnitude < 0.3f, 20f, calm);
            Check("8b: it floats", calm.Ok, Floating(item));
            yield return Go(shore);
            float near = Vector3.Distance(Player.Position.Value, item.Record.Position), origin = Vector3.Distance(Player.Position.Value, item.Record.Origin);
            bool placed = near <= 30 && origin > 30;
            Check("8b: the player is within 30 m of it and over 30 m from its origin", placed, $"{near:F1} m from the item, {origin:F1} m from the origin");
            if (!placed) yield break;
            var rest = item.Record.Position;
            var stays = new Outcome();
            yield return Stays(() => item.Record.Clock == 0 && Vector3.Distance(item.Record.Position, item.Record.Origin) > 30
                                     && Flat(item.Record.Position, rest) <= 5, 30f, stays);
            Info($"8b: drifted {(item.Record != null ? Flat(item.Record.Position, rest).ToString("F2") : "?")} m flat");
            Check("8b: a player near it keeps it there, clock at zero, for 30 s", stays.Ok, Where(item));
        }

        private IEnumerator TimerLoaded()
        {
            yield return Go(shore);
            if (!Along(100, out var away, "8c: the point 100 m further inland")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var lay = item.Record.Position;
            var stays = new Outcome();
            yield return Stays(() => item.Record.Clock == 0 && Vector3.Distance(item.Record.Position, lay) <= 1, 30f, stays);
            Check("8c: a loaded area starts no timer and it doesn't move for 30 s", stays.Ok, Where(item));
            bool stillLoaded = item.Go && !SquareGone(item.Record.Position);
            Check("8c: its square is still loaded", stillLoaded, stillLoaded ? "" : "square unloaded, nothing proved");
        }

        private IEnumerator TimerCancel()
        {
            yield return Go(shore);
            if (!Along(40, out var away, "8d: the point 40 m further inland")) yield break;
            if (!Along(100, out var stand, "8d: the point 100 m further inland")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var lay = item.Record.Position;
            yield return Go(far);
            var running = new Outcome();
            yield return Until(() => SquareGone(item.Record.Position) && item.Record.Clock > 5, 60f, running);
            Check("8d: the area unloads and the timer runs", running.Ok, Where(item));
            yield return Go(stand);
            var reset = new Outcome();
            yield return Until(() => item.Record.Clock == 0, 40f, reset);
            Check("8d: the loaded area puts the timer back to zero", reset.Ok, Where(item));
            var stays = new Outcome();
            yield return Stays(() => item.Record.Clock == 0 && Vector3.Distance(item.Record.Position, lay) <= 2, 25f, stays);
            Check("8d: the timer stays at zero and it stays put for 25 s", stays.Ok, $"{(item.Go ? Vector3.Distance(item.Record.Position, lay) : -1):F2} m away, {Where(item)}");
        }

        // ================================================================== 9: the origin rule

        private IEnumerator Origin()
        {
            if (!Need("9", (hasShore, "SHORE"), (hasInland, "INLAND"), (artifact != null, "ARTIFACT"))) yield break;
            yield return Stamped("9a a player at the origin", OriginFromAfar(), 150f);
            yield return Clean();
            yield return Stamped("9b rule 1 beats rule 3", OriginWithItemNear(), 150f);
        }

        private IEnumerator OriginFromAfar()
        {
            yield return Go(shore);
            if (!Along(60, out var away, "9a: the point 60 m further inland")) yield break;
            if (!Along(-25, out var stand, "9a: the point 25 m shoreward of INLAND")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            var name = Game.NameOf(item.Item);
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 4f, rest);
            var lay = item.Record.Position;
            var stays = new Outcome();
            yield return Stays(() => Vector3.Distance(item.Record.Position, lay) <= 1, 5f, stays);
            Check("9a: it doesn't move while the player is 45 m from its origin", stays.Ok, Where(item));
            Told.Clear();
            yield return Go(stand);
            var home = new Outcome();
            yield return Until(() => Home(item), 5f, home);
            Check("9a: it is home once a player is at its origin", home.Ok, $"{home.Seconds:F1} s after arriving, {Where(item)}");
            Check("9a: the feed says so", Told.Contains(Texts.BackHome(name)), string.Join(" | ", Told.ToArray()));
            yield return Arrived("9a", item);
        }

        private IEnumerator OriginWithItemNear()
        {
            yield return Go(shore);
            if (!Along(-5, out var near, "9b: the point 5 m shoreward of INLAND")) yield break;
            if (!Along(20, out var away, "9b: the point 20 m further inland")) yield break;
            if (!Along(-15, out var stand, "9b: the point 15 m shoreward of INLAND")) yield break;
            yield return Go(near);
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 5f, rest);
            var lay = item.Record.Position;
            var stays = new Outcome();
            yield return Stays(() => item.Record.Clock == 0 && Vector3.Distance(item.Record.Position, lay) <= 1, 10f, stays);
            Check("9b: a player near the item beats a player at the origin, for 10 s", stays.Ok, Where(item));
            yield return Go(stand);
            var home = new Outcome();
            yield return Until(() => Home(item), 5f, home);
            Check("9b: it is home once the player is over 30 m from it", home.Ok, Where(item));
        }
    }
}
