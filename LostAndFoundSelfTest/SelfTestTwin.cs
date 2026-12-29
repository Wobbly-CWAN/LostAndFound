using System.Collections;
using System.Linq;
using LostAndFound;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LostAndFoundSelfTest
{
    // Sections 10 and 10b: a swapped scene original, and the fresh one its scene brings back.
    public partial class SelfTest
    {
        private sealed class Twin
        {
            internal bool Ok;
            internal Vector3 P, Away, Mid;
            internal string Address;
            internal Spawned Copy;
        }

        // "At P": the teleport drops the player on the artifact and can nudge it.
        private const float AtP = 1.5f;

        private static bool SceneGone(Vector3 position)
        {
            var scene = UnitySingleton<WorldManager>.Instance.GetSceneByChunk(WorldManager.WorldToChunkSpace(position));
            return !(scene.IsValid() && scene.isLoaded);
        }

        private static bool QueueEmpty => HawkSceneManager.HasFinishedAllSceneAsyncLoading();

        private DynamicObject OriginalAt(string address, Vector3 at, float range) =>
            Object.FindObjectsOfType<MuseumArtifact>()
                .Select(a => a.GetComponent<DynamicObject>())
                .FirstOrDefault(o => o && o.IsSceneObject() && o.GetComponent<WorldDynamicObject>()
                                     && o.GetComponent<WorldDynamicObject>().IsOrignalObject()
                                     && Vector3.Distance(o.transform.position, at) <= range && AddressOf(o) == address);

        private static DynamicObject[] Objects(string address, Vector3 at, float range) =>
            Object.FindObjectsOfType<MuseumArtifact>()
                .Select(a => a.GetComponent<DynamicObject>())
                .Where(o => o && Vector3.Distance(o.transform.position, at) <= range && AddressOf(o) == address)
                .ToArray();

        private static string Listing(DynamicObject[] objects) =>
            objects.Length + ": " + string.Join(", ", objects.Select(o =>
                $"{o.name} at {o.transform.position} scene {o.IsSceneObject()} original {o.GetComponent<WorldDynamicObject>()?.IsOrignalObject()}").ToArray());

        private IEnumerator TwinSetup(string section, Twin twin)
        {
            // P is where the artifact is before the player lands on it, when it is loaded by then.
            var early = SceneArtifact(ringPlace, 30);
            Vector3? seen = early ? early.GetRigidbody().transform.position : (Vector3?)null;
            yield return Go(ringPlace);
            DynamicObject ring = null;
            yield return Until(() => ring = SceneArtifact(ringPlace, 30), 10f);
            if (!ring) { Check(section + ": the scene original is there", false, ringPlace.ToString()); yield break; }
            twin.P = seen ?? ring.GetRigidbody().transform.position;
            twin.Address = AddressOf(ring);
            var ringRecord = Tracker.Of(ring);
            Info($"{section}: P {twin.P}, read {(seen.HasValue ? "before" : "after")} the teleport, record {(ringRecord != null ? $"yes, origin {ringRecord.Origin}, safe {ringRecord.OriginSafe}" : "none")}");

            bool hasAway = false;
            var direction = Vector3.zero;
            for (int d = 0; d < 8 && !hasAway; d++)
            {
                direction = Quaternion.Euler(0, d * 45, 0) * Vector3.forward;
                hasAway = TryGround(twin.P + direction * 40, out twin.Away) && ModWorld.WaterDepth(twin.Away) == 0;
            }
            bool hasMid = hasAway && TryGround(twin.P + direction * 20, out twin.Mid);
            float fromP = Vector3.Distance(twin.Mid, twin.P), fromAway = Vector3.Distance(twin.Mid, twin.Away);
            bool fine = hasMid && fromP <= 28 && fromAway <= 28;
            Check(section + ": MID is within 28 m of P and AWAY", fine, $"AWAY {twin.Away} ({hasAway}), MID {twin.Mid}: {fromP:F1} m and {fromAway:F1} m");
            if (!fine) yield break;

            yield return Go(twin.Mid);
            ring.GetComponent<WorldDynamicObject>().ForceReplacement();
            Record copy = null;
            var swapped = new Outcome();
            yield return Until(() => (copy = Tracker.ByItem.Values.FirstOrDefault(r => r.Item && r.Managed
                && Vector3.Distance(r.Origin, twin.P) <= AtP)) != null, 10f, swapped);
            Check(section + ": the swap leaves a copy with a record", swapped.Ok);
            // Off P: go on with the artifact's nearest record, if there is one at all.
            if (!swapped.Ok)
                copy = Tracker.ByItem.Values.Where(r => r.Item && r.Managed && AddressOf(r.Item) == twin.Address)
                    .OrderBy(r => Vector3.Distance(r.Origin, twin.P)).FirstOrDefault();
            if (copy == null) yield break;
            twin.Copy = new Spawned { Called = true, Go = copy.Item.gameObject };
            made.Add(twin.Copy.Go);
            everMade.Add(twin.Copy.Go);
            Check(section + ": the copy is from a scene", copy.FromScene);

            Mover.Place(copy, twin.Away);
            var kept = new Outcome();
            yield return Until(() => twin.Copy.Record != null && twin.Copy.Record.Kept, 5f, kept);
            Check(section + ": the copy is kept", kept.Ok, twin.Copy.Record != null ? Where(twin.Copy) + ", keep failed " + twin.Copy.Record.KeepFailed : "gone");
            if (!kept.Ok) yield break;
            yield return Wait(2f);
            bool there = twin.Copy.Record != null && Vector3.Distance(twin.Copy.Record.Position, twin.Away) <= 3;
            Check(section + ": it is still at AWAY 2 s later", there, Where(twin.Copy));
            twin.Ok = twin.Copy.Record != null;
        }

        /// <summary>The player goes 600 m from P, and P's square and the copy's unload.</summary>
        private IEnumerator LeaveTwin(string section, Twin twin, Outcome result)
        {
            var away = default(Vector3);
            bool found = false;
            yield return FindDry(twin.P, twin.P.y, landward, (at) => { away = at; found = true; });
            if (!found) { Check(section + ": a dry point 600 m from P", false); yield break; }
            var copyAt = twin.Copy.Record != null ? twin.Copy.Record.Position : twin.Away;
            var gone = new Outcome();
            yield return Until(() => SquareGone(twin.P) && SquareGone(copyAt), 60f, gone);
            Check(section + ": P's square and the copy's unload", gone.Ok, $"{gone.Seconds:F1} s");
            if (!gone.Ok) yield break;

            // The game unloads a square's scene later, one at a time.
            var drained = new Outcome();
            yield return Until(() => SceneGone(twin.P) && SceneGone(copyAt) && QueueEmpty, 120f, drained);
            Check(section + ": P's scene and the copy's are really gone and the scene queue is empty", drained.Ok,
                  $"{drained.Seconds:F1} s, queue {HawkSceneManager.GetAwaitingLoadingCount()}");
            result.Ok = gone.Ok && drained.Ok;

            var pinned = new Outcome();
            yield return Until(() => twin.Copy.Go && twin.Copy.Go.transform.Find("Physics Holder"), 10f, pinned);
            Check(section + ": the game pins the swapped copy", pinned.Ok,
                  $"y {(twin.Copy.Go ? twin.Copy.Go.transform.position.y.ToString("F2") : "none, destroyed")} (AWAY {twin.Away.y:F2})");
        }

        // Once a second: a line when anything changed, and one every 10 s anyway.
        private IEnumerator TraceTwin(string section, Twin twin)
        {
            string last = null;
            float printed = 0;
            var copyAt = twin.Away;
            while (true)
            {
                var go = twin.Copy.Go;
                var record = twin.Copy.Record;
                if (go) copyAt = go.transform.position;
                var item = twin.Copy.Item;
                var world = go ? go.GetComponent<WorldDynamicObject>() : null;
                string copy = !go ? "copy destroyed"
                    : $"copy alive at {go.transform.position:F1}, y {go.transform.position.y:F2}, pin {(bool)go.transform.Find("Physics Holder")}, scene '{go.scene.name}', "
                      + $"may change scene {(world ? world.IsAllowedSceneChange().ToString() : "?")}, "
                      + (record == null ? $"no record ({(item ? "item there" : "no item")})"
                          : $"kept {record.Kept}, keep failed {record.KeepFailed}, clock {record.Clock:F0}, twin {record.Twin != null}");
                string line = $"{copy}; square gone P {SquareGone(twin.P)}, copy {SquareGone(copyAt)}; "
                              + $"player {(Player.Position.HasValue ? Player.Position.Value.ToString("F0") : "none")}, dead {Player.IsDead}; "
                              + $"originals at P {Objects(twin.Address, twin.P, AtP).Count(o => o.GetComponent<WorldDynamicObject>() && o.GetComponent<WorldDynamicObject>().IsOrignalObject())}; "
                              + $"scene gone P {SceneGone(twin.P)}, copy {SceneGone(copyAt)}; queue {HawkSceneManager.GetAwaitingLoadingCount()}";
                if (line != last || Time.time - printed >= 10)
                {
                    Info($"{section} trace t={Time.time:F1}: {line}");
                    last = line;
                    printed = Time.time;
                }
                yield return new WaitForSeconds(1f);
            }
        }

        private IEnumerator TwinTimer()
        {
            if (!Need("10", (hasShore, "SHORE and SEA"), (artifact != null, "RING"))) yield break;
            var twin = new Twin();
            yield return TwinSetup("10", twin);
            if (!twin.Ok) yield break;
            var name = Game.NameOf(twin.Copy.Item);
            Tuning.TimeoutOverride = 300;
            int failed = Failed;
            Told.Clear();
            Said.Clear();
            var trace = StartCoroutine(TraceTwin("10", twin));
            try
            {
                int died = deaths;
                var left = new Outcome();
                yield return LeaveTwin("10", twin, left);
                if (!left.Ok) yield break;
                Away("10", twin, died);
                bool alive = twin.Copy.Go && twin.Copy.Record != null && twin.Copy.Record.Kept;
                Check("10: the copy is alive and kept", alive, Where(twin.Copy));
                if (!alive) yield break;
                Info($"10: clock {twin.Copy.Record.Clock:F1} when the timeout is set to 20 s");
                Tuning.TimeoutOverride = 20;
                var destroyed = new Outcome();
                yield return Until(() => !twin.Copy.Go, 40f, destroyed);
                Check("10: the copy is destroyed, not moved", destroyed.Ok, $"{destroyed.Seconds:F1} s, {(destroyed.Ok ? "" : Where(twin.Copy))}");
                Check("10: the feed says so", Told.Contains(Texts.BackHome(name)), string.Join(" | ", Told.ToArray()));
                Check("10: the mod says DestroyOurs (timeout)", Said.Any(s => s != null && s.Contains("DestroyOurs (timeout)")), string.Join(" | ", Said.ToArray()));
                if (!destroyed.Ok) yield break;
                Tuning.TimeoutOverride = 300;

                yield return Go(twin.P);
                var loaded = new Outcome();
                yield return Until(() => QueueEmpty && !SceneGone(twin.P), 120f, loaded);
                Check("10: P's scene is loaded again and the queue is empty", loaded.Ok, $"{loaded.Seconds:F1} s");
                var back = new Outcome();
                yield return Until(() => OriginalAt(twin.Address, twin.P, AtP), 30f, back);
                Check("10: the scene brings a fresh original back at P", back.Ok,
                      $"{back.Seconds:F1} s; within 10 m {Listing(Objects(twin.Address, twin.P, 10))}");
                var atP = Objects(twin.Address, twin.P, 3);
                Check("10: exactly one within 3 m of P", atP.Length == 1, Listing(atP));
                var atAway = Objects(twin.Address, twin.Away, 3);
                Check("10: none within 3 m of AWAY", atAway.Length == 0, Listing(atAway));
            }
            finally
            {
                StopCoroutine(trace);
                Tuning.TimeoutOverride = 300;
                if (Failed > failed)
                {
                    Info("10: the feed: " + string.Join(" | ", Told.ToArray()));
                    Info("10: the mod said: " + string.Join(" | ", Said.ToArray()));
                }
            }
        }

        private void Away(string section, Twin twin, int died)
        {
            Check(section + ": the player did not die on the way", deaths == died, $"{deaths - died} deaths");
            var original = OriginalAt(twin.Address, twin.P, AtP);
            Check(section + ": no original is at P while the player is away", original == null, original ? original.name + " at " + original.transform.position : "");
            Check(section + ": the mod did nothing to the copy on the way", Said.Count == 0, string.Join(" | ", Said.ToArray()));
        }

        private IEnumerator TwinBothAlive()
        {
            if (!Need("10b", (hasShore, "SHORE and SEA"), (artifact != null, "RING"))) yield break;
            var twin = new Twin();
            yield return TwinSetup("10b", twin);
            if (!twin.Ok) yield break;

            var direction = twin.Away - twin.P;
            direction.y = 0;
            direction.Normalize();
            var stand = default(Vector3);
            bool found = false;
            for (int d = 0; d < 8 && !found; d++)
                found = TryGround(twin.P - Quaternion.Euler(0, d * 45, 0) * direction * 60, out stand) && ModWorld.WaterDepth(stand) == 0
                        && Vector3.Distance(stand, twin.Away) > 31;
            Check("10b: BACK is dry, 60 m from P and over 31 m from AWAY", found,
                  $"P {twin.P}, AWAY {twin.Away}, last tried {stand}, {Vector3.Distance(stand, twin.Away):F1} m from AWAY");
            if (!found) yield break;

            int failed = Failed, died = deaths;
            Told.Clear();
            Said.Clear();
            var trace = StartCoroutine(TraceTwin("10b", twin));
            try
            {
                var left = new Outcome();
                yield return LeaveTwin("10b", twin, left);
                if (!left.Ok) yield break;
                Away("10b", twin, died);
                yield return Go(stand);
                var loaded = new Outcome();
                yield return Until(() => QueueEmpty && !SceneGone(twin.P), 120f, loaded);
                Check("10b: P's scene is loaded again and the queue is empty", loaded.Ok,
                      $"{loaded.Seconds:F1} s, AWAY square gone {SquareGone(twin.Away)}");
                var back = new Outcome();
                yield return Until(() => OriginalAt(twin.Address, twin.P, AtP), 30f, back);
                Check("10b: a fresh original is at P", back.Ok, $"{back.Seconds:F1} s");
                var noted = new Outcome();
                yield return Until(() => Said.Any(s => s != null && s.Contains("a fresh original appeared")), 5f, noted);
                Check("10b: the mod saw the fresh original", noted.Ok, string.Join(" | ", Said.ToArray()));
                var seen = new Outcome();
                yield return Until(() => twin.Copy.Record != null && Twins.Alive(twin.Copy.Record), 5f, seen);
                Check("10b: the copy knows its twin", seen.Ok, Where(twin.Copy));
                if (!seen.Ok) yield break;
                var stays = new Outcome();
                yield return Stays(() => twin.Copy.Go && Vector3.Distance(twin.Copy.Record.Position, twin.Away) <= 2, 5f, stays);
                Check("10b: the copy stays alive at AWAY for 5 s", stays.Ok, Where(twin.Copy));
                if (!stays.Ok && twin.Copy.Record == null) yield break;

                var toward = twin.P + direction * 1.5f;
                if (!TryGround(toward, out var near)) near = toward;
                Mover.Place(twin.Copy.Record, near);
                var destroyed = new Outcome();
                yield return Until(() => !twin.Copy.Go, 5f, destroyed);
                Check("10b: brought home beside its twin, the copy is destroyed", destroyed.Ok, $"{destroyed.Seconds:F1} s {Where(twin.Copy)}");
                if (!destroyed.Ok) yield break;
                Check("10b: the mod says DestroyOurs (twin)", Said.Any(s => s != null && s.Contains("DestroyOurs (twin)")), string.Join(" | ", Said.ToArray()));
                var atP = Objects(twin.Address, twin.P, 3);
                Check("10b: exactly one within 3 m of P, an original",
                      atP.Length == 1 && atP[0].GetComponent<WorldDynamicObject>().IsOrignalObject(), Listing(atP));
                Info("10b: rule 3 with a live twin also ends in DestroyOurs; not run here");
            }
            finally
            {
                StopCoroutine(trace);
                if (Failed > failed)
                {
                    Info("10b: the feed: " + string.Join(" | ", Told.ToArray()));
                    Info("10b: the mod said: " + string.Join(" | ", Said.ToArray()));
                }
            }
        }
    }
}
