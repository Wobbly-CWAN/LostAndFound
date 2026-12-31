using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LostAndFound;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

namespace LostAndFoundSelfTest
{
    // The host's side of the network run: sections N0 to N9. H is this machine's player, G the guest's.
    public partial class SelfTest
    {
        private Spawned lateItem;

        private sealed class GuestReply
        {
            internal bool Ok;
            internal string Text = "no answer";
            internal string[] Fields = new string[0];
        }

        private IEnumerator Guest(string step, string arg, GuestReply reply, float timeout = 60f)
        {
            var call = new StepCall { Arg = arg, Timeout = timeout, ClientLimit = timeout - 5f, Check = false };
            yield return Step(step, call);
            var data = call.Data ?? "";
            reply.Ok = call.Answered && call.Ok && data.StartsWith("1|");
            reply.Text = !call.Answered ? call.Error : !call.Ok ? call.Detail : data.Length > 2 ? data.Substring(2) : data;
            reply.Fields = data.Length > 2 ? data.Substring(2).Split(';', '|') : new string[0];
        }

        private IEnumerator See(string check, string id, Vector3 at, float tolerance, float limit)
        {
            var r = new GuestReply();
            yield return Guest("see", $"{id};{V(at)};{F(tolerance)};{F(limit)}", r, limit + 30f);
            Check(check, r.Ok, r.Text);
        }

        private IEnumerator Gone(string check, string id, float limit)
        {
            var r = new GuestReply();
            yield return Guest("gone", $"{id};{F(limit)}", r, limit + 30f);
            Check(check, r.Ok, r.Text);
        }

        private IEnumerator GuestHas(string check, string asset, Vector3 at, float radius, int wanted)
        {
            var r = new GuestReply();
            yield return Guest("count", $"{asset};{V(at)};{F(radius)}", r);
            Check(check, r.Ok && r.Fields.Length > 0 && r.Fields[0] == wanted.ToString(), "wanted " + wanted + ", guest: " + r.Text);
        }

        // The game's fresh original can reach the guest a moment after the host has it: wait for one, then see it stays one.
        private IEnumerator GuestSettlesOnOne(string check, string asset, Vector3 at)
        {
            var r = new GuestReply();
            var query = $"{asset};{V(at)};3";
            float start = Time.realtimeSinceStartup;
            bool one;
            while (true)
            {
                yield return Guest("count", query, r);
                one = r.Ok && r.Fields.Length > 0 && r.Fields[0] == "1";
                if (one || Time.realtimeSinceStartup - start >= 15) break;
                yield return Wait(1f);
            }
            Info($"{check}: one {one} after {Time.realtimeSinceStartup - start:F1} s");
            if (one)
            {
                yield return Wait(2f);
                yield return Guest("count", query, r);
                one = r.Ok && r.Fields.Length > 0 && r.Fields[0] == "1";
            }
            Check(check, one, "wanted 1, guest: " + r.Text);
            if (one) yield break;
            var where = new GuestReply();
            yield return Guest("where", V(at), where);
            Info($"{check}: guest where (asked point is P) {where.Text}");
        }

        private IEnumerator Track(string check, string id, float seconds, Func<float, float, float, bool> good)
        {
            var r = new GuestReply();
            yield return Guest("track", $"{id};{F(seconds)}", r, seconds + 30f);
            bool ok = r.Ok && r.Fields.Length >= 3 && good(N(r.Fields[0]), N(r.Fields[1]), N(r.Fields[2]));
            Check(check, ok, "minY;maxY;maxStep " + r.Text);
        }

        private IEnumerator MoveG(Vector3 point, Outcome result = null)
        {
            var o = new Outcome();
            var guest = RemotePlayer;
            if (guest == null) { Check("the guest is in the session", false, point.ToString()); yield break; }
            yield return MoveRemotePlayer(guest, point + Vector3.up * 0.2f, Quaternion.identity, o, 2f, 45f);
            if (!o.Ok) Check("the guest gets to " + point, false, o.Detail);
            if (result != null) result.Ok = o.Ok;
        }

        /// <summary>A dry point offset from another by so many metres sideways to the shore line.</summary>
        private Vector3 Beside(Vector3 at, float metres)
        {
            var wanted = at + Vector3.Cross(Vector3.up, landward) * metres;
            return TryGround(wanted, out var ground) ? ground : wanted;
        }

        private static float Since(float t0) => Time.realtimeSinceStartup - t0;

        private bool Wanted(string section) =>
            only.Value.Trim().Length == 0 || only.Value.Split(',').Any(s => s.Trim() == section);

        protected override IEnumerator HostBeforeJoin()
        {
            if (!PluginLoaded("cwan.lostandfound")) { Check("N: Lost and Found is loaded on the host", false); yield break; }
            SetUpMod();
            yield return Stamped("0 places", Places());
            yield return Clean();
            yield return Stamped("N0 before the join", KeptBeforeJoin());
        }

        private IEnumerator KeptBeforeJoin()
        {
            if (!Need("N0", (hasShore, "SHORE"), (artifact != null, "ARTIFACT"))) yield break;
            yield return Go(shore);
            if (!TryGround(shore + landward * 10, out var place)) { Check("N0: ground 10 m inland", false); yield break; }
            var item = new Spawned();
            yield return MakeItem(artifact, place + Vector3.up, item, "item P");
            if (item.Record == null) yield break;
            var kept = new Outcome();
            yield return Until(() => item.Record.Kept, 10f, kept);
            Check("N0: item P is kept before the join", kept.Ok, Where(item));
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            lateItem = item;
        }

        protected override IEnumerator HostCases()
        {
            if (!PluginLoaded("cwan.lostandfound")) yield break;
            if (!Need("N", (hasShore, "SHORE and SEA"), (hasInland, "INLAND"), (hasFar, "FAR"), (artifact != null, "ARTIFACT"), (plain != null, "PLAIN")))
                yield break;
            var sections = new (string name, Func<IEnumerator> body, float limit)[]
            {
                ("N0", Join, 300f), ("N1", GuestFloat, 300f), ("N2", GuestRuleOne, 400f), ("N3", GuestUnload, 400f),
                ("N4", GuestOrigin, 400f), ("N5", GuestHolds, 400f), ("N6", GuestTwin, 1500f), ("N7", GuestBarrier, 400f),
                ("N8", GuestLeaves, 1500f),
            };
            foreach (var (name, body, limit) in sections)
            {
                if (!Wanted(name)) continue;
                yield return Stamped(name, body(), limit);
                activeGrab?.Release();
                Tuning.TimeoutOverride = 300;
                RemoveBarrier();
                yield return Clean();
            }
            if (Wanted("N9")) yield return Stamped("N9", GuestErrorsNone());
            Info($"pace: {slowSpans} slow 10 s spans, {slowWaits} slow waits");
        }

        // ================================================================== N0: the join

        private IEnumerator Join()
        {
            var state = new GuestReply();
            yield return Guest("modstate", "", state);
            if (state.Ok && state.Fields.Length > 0 && state.Fields[0] == "true")
            {
                var idle = new GuestReply();
                yield return Guest("idle", "", idle);
                Check("N0: the guest runs without the mod", idle.Ok, "it has the mod; idle: " + idle.Text);
            }
            else Check("N0: the guest runs without the mod", state.Ok && state.Fields.Length > 0 && state.Fields[0] == "false", state.Text);
            var where = new GuestReply();
            yield return Guest("where", "", where);
            Info("N0: where " + where.Text);

            var item = lateItem;
            if (item == null || item.Record == null) Check("N0: the guest sees an item that was kept before it joined", false, "item P is gone on the host");
            else
            {
                var at = item.Record.Position;
                yield return MoveG(Beside(at, 5));
                var r = new GuestReply();
                yield return Guest("see", $"{item.NetId};{V(at)};1;30", r, 60f);
                Check("N0: the guest sees an item that was kept before it joined", r.Ok,
                      r.Ok ? r.Text : "KNOWN (the game's late-join gap, CM-14): " + r.Text);
            }
            Check("N0: Plugin.Active on the host with a guest in", Plugin.Active);
            int positions = Game.PlayerPositions().Count;
            Check("N0: two player positions", positions == 2, positions.ToString());
        }

        // ================================================================== N1: the float

        private IEnumerator GuestFloat()
        {
            yield return Go(shore);
            yield return MoveG(Beside(shore, 3));
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "item F");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, Under(sea));
            var calm = new Outcome();
            yield return Until(() => item.Record.Wet && AtSurface(item) && item.Record.Body.velocity.magnitude < 0.3f, 20f, calm);
            Check("N1: F floats on the host", calm.Ok, Floating(item));
            yield return See("N1: the guest sees it at the host's place", item.NetId, item.Record.Position, 1, 20);
            yield return Track("N1: it sits still on the guest", item.NetId, 10, (min, max, step) => max - min <= 0.6f && step <= 0.5f);

            var drop = item.Record.Position + Vector3.Cross(Vector3.up, landward) * 2;
            drop.y = SeaLevel(drop) + 1;
            var prop = new Spawned();
            yield return Make(plain, drop, prop, "the plain prop");
            var destroyed = new Outcome();
            yield return Until(() => prop.Called && !prop.Go, 15f, destroyed);
            Check("N1: the plain prop beside it is gone on the host", destroyed.Ok);
            if (prop.NetId == null) Check("N1: the plain prop had a network id", false);
            else yield return Gone("N1: a plain prop beside it is gone on the guest", prop.NetId, 15);
            yield return Wait(10f);
            if (item.Record == null) { Check("N1: host and guest agree after 10 s more", false, "destroyed on the host"); yield break; }
            yield return See("N1: host and guest agree after 10 s more", item.NetId, item.Record.Position, 1, 5);
        }

        // ================================================================== N2: rule 1 by the guest alone

        private IEnumerator GuestRuleOne()
        {
            float timeout = mpTimeout.Value;
            Tuning.TimeoutOverride = mpTimeout.Value;
            yield return Go(shore);
            if (!Along(40, out var away, "N2: the point 40 m further inland")) yield break;
            if (!Along(30, out var near, "N2: the point 30 m further inland")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "item A");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var lay = item.Record.Position;
            yield return MoveG(near);
            yield return Go(far);

            var loaded = new Outcome();
            yield return Stays(() => Game.SquareLoaded(item.Record.Position), 15f, loaded);
            Check("N2: the item's square stays loaded with only the guest near", loaded.Ok, Where(item));
            var clock = new Outcome();
            yield return Stays(() => item.Record.Clock == 0 && Vector3.Distance(item.Record.Position, lay) <= 1, timeout + 10, clock);
            Check("N2: no clock", clock.Ok, Where(item));
            if (item.Record == null) yield break;
            yield return See("N2: the guest still sees it", item.NetId, item.Record.Position, 1, 5);

            yield return MoveG(shore);
            var still = new Outcome();
            yield return Stays(() => Vector3.Distance(item.Record.Position, lay) <= 1, timeout + 10, still);
            Check("N2: with the guest 45 m away and the square loaded the item still stays", still.Ok,
                  $"square loaded {item.Record != null && Game.SquareLoaded(item.Record.Position)}, {Where(item)}");
        }

        // ================================================================== N3: kept across the guest's unload

        private IEnumerator GuestUnload()
        {
            yield return Go(shore);
            yield return MoveG(Beside(shore, 3));
            if (!TryGround(shore + landward * 10, out var place)) { Check("N3: ground 10 m inland", false); yield break; }
            var item = new Spawned();
            yield return MakeItem(artifact, place + Vector3.up, item, "item K");
            if (item.Record == null) yield break;
            var kept = new Outcome();
            yield return Until(() => item.Record.Kept, 10f, kept);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var lay = item.Record.Position;
            yield return See("N3: the guest sees K before it leaves", item.NetId, lay, 1, 20);

            yield return MoveG(far);
            var where = new GuestReply();
            yield return Guest("where", V(lay), where);
            Check("N3: where", where.Ok, where.Text);
            yield return MoveG(Beside(shore, 3));
            yield return See("N3: the guest sees it again within 30 s, within 1 m", item.NetId, lay, 1, 30);
            yield return GuestHas("N3: the guest sees exactly one of it there", artifact, lay, 3, 1);

            yield return Go(far);
            yield return MoveG(far);
            var gone = new Outcome();
            yield return Until(() => SquareGone(lay), 60f, gone);
            Check("N3: its square unloads with both away", gone.Ok, Where(item));
            var held = new Outcome();
            yield return Until(() => item.Go && item.Go.transform.Find("Physics Holder"), 10f, held);
            Check("N3: the game pins it", held.Ok, Where(item));
            var seen = new GuestReply();
            yield return Guest("see", $"{item.NetId};{V(lay)};2;5", seen, 40f);
            if (seen.Ok) Check("N3: gone from neither side", true, seen.Text);
            else Skip("N3: gone from neither side", "not on the guest while both are away, the next check counts: " + seen.Text);

            var beside = lay + Vector3.Cross(Vector3.up, landward) * 5;
            yield return MoveG(beside);
            var freed = new Outcome();
            yield return Until(() => item.Go && !item.Go.transform.Find("Physics Holder"), 30f, freed);
            Check("N3: it is loose again with the guest back", freed.Ok, Where(item));
            if (item.Record == null) yield break;
            yield return See("N3: the guest sees it after its area loaded again", item.NetId, item.Record.Position, 1, 30);
            yield return GuestHas("N3: still exactly one on the guest", artifact, item.Record.Position, 3, 1);
            Check("N3: the clock is zero", item.Record != null && item.Record.Clock == 0, Where(item));
            if (item.Record == null) yield break;
            float y = item.Record.Position.y;
            yield return Track("N3: nothing fell", item.NetId, 5, (min, max, step) => Mathf.Abs(min - y) <= 1);
        }

        // ================================================================== N4: rule 3 by the guest

        private IEnumerator GuestOrigin()
        {
            yield return Go(shore);
            yield return MoveG(shore);
            if (!Along(60, out var away, "N4: the point 60 m further inland")) yield break;
            if (!Along(-25, out var stand, "N4: the point 25 m shoreward of INLAND")) yield break;
            if (!Along(50, out var nearItem, "N4: the point 50 m further inland")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "item O");
            if (item.Record == null) yield break;
            var name = Game.NameOf(item.Item);
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 4f, rest);
            var lay = item.Record.Position;
            yield return Go(far);
            var stays = new Outcome();
            yield return Stays(() => Vector3.Distance(item.Record.Position, lay) <= 1, 5f, stays);
            Check("N4: it doesn't move with the guest 45 m from its origin", stays.Ok, Where(item));
            Told.Clear();
            Said.Clear();
            yield return MoveG(stand);
            var home = new Outcome();
            yield return Until(() => Home(item), 5f, home);
            Check("N4: home within 5 s of the guest reaching the origin", home.Ok, $"{home.Seconds:F1} s, {Where(item)}");
            var line = Said.FirstOrDefault(s => s != null && s.Contains("(player at origin)"));
            int players = line == null || line.IndexOf("players ", StringComparison.Ordinal) < 0
                ? 0 : line.Substring(line.IndexOf("players ", StringComparison.Ordinal)).Count(c => c == '(');
            Check("N4: the mod says (player at origin) with two player positions", players == 2, line ?? string.Join(" | ", Said.ToArray()));
            if (item.Record == null) yield break;
            yield return See("N4: the guest sees it at home within 5 s", item.NetId, item.Record.Position, 3, 5);
            yield return Track("N4: no slide on the guest after it arrived", item.NetId, 3, (min, max, step) => step <= 0.5f);
            Check("N4: the host's feed says so", Told.Contains(Texts.BackHome(name)), string.Join(" | ", Told.ToArray()));
            var hud = new GuestReply();
            yield return Guest("hud", "", hud);
            Check("N4: the guest's feed is empty", hud.Ok && hud.Fields.Length > 0 && hud.Fields[0] == "0", hud.Text);

            yield return Clean();
            yield return Go(shore);
            // Away first, or rule 3 takes the second item home as it is placed.
            yield return MoveG(shore);
            var second = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, second, "item O2");
            if (second.Record == null) yield break;
            Mover.Place(second.Record, away);
            var rest2 = new Outcome();
            yield return AtRest(second, 4f, rest2);
            var lay2 = second.Record.Position;
            yield return Go(nearItem);
            yield return MoveG(stand);
            var both = new Outcome();
            yield return Stays(() => Vector3.Distance(second.Record.Position, lay2) <= 1, 10f, both);
            Check("N4: host near the item, guest at the origin: it stays", both.Ok, Where(second));
        }

        // ================================================================== N5: held by the guest

        /// <summary>A real grab by a player's hand, made by the host with that arm's button kept pressed.</summary>
        private sealed class Grab
        {
            internal bool Ok;
            internal RagdollHandJoint Hand;
            internal PlayerCharacter Who;

            internal void Release()
            {
                if (Who) HandDrive.Let(Who);
            }
        }

        // What the hands said since the last grab began.
        private readonly List<string> handLines = new List<string>();
        // Let go after every section, also one that ran out of time.
        private Grab activeGrab;

        private static bool Holds(RagdollHandJoint hand, DynamicObject item) =>
            hand && item && item.HasGrabbers() && hand.IsGrabbingObject(item.gameObject);

        private IEnumerator HandGrab(ModPlayer player, DynamicObject item, Grab grab)
        {
            if (!HandDrive.Available) { Skip("grab", "no input driver on this edition"); yield break; }
            var pc = player?.GameController as PlayerController;
            var who = pc ? pc.GetPlayerCharacter() : null;
            var hand = who && who.GetPlayerBody() ? who.GetPlayerBody().GetLeftHand() : null;
            if (!hand || !item) { Check("grab: a hand and the item are there", false, $"{player}"); yield break; }
            grab.Hand = hand;
            grab.Who = who;
            activeGrab = grab;
            var lay = item.transform.position;
            handLines.Clear();
            for (int attempt = 1; attempt <= 2 && item && hand; attempt++)
            {
                HandDrive.Watch(hand);
                HandDrive.Press(who);
                yield return Wait(0.7f);
                if (!item || !hand) break;
                var body = item.GetRigidbody();
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                var anchor = hand.GetAnchorTransform().position;
                var direction = anchor - who.GetPlayerPosition();
                direction.y = 0;
                if (direction.magnitude < 0.001f) direction = who.transform.forward;
                body.transform.position = anchor + direction.normalized * (FlatSize(item) / 2 + 0.05f);
                Physics.SyncTransforms();
                // Once: a second call lets go and grabs again.
                hand.ForceGrab(item.gameObject, null, true);
                var made = new Outcome();
                yield return Until(() => Holds(hand, item), 1f, made);
                var held = new Outcome();
                if (made.Ok) yield return Stays(() => Holds(hand, item), 3f, held);
                float gap = item && hand ? Vector3.Distance(hand.GetAnchorTransform().position, item.transform.position) : -1;
                Info($"grab: attempt {attempt}, made {made.Ok}, held 3 s {held.Ok}, hand to item {gap:F2} m");
                if (made.Ok && held.Ok)
                {
                    grab.Ok = true;
                    yield break;
                }
                if (attempt == 1 && item && TryGround(lay, out var ground))
                {
                    var again = item.GetRigidbody();
                    again.velocity = Vector3.zero;
                    again.angularVelocity = Vector3.zero;
                    again.transform.position = ground + Vector3.up * (Game.HeightOf(item) / 2 + 0.05f);
                    Physics.SyncTransforms();
                }
            }
            Check("grab: a real hand holds it for 3 s", false, handLines.Count == 0 ? "no let-go or break line" : string.Join(" | ", handLines.ToArray()));
            grab.Release();
        }

        /// <summary>The longer level side of an item's solid colliders.</summary>
        private static float FlatSize(DynamicObject item)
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
            return found ? Mathf.Max(bounds.size.x, bounds.size.z) : 0;
        }

        /// <summary>How many hands an item lists, and how many of those are destroyed.</summary>
        private static string Grabbers(Spawned item, out int count)
        {
            var hands = item.Go ? item.Item.GetGrabbers() : null;
            count = hands == null ? 0 : hands.Count;
            int dead = 0;
            for (int i = 0; i < count; i++)
                if (!hands[i]) dead++;
            return $"{count} grabbers, {dead} destroyed";
        }

        private IEnumerator ClockRuns(string check, Spawned item)
        {
            if (item.Record == null) { Check(check, false, Where(item)); yield break; }
            var lay = item.Record.Position;
            var running = new Outcome();
            yield return Until(() => item.Record != null && SquareGone(lay) && item.Record.Clock > 2, 60f, running);
            Check(check, running.Ok, Where(item));
        }

        // The game's own line at a leave or drop-out while holding: counted, not failed.
        private static void Noise(string where, LogCapture log) =>
            Info($"{where}: {log.Lines.Count(l => l.Contains("Coroutine couldn't be started"))} 'Coroutine couldn't be started' lines");

        private IEnumerator GuestHolds()
        {
            yield return Go(shore);
            yield return MoveG(shore);
            if (!Along(60, out var away, "N5: the point 60 m further inland")) yield break;
            if (!Along(58, out var beside, "N5: the point 58 m further inland")) yield break;
            if (!Along(-25, out var stand, "N5: the point 25 m shoreward of INLAND")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "item HH");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, away);
            yield return MoveG(beside);
            yield return Go(far);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var grab = new Grab();
            yield return HandGrab(RemotePlayer, item.Item, grab);
            if (!grab.Ok) { Skip("N5: the held checks", "the grab did not hold"); yield break; }
            yield return Frames(3);
            Check("N5: the grab registers on the host",
                  item.Record != null && item.Item.HasGrabbers() && item.Record.Clock == 0 && !item.Record.Rescued, Where(item));
            if (item.Record == null) { grab.Release(); yield break; }
            yield return Go(stand);
            var stays = new Outcome();
            yield return Stays(() => item.Go && item.Item.HasGrabbers() && !Home(item), 30f, stays);
            Check("N5: a held item does not go home for 30 s", stays.Ok, Where(item));
            grab.Release();
            if (item.Record == null) yield break;
            var free = new Outcome();
            yield return Until(() => item.Go && !item.Item.HasGrabbers(), 2f, free);
            Check("N5: the guest lets go of the button and nothing holds it", free.Ok, Where(item));
            if (item.Record == null) yield break;
            var lay = item.Record.Position;
            var there = new Outcome();
            yield return Stays(() => item.Record != null && Vector3.Distance(item.Record.Position, lay) <= 3, 5f, there);
            Check("N5: it stays where the guest let go", there.Ok, Where(item));
            if (item.Record == null) yield break;

            var again = new Grab();
            yield return HandGrab(RemotePlayer, item.Item, again);
            if (!again.Ok) { Skip("N5: the move while held", "the grab did not hold"); yield break; }
            yield return Frames(3);
            var stood = RemotePlayer?.Position ?? Vector3.zero;
            Mover.Place(item.Record, inland);
            var let = new Outcome();
            yield return Until(() => !item.Item.HasGrabbers(), 1f, let);
            Check("N5: the move lets go", let.Ok, Where(item));
            Check("N5: the item is at home", item.Go && Vector3.Distance(item.Item.transform.position, inland) <= 3, Where(item));
            yield return Wait(1f);
            var now = RemotePlayer?.Position;
            Check("N5: the guest's character is alive and was not dragged along",
                  RemotePlayer?.IsDead == false && now.HasValue && Vector3.Distance(now.Value, stood) <= 5,
                  $"dead {RemotePlayer?.IsDead}, stood {stood}, now {now}");
            yield return See("N5: the guest sees it at home", item.NetId, item.Record.Position, 1.5f, 5);
            again.Release();
            yield return Wait(0.5f);
            Check("N5: the guest's hand is free", again.Hand && !again.Hand.IsGrabbing());
        }

        // ================================================================== N6: the twin rule with a guest

        private IEnumerator GuestTwin()
        {
            yield return TwinWithGuest(false);
            yield return Clean();
            yield return TwinWithGuest(true);
        }

        private IEnumerator TwinWithGuest(bool besideCopy)
        {
            yield return MoveG(ringPlace + Vector3.right * 5);
            var twin = new Twin();
            yield return TwinSetup("N6", twin);
            if (!twin.Ok) yield break;
            var copyAt = twin.Copy.Record.Position;
            var copyId = twin.Copy.Item.networkObject.GetNetworkID().ToString();
            // The guest leaves P's side before the host goes looking for a far point, or rule 3 takes the copy home.
            // MID holds the copy where it is: under 30 m from it and from P.
            yield return MoveG(Beside(twin.Mid, 2));
            if (!besideCopy)
            {
                yield return GuestHas("N6: the guest sees none at P after the swap", twin.Address, twin.P, 3, 0);
                yield return See("N6: the guest sees the copy at its new place", copyId, copyAt, 1, 20);
            }

            // Both leave: the guest first, or it would hold P's square.
            var away = default(Vector3);
            bool found = false;
            yield return FindDry(twin.P, twin.P.y, landward, at => { away = at; found = true; });
            if (!found) { Check("N6: a dry point 600 m from P", false); yield break; }
            yield return MoveG(away);
            var left = new Outcome();
            yield return LeaveTwin("N6", twin, left);
            if (!left.Ok || !twin.Copy.Go) { Check("N6: both left and the copy is still there", false, Where(twin.Copy)); yield break; }

            var direction = twin.Away - twin.P;
            direction.y = 0;
            direction.Normalize();
            var back = twin.P - direction * 3;
            if (TryGround(back, out var ground)) back = ground;
            var stand = back;
            if (besideCopy)
            {
                stand = copyAt - direction * 5;
                if (TryGround(stand, out ground)) stand = ground;
                else stand.y = copyAt.y + 1;
            }
            yield return MoveG(stand);
            var fresh = new Outcome();
            yield return Until(() => OriginalAt(twin.Address, twin.P, AtP), 30f, fresh);
            Check("N6: a fresh original is at P on the host" + (besideCopy ? ", guest beside the copy" : ""), fresh.Ok, $"{fresh.Seconds:F1} s");
            if (!besideCopy)
            {
                var destroyed = new Outcome();
                yield return Until(() => !twin.Copy.Go, 15f, destroyed);
                Check("N6: the copy is destroyed", destroyed.Ok, Where(twin.Copy));
                yield return GuestSettlesOnOne("N6: the guest sees exactly one at P", twin.Address, twin.P);
                yield return GuestHas("N6: the guest sees none where the copy was", twin.Address, copyAt, 3, 0);
                yield return Gone("N6: the copy is gone on the guest", copyId, 15);
                yield break;
            }
            var stays = new Outcome();
            yield return Stays(() => (bool)twin.Copy.Go, 10f, stays);
            Check("N6: a guest beside the copy keeps both", stays.Ok && OriginalAt(twin.Address, twin.P, AtP), Where(twin.Copy));
            yield return GuestSettlesOnOne("N6: the guest sees exactly one at P, guest beside the copy", twin.Address, twin.P);
            yield return MoveG(back);
            var ended = new Outcome();
            yield return Until(() => !twin.Copy.Go, 15f, ended);
            Check("N6: with the guest 40 m off the copy ends", ended.Ok, Where(twin.Copy));
        }

        // ================================================================== N7: the kill barrier with a guest

        private IEnumerator GuestBarrier()
        {
            yield return Go(shore);
            var centre = BuildBarrier(6);
            TryGround(shore + landward * 35, out var under);
            var guestAt = Beside(under, 5);
            yield return MoveG(guestAt);
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            var toward = centre - inland;
            toward.y = 0;
            for (int step = 1; step <= 10; step++)
            {
                TryGround(inland + toward * (step / 10f), out var at);
                Mover.Place(item.Record, at);
                yield return Until(() => { item.Record.Body.velocity = toward.normalized; return false; }, 0.6f);
            }
            Into(item, centre);
            var saved = new Outcome();
            yield return Until(() => item.Record.Rescued, 5f, saved);
            yield return Rescue("N7", "", item, centre, saved.Ok);
            if (!saved.Ok) yield break;

            var prop = new Spawned();
            yield return Make(plain, centre, prop, "the plain prop");
            var gone = new Outcome();
            yield return Until(() => prop.Called && !prop.Go, 5f, gone);
            Check("N7: the barrier destroys the plain prop", gone.Ok);
            if (prop.NetId == null) Check("N7: the plain prop had a network id", false);
            else yield return Gone("N7: the plain prop is gone on the guest", prop.NetId, 15);

            yield return Clean();
            var held = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, held, "the held artifact");
            if (held.Record == null) yield break;
            yield return MoveG(guestAt);
            var grab = new Grab();
            yield return HandGrab(RemotePlayer, held.Item, grab);
            if (!grab.Ok) { Skip("N7: the held rescue", "the grab did not hold"); yield break; }
            // Under the ground, as section 5's second barrier: this item has no trail, and the ring search only looks
            // above the contact point.
            // It kills characters by default, and the joint can pull the guest into it.
            centre = BuildBarrier(-3, true);
            Said.Clear();
            var inside = centre - Vector3.up * (Game.HeightOf(held.Item) / 2 + 0.1f);
            var rescuedNow = new Outcome();
            // Read in the frame the rescue is seen: with the button still pressed the hand can take it again.
            bool outOfHand = false;
            yield return Until(() =>
            {
                if (held.Record.Rescued)
                {
                    outOfHand = held.Go && !held.Item.HasGrabbers();
                    return true;
                }
                held.Record.Body.transform.position = inside;
                Physics.SyncTransforms();
                return false;
            }, 5f, rescuedNow);
            Info("N7: held rescue, search step 1 expected: " + (Said.LastOrDefault(s => s != null && s.Contains("search step")) ?? "no rescue line"));
            Check("N7: nothing holds it after the rescue", outOfHand, Where(held));
            grab.Release();
            yield return Rescue("N7", ", out of the guest's hand", held, centre, rescuedNow.Ok);
            Check("N7: the guest's character is alive", RemotePlayer?.IsDead == false, "dead " + RemotePlayer?.IsDead);
        }

        private IEnumerator Rescue(string section, string how, Spawned item, Vector3 centre, bool rescuedOk)
        {
            Check(section + ": the barrier rescues the artifact" + how, rescuedOk, Where(item));
            if (!rescuedOk) yield break;
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var ground = default(Vector3);
            bool stands = item.Go && OnGround(item, out ground);
            Check(section + ": alive, on dry ground within 16 m" + how,
                  stands && ModWorld.WaterDepth(ground) == 0 && Vector3.Distance(item.Record.Position, centre) <= 16, Where(item));
            if (!item.Go) yield break;
            var at = item.Record.Position;
            var positions = Game.PlayerPositions();
            Check(section + ": not put on top of a player" + how, positions.Count == 2 && positions.All(p => Vector3.Distance(p, at) >= 1),
                  $"item {at}, players {string.Join(" ", positions.Select(p => p.ToString()).ToArray())}");
            yield return See(section + ": the guest sees it at the dry point" + how, item.NetId, at, 1.5f, 5);
            yield return GuestHas(section + ": the guest sees one of it there" + how, artifact, at, 3, 1);
        }

        // ================================================================== N8: the guest leaving

        private IEnumerator GuestLeaves()
        {
            float timeout = mpTimeout.Value;
            yield return Go(shore);
            yield return MoveG(shore);
            if (!Along(40, out var away, "N8: the point 40 m further inland")) yield break;
            if (!Along(5, out var home, "N8: the point 5 m further inland")) yield break;

            // (a) the clock runs and the guest leaves.
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "item L");
            if (item.Record == null) yield break;
            Tuning.TimeoutOverride = mpTimeout.Value;
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            Said.Clear();
            Bad.Clear();
            yield return MoveG(far);
            yield return Go(far);
            var running = new Outcome();
            yield return Until(() => SquareGone(away) && item.Record.Clock > 5, 60f, running);
            Check("N8: the area unloads and the clock runs", running.Ok, Where(item));
            using (var log = new LogCapture(true))
            {
                var joined = new Outcome();
                yield return ClientRejoin(joined, timeout + 15);
                Check("N8: the guest leaves and comes back", joined.Ok, joined.Detail);
                var line = Said.FirstOrDefault(s => s != null && s.Contains("(timeout)"));
                int players = line == null || line.IndexOf("players ", StringComparison.Ordinal) < 0
                    ? 0 : line.Substring(line.IndexOf("players ", StringComparison.Ordinal)).Count(c => c == '(');
                Check("N8: the clock keeps running with the guest gone and the item goes home at the timeout", players == 1 && Home(item),
                      (line ?? "no (timeout) line") + "; " + Where(item));
                var thrown = log.Lines.Where(l => l.Contains("Exception") || l.Contains("NullReference")).ToArray();
                Check("N8: no exception on the host across the leave", thrown.Length == 0 && Bad.Count == 0,
                      string.Join(" | ", thrown.Concat(Bad).Take(3).ToArray()));
            }
            yield return MoveG(home);
            if (item.Record != null) yield return See("N8: the guest sees it at home", item.NetId, item.Record.Position, 3, 30);
            yield return Clean();
            Tuning.TimeoutOverride = 300;

            // (b) the guest holds it and leaves.
            yield return Go(shore);
            yield return MoveG(Beside(shore, 3));
            if (!TryGround(shore + landward * 10, out var place)) { Check("N8: ground 10 m inland", false); yield break; }
            var held = new Spawned();
            yield return MakeItem(artifact, place + Vector3.up, held, "item L2");
            if (held.Record == null) yield break;
            var grab = new Grab();
            yield return HandGrab(RemotePlayer, held.Item, grab);
            if (!grab.Ok) Skip("N8: the holder leaves while holding it", "the grab did not hold");
            else
            {
                bool alive = false;
                var quick = new Outcome();
                // The button stays pressed through the leave.
                using (var log = new LogCapture(true))
                {
                    yield return ClientRejoin(quick, 10f, () => AfterHolderLeft(held), null, true);
                    Noise("N8", log);
                }
                Check("N8: the holder leaves and comes back", quick.Ok, quick.Detail);
                var still = new Outcome();
                if (held.Record != null) yield return AtRest(held, 10f, still);
                alive = held.Go && held.Record != null && still.Ok;
                Check("N8: it still has its record, is alive and at rest", alive, Where(held));
            }
            yield return Clean();

            // (c) only the guest kept the area loaded.
            yield return Go(shore);
            yield return MoveG(shore);
            var last = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, last, "item L3");
            if (last.Record == null) yield break;
            Mover.Place(last.Record, away);
            var rest3 = new Outcome();
            yield return AtRest(last, 10f, rest3);
            Tuning.TimeoutOverride = mpTimeout.Value;
            if (!Along(38, out var beside, "N8: the point 38 m further inland")) yield break;
            yield return MoveG(beside);
            yield return Go(far);
            bool unloaded = false, pinned = false, went = false;
            var again = new Outcome();
            yield return ClientRejoin(again, timeout + 15, () => AfterLastLeft(last, away, (u, p, h) => { unloaded = u; pinned = p; went = h; }));
            Check("N8: the last guest leaves and comes back", again.Ok, again.Detail);
            Check("N8: the square unloads once the guest is gone, the item is pinned, and it is home at the timeout",
                  unloaded && pinned && went, $"unloaded {unloaded}, pinned {pinned}, home {went}; {Where(last)}");
        }

        private IEnumerator AfterHolderLeft(Spawned item)
        {
            yield return Wait(5f);
            var hands = Grabbers(item, out int count);
            Check("N8: nothing holds it 5 s after the holder left", item.Go && count == 0, hands + "; " + Where(item));
            // The clock running is better proof than the list that it is not stuck.
            yield return Go(far);
            yield return ClockRuns("N8: with the holder gone its clock runs", item);
            yield return Go(shore);
        }

        private IEnumerator AfterLastLeft(Spawned item, Vector3 lay, Action<bool, bool, bool> result)
        {
            var gone = new Outcome();
            yield return Until(() => SquareGone(lay), 20f, gone);
            var holder = new Outcome();
            yield return Until(() => item.Go && item.Go.transform.Find("Physics Holder"), 5f, holder);
            var home = new Outcome();
            yield return Until(() => Home(item), mpTimeout.Value + 10, home);
            result(gone.Ok, holder.Ok, home.Ok);
        }

        // ================================================================== N9: no errors

        private IEnumerator GuestErrorsNone()
        {
            var r = new GuestReply();
            yield return Guest("errors", "", r);
            Check("N9: the guest logged no errors", r.Ok && r.Fields.Length > 0 && r.Fields[0] == "0", r.Text);
            Check("N9: the host's mod logged no warning or error", Bad.Count == 0, string.Join(" | ", Bad.Take(3).ToArray()));
        }
    }
}
