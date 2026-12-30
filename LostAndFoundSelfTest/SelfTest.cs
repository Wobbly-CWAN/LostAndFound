using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using BepInEx;
using HarmonyLib;
using HawkNetworking;
using LostAndFound;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LostAndFoundSelfTest
{
    // Never released. The toolkit's runner starts the game, loads a save slot, runs WorldChecks and quits.
    [BepInPlugin("cwan.lostandfoundselftest", "LostAndFoundSelfTest", "0.0.1")]
    [BepInDependency("cwan.moddingtoolkit")]
    // Soft, so a mod that failed to load is a FAIL line below instead of a silent skip of the whole test.
    [BepInDependency("cwan.lostandfound", BepInDependency.DependencyFlags.SoftDependency)]
    public partial class SelfTest : SelfTestPlugin
    {
        private const string DisastersGuid = "cwan.disasters";

        // The whole run is longer than the kit's default, and the flood section alone can wait 300 s for the sea.
        protected override float WorldLimit => 3600f;
        protected override float SectionLimit => 900f;

        /// <summary>What the game's spawn gave back. Go is Unity-null once the object is destroyed.</summary>
        private sealed class Spawned
        {
            internal bool Called;
            internal GameObject Go;
            internal string NetId;
            internal DynamicObject Item => Go ? Go.GetComponent<DynamicObject>() : null;
            internal Record Record => Tracker.Of(Item);
        }

        private readonly List<GameObject> made = new List<GameObject>();
        private readonly List<GameObject> everMade = new List<GameObject>();
        private static readonly List<string> Told = new List<string>();
        // The mod's own log lines.
        private static readonly List<string> Said = new List<string>();
        // The mod's warnings and errors.
        private static readonly List<string> Bad = new List<string>();
        // Who got a feed line.
        private static readonly List<object> ToldWho = new List<object>();

        private ConfigEntry<bool> mute, muteCheck, onlySplit;
        private ConfigEntry<int> mpTimeout;
        private ConfigEntry<string> only;
        private EventHandler<BepInEx.Logging.LogEventArgs> said;

        private bool? wasEnabled;
        private object pace, paceWas;
        private PropertyInfo paceValue;

        private Coroutine deathWatch;
        private int deaths;

        // Logs each time the player dies or loses their character, and when they are back.
        private IEnumerator DeathWatch()
        {
            bool down = false;
            var last = Vector3.zero;
            while (true)
            {
                if (Net.LocalPlayers.Count > 0)
                {
                    bool? dead = Player.IsDead;
                    var position = Player.Position;
                    bool now = dead == true || !position.HasValue;
                    if (now != down)
                    {
                        if (now)
                        {
                            deaths++;
                            Info($"[death watch] dead at {last}, t={Time.time:F1} (dead flag {dead}, position {position.HasValue})");
                        }
                        else Info($"[death watch] alive again at {position.Value}, t={Time.time:F1}");
                        down = now;
                    }
                    if (!now) last = position.Value;
                }
                yield return new WaitForSeconds(0.5f);
            }
        }

        private Coroutine paceWatch;

        // Says when the game runs behind real time or a frame stalls, a span of 10 real seconds at a time.
        private IEnumerator PaceWatch()
        {
            Info($"[pace] maximumDeltaTime {Time.maximumDeltaTime:F3}, fixedDeltaTime {Time.fixedDeltaTime:F3}, targetFrameRate {Application.targetFrameRate}, vSync {QualitySettings.vSyncCount}");
            while (true)
            {
                float r0 = Time.realtimeSinceStartup, g0 = Time.time, longest = 0;
                int f0 = Time.frameCount;
                while (Time.realtimeSinceStartup - r0 < 10f)
                {
                    yield return null;
                    longest = Mathf.Max(longest, Time.unscaledDeltaTime);
                }
                float real = Time.realtimeSinceStartup - r0, game = Time.time - g0;
                if (game >= real * 0.9f && longest <= 0.5f) continue;
                slowSpans++;
                Info($"[pace] SLOW real +{real:F1} s, game +{game:F1} s, {Time.frameCount - f0} frames, longest frame {longest:F2} s, scene queue {HawkSceneManager.GetAwaitingLoadingCount()}");
            }
        }

        /// <summary>A line with the time, so that durations can be read from the log.</summary>
        private void Stamp(string section) => Info($"section {section} at {Time.realtimeSinceStartup:F1} s real, {Time.time:F1} game, frame {Time.frameCount}");

        private IEnumerator Stamped(string what, IEnumerator body, float limit = -1f)
        {
            Stamp(what);
            return Guard(what, body, limit);
        }

        // Both sides of a network run. No Lost and Found type here: a guest has no mod.
        private void Awake()
        {
            mute = BindConfig("SelfTest", "Mute", true, "Keep the game silent for the whole run.");
            muteCheck = BindConfig("SelfTest", "MuteCheck", false, "Unmute for 8 s at the end of section 14, so that a recording can prove the meter.");
            onlySplit = BindConfig("SelfTest", "OnlySplit", false, "Run only sections 0, 1 and 14.");
            mpTimeout = BindConfig("SelfTest", "MpTimeout", 20, "Seconds for the mod's timeout in the split-screen and network sections that wait for it.");
            only = BindConfig("SelfTest", "Only", "", "Network sections to run, e.g. N0,N1. Empty for all.");
            Mute.Install(Info, mute.Value);
        }

        private void SetUpMod()
        {
            Tuning.TimeoutOverride = 300;
            wasEnabled = Plugin.Enabled.Value;
            Plugin.Enabled.Value = true;
            QuietDisasters();
            Ears();
            HandDrive.Install(line => { handLines.Add(line); Info(line); });
            said = (_, e) =>
            {
                Said.Add(e.Data?.ToString());
                if ((e.Level & (BepInEx.Logging.LogLevel.Warning | BepInEx.Logging.LogLevel.Error | BepInEx.Logging.LogLevel.Fatal)) != 0)
                    Bad.Add(e.Data?.ToString());
            };
            Plugin.LogLines.LogEvent += said;
        }

        protected override IEnumerator WorldChecks()
        {
            if (!PluginLoaded("cwan.lostandfound"))
            {
                yield return Stamped("1 loaded", Loaded());
                yield break;
            }
            SetUpMod();
            deathWatch = StartCoroutine(DeathWatch());
            paceWatch = StartCoroutine(PaceWatch());

            yield return Stamped("0 places", Places());
            yield return Stamped("1 loaded", Loaded());
            if (onlySplit.Value)
            {
                yield return Clean();
                yield return Stamped("14 split", Split(), 2400f);
                Info($"pace: {slowSpans} slow 10 s spans, {slowWaits} slow waits");
                yield break;
            }
            yield return Stamped("2 list", List());
            yield return Clean();
            yield return Stamped("3 float", Float());
            yield return Clean();
            yield return Stamped("3h hooks", Hooks());
            RemoveMask();
            yield return Clean();
            yield return Stamped("4 shallow", Shallow());
            yield return Clean();
            yield return Stamped("5 barrier", BarrierRescue());
            yield return Stamped("5b float again", FloatAgain());
            yield return Clean();
            yield return Stamped("6 search", Search());
            RemoveBarrier();
            yield return Clean();
            yield return Stamped("7 keep", KeepAcrossUnload());
            yield return Clean();
            yield return Stamped("8 timer", Timer());
            yield return Clean();
            yield return Stamped("8p cave", Cave(), 900f);
            yield return Clean();
            Counts("after 8p");
            yield return Stamped("9 origin", Origin());
            yield return Clean();
            yield return Stamped("10 twin", TwinTimer(), 900f);
            yield return Clean();
            yield return Stamped("10b twin, both alive", TwinBothAlive(), 900f);
            yield return Clean();
            Counts("after 10b");
            // Section 11's items stay, so that section 12 has something loaded to lose.
            yield return Stamped("11 off", Off());
            yield return Stamped("12 leave", Leave());
            made.Clear();
            yield return Stamped("13 disasters", Disasters());
            yield return Clean();
            yield return Stamped("14 split", Split(), 2400f);
            Info($"pace: {slowSpans} slow 10 s spans, {slowWaits} slow waits");
        }

        // A guest without the mod gets here too: nothing that names a mod type may be in this method.
        protected override void Restore()
        {
            if (PluginLoaded("cwan.lostandfound")) RestoreMod();
            EndFlood();
            RemoveBarrier();
            RemoveMask();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RestoreMod()
        {
            Tuning.TimeoutOverride = 0;
            HandDrive.Clear();
            if (deathWatch != null) StopCoroutine(deathWatch);
            if (paceWatch != null) StopCoroutine(paceWatch);
            if (said != null) Plugin.LogLines.LogEvent -= said;
            if (wasEnabled.HasValue) Plugin.Enabled.Value = wasEnabled.Value;
            if (paceValue != null) paceValue.SetValue(pace, paceWas);
        }

        private IEnumerator Loaded()
        {
            bool loaded = PluginLoaded("cwan.lostandfound");
            Check("Lost and Found is loaded", loaded);
            if (!loaded) yield break;
            string off = Plugin.PartsOff();
            Check("every part hooked the game", off.Length == 0, off);
            int listed = ItemRules.Items.Count, excluded = ItemRules.Excluded.Count;
            Check("the item lists parsed", listed > 0 && excluded > 0, listed + " listed, " + excluded + " excluded");
            Check("at least 100 ids are listed", listed >= 100, listed.ToString());
            Check("14 ids are excluded", excluded == 14, excluded.ToString());
        }

        // Disasters' own random events would throw the test items around in the middle of a section.
        private void QuietDisasters()
        {
            if (!PluginLoaded(DisastersGuid)) return;
            try
            {
                var settings = Type.GetType("Disasters.Settings, Disasters", true);
                const BindingFlags all = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                var entry = settings.GetProperty("HowOften", all)?.GetValue(null) ?? settings.GetField("HowOften", all).GetValue(null);
                var value = entry.GetType().GetProperty("Value");
                var was = value.GetValue(entry);
                value.SetValue(entry, Enum.Parse(value.PropertyType, "Off"));
                if (paceValue == null) paceWas = was;
                pace = entry;
                paceValue = value;
                Info("Disasters' random events are off for the run (was " + paceWas + ")");
            }
            catch (Exception e) { Check("Disasters' random events can be switched off", false, e.ToString()); }
        }

        // ================================================================== the feed

        private void Ears()
        {
            var ears = ModPatches.Group(this, "lost ears", g => g.Patch(
                typeof(ModNotify).GetMethods().First(m => m.Name == "Show"),
                postfix: new HarmonyMethod(typeof(SelfTest), nameof(Heard))));
            Check("the feed can be listened to", ears.Active, ears.Error);
        }

        private static void Heard(object __0, object __1, string __3)
        {
            if (!ReferenceEquals(__0, Plugin.Instance)) return;
            Told.Add(__3);
            ToldWho.Add(__1);
        }

        // ================================================================== what only a game run can show

        /// <summary>How many items the tracker holds, to see whether that grows.</summary>
        private void Counts(string when) =>
            Info($"counts {when}: {Tracker.ByItem.Count} records, {Tracker.ByItem.Values.Count(r => r.Kept)} kept, {Time.realtimeSinceStartup:F0} s after start");

        /// <summary>Origins and bodies of everything the tracker holds.</summary>
        private void Survey()
        {
            var records = Tracker.ByItem.Values.Where(r => r.Item).ToArray();
            var unsafeOnes = records.Where(r => !r.OriginSafe).ToArray();
            Info($"survey: {records.Length} records, {records.Count(r => r.FromScene)} from a scene, {unsafeOnes.Length} with an unsafe origin, "
                 + $"{records.Count(r => r.OriginAreaPath != null)} with an origin in a scene of its own, {records.Count(r => r.KeepFailed)} keep failed");
            foreach (var r in records.Where(r => !r.OriginSafe || r.OriginAreaPath != null))
                Info($"survey origin: {Game.NameOf(r.Item)} safe {r.OriginSafe}, area '{r.OriginAreaPath}', from scene {r.FromScene}, at {r.Origin}");
            foreach (var group in records.GroupBy(r => Game.NameOf(r.Item)))
            {
                var r = group.First();
                int bodies = r.Item.GetComponentsInChildren<Rigidbody>().Length;
                bool other = r.Body.transform != r.Item.transform;
                bool nwh = r.Item.GetComponentsInChildren<Component>(true).Any(c => c && c.GetType().Name == "WaterObject");
                if (bodies > 1 || other || nwh)
                    Info($"survey body: {group.Key} x{group.Count()}: {bodies} rigidbodies, body on another transform {other}, WaterObject {nwh}");
            }
        }

        /// <summary>Waits for the mod's check of a move home and logs how far off the item is.</summary>
        private IEnumerator Arrived(string what, Spawned item)
        {
            yield return Until(() => item.Record == null || item.Record.ReturnedAt == 0, 8f);
            Info($"{what}: after the return check {Where(item)}");
        }

        // ================================================================== helpers

        // The mod's clock and the physics run on Time.time, which the game holds to two physics steps a frame
        // (GameInstance: maximumDeltaTime = 2 * fixedDeltaTime), so under 30 frames a second it falls behind real time.
        private const float RealPerGame = 8f, RealExtra = 30f;
        private static int slowWaits, slowSpans;

        private new static IEnumerator Until(Func<bool> cond, float timeout, Outcome result = null)
        {
            float g0 = Time.time, r0 = Time.realtimeSinceStartup, ceiling = timeout * RealPerGame + RealExtra;
            bool ok;
            while (true)
            {
                try { ok = cond(); } catch { ok = false; }
                if (ok || Time.time - g0 > timeout || Time.realtimeSinceStartup - r0 > ceiling) break;
                yield return null;
            }
            float game = Time.time - g0, real = Time.realtimeSinceStartup - r0;
            if (!ok && game <= timeout) { slowWaits++; Info($"SLOW WAIT: gave up after {real:F0} real s with {game:F1} of {timeout:F0} game s gone"); }
            else if (real > game * 2 + 2) Info($"slow: {game:F1} game s took {real:F1} real s");
            if (result != null) { result.Ok = ok; result.Seconds = game; }
        }

        private new static IEnumerator Wait(float seconds) => Until(() => false, seconds);

        private static ModPlayer Player => Net.LocalPlayers[0];

        private static bool SquareGone(Vector3 position) =>
            !UnitySingleton<WorldManager>.Instance.IsChunkLoaded(WorldManager.WorldToChunkSpace(position));

        private IEnumerator Go(Vector3 position, Outcome result = null) => GoPlayer(Player, position, result);

        private IEnumerator GoPlayer(ModPlayer who, Vector3 position, Outcome result = null)
        {
            ModMoveResult moved = null;
            var o = new Outcome();
            for (int attempt = 0; attempt < 2; attempt++)
            {
                moved = null;
                who.Teleport(this, position + Vector3.up * 0.2f, null, r => moved = r);
                yield return Until(() => moved != null && (moved.Status == ModMoveStatus.Dead || !SquareGone(position)), 40f, o);
                if (attempt > 0 || moved == null || moved.Status != ModMoveStatus.Dead) break;
                Info($"the player was dead at Go({position})");
                yield return Until(() => who.Position.HasValue && who.IsDead == false, 30f);
            }
            var at = who.Position;
            bool there = at.HasValue && Flat(at.Value, position) <= 2f && Mathf.Abs(at.Value.y - position.y) <= 5f;
            bool ok = o.Ok && moved != null && (moved.Status == ModMoveStatus.Done || (moved.Status == ModMoveStatus.NotArrived && there));
            if (ok && moved.Status != ModMoveStatus.Done) Info($"Go({position}): the toolkit said NotArrived with the player {Flat(at.Value, position):F1} m off; counted as arrived");
            if (!ok) Check("the player gets to " + position, false, moved == null ? "no answer in 40 s" : moved.ToString() + (o.Ok ? "" : ", square not loaded in 40 s"));
            if (result != null) result.Ok = ok;
        }

        private IEnumerator Make(string address, Vector3 position, Spawned into, string name)
        {
            var method = ModInterop.Method(typeof(NetworkPrefab), "SpawnNetworkPrefab", typeof(string));
            // The last argument marks it as replaced: a copy, as spawners make them.
            ModInterop.Call(method, null, address, (Action<HawkNetworkBehaviour>)(b =>
                            {
                                if (!b) return;
                                into.Go = b.gameObject;
                                var spawned = b.GetComponent<DynamicObject>();
                                if (spawned && spawned.networkObject != null) into.NetId = spawned.networkObject.GetNetworkID().ToString();
                                into.Called = true;
                                made.Add(b.gameObject);
                                everMade.Add(b.gameObject);
                            }),
                            (Vector3?)position, (Quaternion?)Quaternion.identity, null, true, false, false, true);
            var o = new Outcome();
            yield return Until(() => into.Called, 15f, o);
            if (!o.Ok) Check("spawn " + name, false, address + " gave no object in 15 s");
        }

        /// <summary>A counted item with its record.</summary>
        private IEnumerator MakeItem(string address, Vector3 position, Spawned into, string name, float limit = 10f)
        {
            yield return Make(address, position, into, name);
            if (!into.Called) yield break;
            var o = new Outcome();
            yield return Until(() => into.Record != null, limit, o);
            if (!o.Ok) Check(name + " has a record", false, "none in " + limit + " s");
        }

        // What the last sections made is taken away, so that one section's items don't push another's about. The
        // respawn mark goes a frame before the object, or the game would make another.
        private IEnumerator Clean()
        {
            foreach (var go in made)
                if (go && go.GetComponent<RespawnPropWhenDestroyed>()) Object.Destroy(go.GetComponent<RespawnPropWhenDestroyed>());
            yield return Frames(2);
            foreach (var go in made)
            {
                var item = go ? go.GetComponent<DynamicObject>() : null;
                if (item && item.networkObject != null) item.networkObject.Destroy();
            }
            var o = new Outcome();
            yield return Until(() => made.All(go => !go), 10f, o);
            if (!o.Ok) Info("items left after cleaning: " + made.Count(go => go));
            made.Clear();
        }

        /// <summary>Waits the whole time; false as soon as the condition stops holding.</summary>
        private static IEnumerator Stays(Func<bool> condition, float seconds, Outcome result)
        {
            var broke = new Outcome();
            yield return Until(() =>
            {
                try { return !condition(); }
                catch (Exception) { return true; }
            }, seconds, broke);
            result.Ok = !broke.Ok;
            result.Seconds = broke.Seconds;
        }

        /// <summary>Slower than 0.1 m/s for half a second on end.</summary>
        private static IEnumerator AtRest(Spawned spawned, float limit, Outcome result)
        {
            float since = -1;
            yield return Until(() =>
            {
                if (spawned.Record.Body.velocity.magnitude >= 0.1f) since = -1;
                else if (since < 0) since = Time.time;
                return since >= 0 && Time.time - since >= 0.5f;
            }, limit, result);
        }

        private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        // Fails the section rather than skipping it.
        private static bool Need(string section, params (bool found, string what)[] needs)
        {
            var missing = needs.Where(n => !n.found).Select(n => n.what).ToArray();
            if (missing.Length > 0) Check(section + " has what it needs", false, "not found: " + string.Join(", ", missing));
            return missing.Length == 0;
        }
    }
}
