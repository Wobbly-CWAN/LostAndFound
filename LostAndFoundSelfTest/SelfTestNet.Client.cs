using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HawkNetworking;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LostAndFoundSelfTest
{
    // The guest's side of the network run. The guest has no LostAndFound.dll: nothing here, and nothing it calls, may name
    // a type of the mod (a method that names a missing type throws when it is first called).
    public partial class SelfTest
    {
        private LogCapture guestLog;
        private readonly List<string> guestFeed = new List<string>();

        private static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
        private static string V(Vector3 v) => F(v.x) + ";" + F(v.y) + ";" + F(v.z);
        private static float N(string text) => float.Parse(text, CultureInfo.InvariantCulture);
        private static Vector3 V(string[] parts, int at) => new Vector3(N(parts[at]), N(parts[at + 1]), N(parts[at + 2]));

        private static string AddressOf(DynamicObject item) =>
            HawkNetworkManager.DefaultInstance.GetNetworkAssetReference(item.GetAssetId()).AssetGUID;

        private static DynamicObject ByNetId(string id) =>
            Object.FindObjectsOfType<DynamicObject>()
                .FirstOrDefault(o => o && o.gameObject.activeInHierarchy && o.networkObject != null && o.networkObject.GetNetworkID().ToString() == id);

        private static DynamicObject[] Around(string asset, Vector3 at, float radius) =>
            Object.FindObjectsOfType<DynamicObject>().Where(o =>
            {
                if (!o || !o.gameObject.activeInHierarchy || Vector3.Distance(o.transform.position, at) > radius) return false;
                try { return AddressOf(o) == asset; }
                catch (Exception) { return false; }
            }).ToArray();

        private void GuestStart()
        {
            if (guestLog != null) return;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
            guestLog = new LogCapture(true);
            StartCoroutine(FeedWatch());
        }

        // Feed lines vanish after a while, so they are collected as they show.
        private IEnumerator FeedWatch()
        {
            while (true)
            {
                try
                {
                    foreach (var line in NotifyFeed(LocalPc(0)))
                        if (!guestFeed.Contains(line)) guestFeed.Add(line);
                }
                catch (Exception) { }
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        private void Reply(string step, Action<string> detail, bool ok, string data)
        {
            if (data.Length > 500) data = data.Substring(0, 500);
            Info($"guest {step}: {(ok ? "ok" : "not ok")}: {data}");
            StepData((ok ? "1|" : "0|") + data);
            detail(data);
        }

        protected override IEnumerator ClientStep(string name, string arg, Action<string> detail)
        {
            if (name == LeaveStep) yield break;
            GuestStart();
            var a = (arg ?? "").Split(';');
            if (name == "see") yield return GuestSee(a, detail);
            else if (name == "gone") yield return GuestGone(a, detail);
            else if (name == "count") GuestCount(a, detail);
            else if (name == "track") yield return GuestTrack(a, detail);
            else if (name == "where") GuestWhere(a, detail);
            else if (name == "errors") GuestErrors(detail);
            else if (name == "modstate") Reply(name, detail, true, PluginLoaded("cwan.lostandfound") ? "true" : "false");
            else if (name == "idle")
            {
                if (PluginLoaded("cwan.lostandfound")) GuestIdle(detail);
                else Reply(name, detail, false, "the mod isn't loaded on the guest");
            }
            else if (name == "hud") Reply(name, detail, true, guestFeed.Count + "|" + string.Join(" / ", guestFeed.ToArray()));
            else Check($"client: knows the case '{name}'", false);
        }

        // netId;x;y;z;tolerance;limit
        private IEnumerator GuestSee(string[] a, Action<string> detail)
        {
            var point = V(a, 1);
            float tolerance = N(a[4]);
            DynamicObject found = null;
            var o = new Outcome();
            yield return Until(() =>
            {
                found = ByNetId(a[0]);
                return found && Vector3.Distance(found.transform.position, point) <= tolerance;
            }, N(a[5]), o);
            found = ByNetId(a[0]);
            if (!found)
            {
                Reply("see", detail, false, $"no object with id {a[0]}; {Object.FindObjectsOfType<DynamicObject>().Length} dynamic objects here");
                yield break;
            }
            var body = found.GetRigidbody();
            var at = found.transform.position;
            Reply("see", detail, o.Ok, $"{V(at)};{found.gameObject.activeInHierarchy};{found.gameObject.scene.name};{F(body ? body.velocity.magnitude : -1)} "
                                       + $"({F(Vector3.Distance(at, point))} m off, after {F(o.Seconds)} s)");
        }

        // netId;limit
        private IEnumerator GuestGone(string[] a, Action<string> detail)
        {
            var o = new Outcome();
            yield return Until(() => !ByNetId(a[0]), N(a[1]), o);
            var left = ByNetId(a[0]);
            Reply("gone", detail, o.Ok, o.Ok ? $"gone after {F(o.Seconds)} s" : "still there at " + (left ? V(left.transform.position) : "?"));
        }

        // assetGuid;x;y;z;radius
        private void GuestCount(string[] a, Action<string> detail)
        {
            var found = Around(a[0], V(a, 1), N(a[4]));
            // No lambdas here or in GuestErrors: a cached one lives in SelfTest's <>c, whose other fields name mod types,
            // and the guest has no mod DLL to load them with.
            var lines = new string[found.Length];
            for (int i = 0; i < found.Length; i++)
                lines[i] = (found[i].networkObject != null ? found[i].networkObject.GetNetworkID().ToString() : "?") + "@" + V(found[i].transform.position);
            Reply("count", detail, true, found.Length + "|" + string.Join(" ", lines));
        }

        // netId;seconds
        private IEnumerator GuestTrack(string[] a, Action<string> detail)
        {
            var item = ByNetId(a[0]);
            if (!item) { Reply("track", detail, false, "no object with id " + a[0]); yield break; }
            float seconds = N(a[1]), end = Time.time + seconds;
            var last = item.transform.position;
            float min = last.y, max = last.y, step = 0;
            while (Time.time < end && item)
            {
                yield return new WaitForSeconds(0.1f);
                if (!item) break;
                var now = item.transform.position;
                min = Mathf.Min(min, now.y);
                max = Mathf.Max(max, now.y);
                // Level distance only: an item set down a little high falls to its spot, and minY/maxY cover height.
                step = Mathf.Max(step, Vector2.Distance(new Vector2(now.x, now.z), new Vector2(last.x, last.z)));
                last = now;
            }
            Reply("track", detail, item, $"{F(min)};{F(max)};{F(step)}");
        }

        // nothing, or x;y;z of a point whose square the host asks about
        private void GuestWhere(string[] a, Action<string> detail)
        {
            var at = Player.Position;
            string text = at.HasValue ? $"{V(at.Value)};own square loaded {!SquareGone(at.Value)}" : "no position";
            text += $";{SceneManager.sceneCount} scenes";
            if (a.Length >= 3) text += $";asked point loaded {!SquareGone(V(a, 0))}";
            Reply("where", detail, at.HasValue, text);
        }

        private void GuestErrors(Action<string> detail)
        {
            int bad = 0;
            var first = new List<string>();
            foreach (var l in guestLog.Lines)
            {
                if (!(l.StartsWith("[Error") || l.StartsWith("[Warning") || l.StartsWith("[Fatal"))
                    || !(l.Contains("Exception") || l.Contains("NullReference") || l.Contains("LostAndFound") || l.Contains("Lost and Found"))) continue;
                bad++;
                if (first.Count < 3) first.Add(l.Length > 150 ? l.Substring(0, 150) : l);
            }
            Reply("errors", detail, true, bad + "|" + string.Join("|", first.ToArray()));
        }
    }
}
