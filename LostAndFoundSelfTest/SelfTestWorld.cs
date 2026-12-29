using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using LostAndFound;
using ModdingToolkit;
using UnityEngine;

namespace LostAndFoundSelfTest
{
    // Sections 11 to 13: switching off and on, leaving the world, and the flood of Disasters.
    public partial class SelfTest
    {
        private static bool Claimed(Rigidbody body) => ModPhysics.IsClaimed(body, out var by, out _) && by == Plugin.Instance;

        private IEnumerator Off()
        {
            if (!Need("11", (hasShore, "SHORE and SEA"), (hasInland, "INLAND"), (artifact != null, "ARTIFACT"))) yield break;
            yield return Go(shore);
            var floating = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, floating, "the floating artifact");
            if (floating.Record == null) yield break;
            Mover.Place(floating.Record, Under(sea));
            var calm = new Outcome();
            yield return Until(() => floating.Record.Wet && AtSurface(floating) && floating.Record.Body.velocity.magnitude < 0.3f, 20f, calm);
            Check("11: one artifact floats", calm.Ok, Floating(floating));
            var kept = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, kept, "the kept artifact");
            if (kept.Record == null) yield break;
            var holds = new Outcome();
            yield return Until(() => kept.Record.Kept && floating.Record.Kept, 10f, holds);
            Check("11: both are kept", holds.Ok);

            Counts("at section 11");
            var both = new[] { floating, kept };
            var allowed = both.Select(s => s.Record.WasAllowed).ToArray();
            var bodies = both.Select(s => s.Record.Body).ToArray();
            var worlds = both.Select(s => s.Record.World).ToArray();
            try
            {
                Plugin.Enabled.Value = false;
                Check("11: off, the tracker is empty", Tracker.ByItem.Count == 0, Tracker.ByItem.Count.ToString());
                Check("11: off, no claim of ours is left", !bodies.Any(Claimed));
                Check("11: off, the scene switch is back as it was", worlds.Select(w => w.IsAllowedSceneChange()).SequenceEqual(allowed),
                      string.Join(", ", worlds.Select(w => w.IsAllowedSceneChange().ToString()).ToArray()));
                Check("11: off, nothing is parked", bodies.All(b => !b.isKinematic) && worlds.All(w => w.IsMoveSceneOnChunkChanged()));
                var sunk = new Outcome();
                yield return Until(() => SeaLevel(floating.Go.transform.position) - bodies[0].worldCenterOfMass.y > 1, 20f, sunk);
                Check("11: off, the floating one sinks", sunk.Ok, Floating(floating));
            }
            finally { Plugin.Enabled.Value = true; }

            var records = new Outcome();
            yield return Until(() => floating.Record != null && kept.Record != null, 5f, records);
            Check("11: on again, both have records", records.Ok);
            var up = new Outcome();
            yield return Until(() => AtSurface(floating), 15f, up);
            Check("11: the sunk one floats again", up.Ok, Floating(floating));

            var born = new Spawned();
            yield return Make(artifact, Under(sea), born, "the artifact spawned in deep water");
            if (!born.Called) yield break;
            var recorded = new Outcome();
            yield return Until(() => born.Record != null, 2f, recorded);
            Check("11: spawned in the water, it has a record", recorded.Ok);
            if (!recorded.Ok) yield break;
            Check("11: and its water", born.Record.Waters.Count > 0);
            var up2 = new Outcome();
            yield return Until(() => born.Go && AtSurface(born) && born.Record != null && born.Record.Body.velocity.magnitude < 0.5f, 20f, up2);
            Check("11: spawned in the water, it comes to the surface", up2.Ok, $"{up2.Seconds:F1} s, {Floating(born)}");
            var alive = new Outcome();
            yield return Stays(() => born.Go && AtSurface(born), 5f, alive);
            Check("11: and it is still there 5 s later", alive.Ok, Floating(born));
        }

        private IEnumerator Leave()
        {
            var errors = new List<string>();
            int others = 0;
            EventHandler<LogEventArgs> mine = (_, e) =>
            {
                if ((e.Level & (LogLevel.Error | LogLevel.Fatal)) != 0) errors.Add(e.Data?.ToString());
            };
            Application.LogCallback thrown = (text, trace, type) =>
            {
                if (type != LogType.Exception) return;
                if (trace.Contains("LostAndFound.")) errors.Add(text + "\n" + trace);
                else others++;
            };
            string left = null;
            Action<WorldKind> unloading = _ =>
                left = $"{Tracker.ByItem.Count} tracked, {Tracker.Graves.Count} graves, {Tracker.Ignored.Count} ignored";

            var before = everMade.ToArray();
            Info($"12: {before.Count(go => go)} of the run's objects and {Tracker.ByItem.Count} records before leaving");
            // Subscribed after the mod's own handler, so it has run by then.
            ModWorld.Unloading += unloading;
            Plugin.LogLines.LogEvent += mine;
            Application.logMessageReceived += thrown;
            try
            {
                var reload = new Outcome();
                yield return ReloadWorld(reload);
                Check("12: the world loads again", reload.Ok);
                Check("12: the tracker, graves and ignored are empty after the unload", left == "0 tracked, 0 graves, 0 ignored", left ?? "no unload seen");
                Check("12: no error from the mod", errors.Count == 0, string.Join(" | ", errors.Take(3).ToArray()));
                Info($"12: {others} exceptions from elsewhere while leaving and loading");
                Check("12: no object of the earlier sections exists", before.All(go => !go), before.Count(go => go).ToString());
            }
            finally
            {
                ModWorld.Unloading -= unloading;
                Plugin.LogLines.LogEvent -= mine;
                Application.logMessageReceived -= thrown;
            }
        }

        // ================================================================== 13: the flood

        private const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private Type flood;

        private object Flood(string name, params object[] args)
        {
            var method = flood.GetMethod(name, Statics) ?? throw new MissingMethodException(flood.FullName, name);
            return method.Invoke(null, args);
        }

        private bool FloodOn => (bool)(flood.GetProperty("On", Statics) ?? throw new MissingMemberException(flood.FullName, "On")).GetValue(null);

        private void EndFlood()
        {
            if (flood != null && FloodOn) Flood("End", true);
        }

        private IEnumerator Disasters()
        {
            if (!PluginLoaded(DisastersGuid)) { Skip("13 disasters", "Disasters isn't loaded"); yield break; }
            if (!Need("13", (hasShore, "SHORE and SEA"), (hasInland, "INLAND"), (artifact != null, "ARTIFACT"))) yield break;
            flood = Type.GetType("Disasters.Water.HighWater, Disasters");
            if (flood == null) { Check("13: Disasters has Water.HighWater", false); yield break; }
            var up = new Outcome();
            yield return Until(() => Player.Position.HasValue && UnitySingleton<WorldManager>.InstanceExists, 30f, up);
            QuietDisasters();
            yield return Go(shore);

            var a = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, a, "artifact A");
            if (a.Record == null) yield break;
            Mover.Place(a.Record, Under(sea));
            var calm = new Outcome();
            yield return Until(() => a.Record.Wet && AtSurface(a) && a.Record.Body.velocity.magnitude < 0.3f, 20f, calm);
            Check("13: A floats", calm.Ok, Floating(a));
            var b = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, b, "artifact B");
            if (b.Record == null) yield break;
            var rest = new Outcome();
            yield return AtRest(b, 10f, rest);
            Check("13: B lies at INLAND", rest.Ok, Where(b));
            var lay = b.Record.Position;
            Vector3 originA = a.Record.Origin, originB = b.Record.Origin;
            var items = new[] { a, b };

            try
            {
                object[] begin = { (Func<Vector3, bool>)(p => true), null, 0u };
                bool begun = (bool)Flood("Begin", begin);
                Check("13: the water rises", begun, begin[1] as string);
                if (!begun) yield break;
                yield return new WaitForFixedUpdate();
                TryGround(lay, out var under);
                Flood("Level", (double)(under.y + 4));
                var wet = new Outcome();
                yield return Until(() => b.Record.Wet, 60f, wet);
                Check("13: B gets wet", wet.Ok, Floating(b));

                Func<bool> raised = () => items.All(s => Mathf.Abs(s.Record.Body.worldCenterOfMass.y - SeaLevel(s.Record.Position)) <= 0.6f
                                                         && Claimed(s.Record.Body));
                var there = new Outcome();
                yield return Until(raised, 30f, there);
                var stays = new Outcome();
                if (there.Ok) yield return Stays(raised, 10f, stays);
                Check("13: A and B float at the raised sea, claimed, for 10 s", there.Ok && stays.Ok,
                      $"A {Floating(a)}, claimed {a.Record != null && Claimed(a.Record.Body)}; B {Floating(b)}, claimed {b.Record != null && Claimed(b.Record.Body)}");

                Flood("End", false);
                var over = new Outcome();
                yield return Until(() => !FloodOn, 300f, over);
                Check("13: the flood ends", over.Ok, $"{over.Seconds:F0} s");
                var still = new Outcome();
                yield return Until(() => items.All(s => s.Record.Body.velocity.magnitude < 0.1f), 60f, still);
                Check("13: both come to rest", still.Ok);

                Check("13: both are alive with their records", items.All(s => s.Go && s.Record != null), $"A {Where(a)}; B {Where(b)}");
                if (!items.All(s => s.Go && s.Record != null)) yield break;
                Check("13: the origins are the same", a.Record.Origin == originA && b.Record.Origin == originB);
                foreach (var (item, name) in new[] { (a, "A"), (b, "B") })
                {
                    var position = item.Record.Position;
                    float surface = SeaLevel(position);
                    bool floats = Mathf.Abs(item.Record.Body.worldCenterOfMass.y - surface) <= 0.6f;
                    bool lies = Physics.Raycast(position, Vector3.down, Game.HeightOf(item.Item) / 2 + 1, Game.GroundMask, QueryTriggerInteraction.Ignore);
                    Check($"13: {name} doesn't hover", floats || lies, $"at {position}, water {surface:F2}");
                    if (!item.Record.Kept) continue;
                    var held = new Outcome();
                    yield return Until(() => !item.Record.World.IsAllowedSceneChange(), 2f, held);
                    Check($"13: {name} is still kept", held.Ok);
                }
                bool stands = OnGround(b, out var ground);
                Check("13: B is on dry ground", stands && ModWorld.WaterDepth(ground) == 0, stands ? ground.ToString() : "no ground under it");
                Info($"13: B ended at {b.Record.Position}, {Vector3.Distance(b.Record.Position, lay):F1} m from where it lay");
            }
            finally { EndFlood(); }
        }
    }
}
