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
    // Section 14: split screen. A second local player with no pad; "far" means 600 m from the shore.
    public partial class SelfTest
    {
        private static ModPlayer Second => Net.LocalPlayers.Count > 1 ? Net.LocalPlayers[1] : null;

        private IEnumerator Go2(Vector3 position)
        {
            var player = Second;
            if (player == null) { Check("14: player 2 is there", false); yield break; }
            // A player that has just joined has no character for a moment.
            yield return Until(() => player.Position.HasValue, 30f);
            yield return GoPlayer(player, position);
        }

        private IEnumerator Split()
        {
            if (!Need("14", (hasShore, "SHORE and SEA"), (hasInland, "INLAND"), (hasFar, "FAR"), (artifact != null, "ARTIFACT"), (plain != null, "PLAIN")))
                yield break;
            yield return Go(shore);
            var joined = new Outcome();
            yield return JoinLocalPlayer(joined);
            if (!joined.Ok || Second == null)
            {
                Check("14: a second local player joins", false, $"{Net.LocalPlayers.Count} local players");
                yield return DropJoinedPlayers();
                yield break;
            }
            Bad.Clear();
            var parts = new (string name, Func<IEnumerator> body, float limit)[]
            {
                ("14.1", SplitPositions, 250f), ("14.2-3", SplitTimer, 250f), ("14.4", SplitCancel, 250f), ("14.5 and 14.11", SplitOrigin, 250f),
                ("14.6", SplitRules, 250f), ("14.7", SplitHeld, 450f), ("14.8", SplitKeep, 250f), ("14.9", SplitFloat, 250f),
                ("14.12", SplitSwitch, 250f), ("14.10", SplitDrop, 250f), ("14.13", SplitDropHeld, 400f),
            };
            foreach (var (name, body, limit) in parts)
            {
                yield return Stamped(name, body(), limit);
                activeGrab?.Release();
                Tuning.TimeoutOverride = 300;
                yield return Clean();
            }
            Check("14: no warning or error from the mod with two local players", Bad.Count == 0, string.Join(" | ", Bad.Take(3).ToArray()));
            if (muteCheck.Value)
            {
                yield return Go(shore);
                Mute.Set(true);
                yield return new WaitForSecondsRealtime(8f);
                Mute.Set(false);
            }
            yield return DropJoinedPlayers();
        }

        private IEnumerator SplitPositions()
        {
            yield return Go2(Beside(shore, 3));
            yield return Wait(1f);
            var positions = Game.PlayerPositions();
            Check("14: two player positions", positions.Count == 2 && Net.Players.Count == 2 && Second != null && Second.Position.HasValue,
                  $"{positions.Count} positions, {Net.Players.Count} players");
        }

        private IEnumerator SplitTimer()
        {
            float timeout = mpTimeout.Value;
            yield return Go(shore);
            yield return Go2(shore);
            if (!Along(40, out var away, "14: the point 40 m further inland")) yield break;
            if (!Along(30, out var near, "14: the point 30 m further inland")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            var name = Game.NameOf(item.Item);
            Tuning.TimeoutOverride = mpTimeout.Value;
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var lay = item.Record.Position;
            yield return Go2(near);
            yield return Go(far);
            var stays = new Outcome();
            yield return Stays(() => item.Record.Clock == 0 && Vector3.Distance(item.Record.Position, lay) <= 1
                                     && Game.SquareLoaded(item.Record.Position), timeout + 10, stays);
            Info($"14: with player 2 alone near it: the item's square loaded {Game.SquareLoaded(lay)}, FAR's loaded {Game.SquareLoaded(far)}");
            Check("14: rule 1 by player 2 alone", stays.Ok, Where(item));
            if (item.Record == null) yield break;

            Told.Clear();
            yield return Go2(far);
            var gone = new Outcome();
            yield return Until(() => SquareGone(lay), 60f, gone);
            var holder = new Outcome();
            yield return Until(() => item.Go && item.Go.transform.Find("Physics Holder"), 10f, holder);
            var running = new Outcome();
            yield return Until(() => item.Record.Clock > 1, 10f, running);
            Check("14: the area unloads only when both are away", gone.Ok && holder.Ok && running.Ok, $"holder {holder.Ok}, {Where(item)}");
            var home = new Outcome();
            yield return Until(() => Home(item), timeout + 20, home);
            Check("14: it goes home at the timeout with both away", home.Ok, Where(item));
            Check("14: the feed says so", Told.Contains(Texts.BackHome(name)), string.Join(" | ", Told.ToArray()));
        }

        private IEnumerator SplitCancel()
        {
            yield return Go(shore);
            yield return Go2(shore);
            if (!Along(40, out var away, "14: the point 40 m further inland")) yield break;
            if (!Along(100, out var stand, "14: the point 100 m further inland")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            Tuning.TimeoutOverride = mpTimeout.Value;
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var lay = item.Record.Position;
            yield return Go(far);
            yield return Go2(far);
            var running = new Outcome();
            yield return Until(() => SquareGone(lay) && item.Record.Clock > 5, 60f, running);
            Check("14: with both away the area unloads and the timer runs", running.Ok, Where(item));
            yield return Go2(stand);
            var reset = new Outcome();
            yield return Until(() => item.Record.Clock == 0 && !item.Go.transform.Find("Physics Holder"), 40f, reset);
            var stays = new Outcome();
            yield return Stays(() => item.Record.Clock == 0 && Vector3.Distance(item.Record.Position, lay) <= 2, 25f, stays);
            Check("14: reload by player 2 alone cancels the clock", reset.Ok && stays.Ok, Where(item));
        }

        private IEnumerator SplitOrigin()
        {
            yield return Go(shore);
            yield return Go2(shore);
            if (!Along(60, out var away, "14: the point 60 m further inland")) yield break;
            if (!Along(-25, out var stand, "14: the point 25 m shoreward of INLAND")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            var name = Game.NameOf(item.Item);
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 4f, rest);
            var lay = item.Record.Position;
            yield return Go(far);
            var stays = new Outcome();
            yield return Stays(() => Vector3.Distance(item.Record.Position, lay) <= 1, 5f, stays);
            Check("14: it doesn't move while player 2 is 45 m from its origin", stays.Ok, Where(item));
            Told.Clear();
            ToldWho.Clear();
            yield return Go2(stand);
            var home = new Outcome();
            yield return Until(() => Home(item), 5f, home);
            Check("14: rule 3 by player 2", home.Ok, $"{home.Seconds:F1} s, {Where(item)}");
            var first = Net.LocalPlayers[0];
            var second = Second;
            var line = Texts.BackHome(name);
            var got = new List<ModPlayer>();
            for (int i = 0; i < Told.Count && i < ToldWho.Count; i++)
                if (Told[i] == line && ToldWho[i] is ModPlayer p) got.Add(p);
            Check("14: the feed reaches both local players", second != null && got.Contains(first) && got.Contains(second),
                  $"{got.Count} lines: {string.Join(" ", got.Select(p => p.ToString()).ToArray())}");
        }

        private IEnumerator SplitRules()
        {
            yield return Go(shore);
            yield return Go2(shore);
            if (!Along(60, out var away, "14: the point 60 m further inland")) yield break;
            if (!Along(50, out var near, "14: the point 50 m further inland")) yield break;
            if (!Along(-25, out var stand, "14: the point 25 m shoreward of INLAND")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 4f, rest);
            var lay = item.Record.Position;
            yield return Go(near);
            yield return Go2(stand);
            var stays = new Outcome();
            yield return Stays(() => Vector3.Distance(item.Record.Position, lay) <= 1, 10f, stays);
            Check("14: rule 1 beats rule 3 across players", stays.Ok, Where(item));
            // Swapped: somebody is at the item all the time.
            yield return Go2(near);
            yield return Go(stand);
            var swapped = new Outcome();
            yield return Stays(() => Vector3.Distance(item.Record.Position, lay) <= 1, 10f, swapped);
            Check("14: rule 1 beats rule 3 across players, swapped", swapped.Ok, Where(item));
        }

        private IEnumerator SplitHeld()
        {
            yield return Go(shore);
            yield return Go2(shore);
            if (!Along(60, out var away, "14: the point 60 m further inland")) yield break;
            if (!Along(58, out var beside, "14: the point 58 m further inland")) yield break;
            if (!Along(-25, out var stand, "14: the point 25 m shoreward of INLAND")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, away);
            yield return Go2(beside);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var grab = new Grab();
            yield return HandGrab(Second, item.Item, grab);
            if (!grab.Ok) { Skip("14: the held checks for player 2", "the grab did not hold"); yield break; }
            yield return Frames(3);
            Check("14: player 2 holds it", item.Record != null && item.Item.HasGrabbers() && item.Record.Clock == 0, Where(item));
            if (item.Record == null) { grab.Release(); yield break; }
            yield return Go(stand);
            var stays = new Outcome();
            yield return Stays(() => item.Go && item.Item.HasGrabbers() && !Home(item), 30f, stays);
            Check("14: held by player 2 for 30 s, player 1 at the origin does not bring it home", stays.Ok, Where(item));
            grab.Release();
            if (item.Record == null) yield break;
            var free = new Outcome();
            yield return Until(() => item.Go && !item.Item.HasGrabbers(), 2f, free);
            Check("14: player 2 lets go of the button and nothing holds it", free.Ok, Where(item));
            if (item.Record == null) yield break;
            var lay = item.Record.Position;
            var there = new Outcome();
            yield return Stays(() => item.Record != null && Vector3.Distance(item.Record.Position, lay) <= 3, 5f, there);
            Check("14: it stays where player 2 let go", there.Ok, Where(item));

            yield return Go(far);
            yield return Go2(far);
            yield return ClockRuns("14: after player 2 let go its clock runs", item);
            // Player 2 first: player 1 at the origin with nobody at the item would send it home.
            yield return Go2(beside);
            yield return Go(stand);
            var loose = new Outcome();
            yield return Until(() => item.Go && !item.Go.transform.Find("Physics Holder"), 40f, loose);
            if (item.Record == null || !loose.Ok) { Check("14: it is loose again with both back", false, Where(item)); yield break; }
            var rest2 = new Outcome();
            yield return AtRest(item, 10f, rest2);

            var again = new Grab();
            yield return HandGrab(Second, item.Item, again);
            if (!again.Ok) { Skip("14: the move while player 2 holds it", "the grab did not hold"); yield break; }
            yield return Frames(3);
            Mover.Place(item.Record, inland);
            var let = new Outcome();
            yield return Until(() => !item.Item.HasGrabbers(), 1f, let);
            Check("14: the move lets go of player 2's hand", let.Ok, Where(item));
            again.Release();
            yield return Wait(1f);
            Check("14: after the release the record is clean",
                  item.Record != null && !item.Record.Rescued && item.Record.Clock == 0 && !item.Item.HasGrabbers() && again.Hand && !again.Hand.IsGrabbing(),
                  Where(item));
        }

        private IEnumerator SplitKeep()
        {
            yield return Go(shore);
            yield return Go2(shore);
            if (!TryGround(shore + landward * 10, out var place)) { Check("14: ground 10 m inland", false); yield break; }
            var item = new Spawned();
            var prop = new Spawned();
            yield return MakeItem(artifact, place + Vector3.up, item, "the artifact");
            yield return Make(plain, place + Vector3.Cross(Vector3.up, landward) * 2 + Vector3.up, prop, "the plain prop");
            if (item.Record == null || !prop.Called) yield break;
            var kept = new Outcome();
            yield return Until(() => item.Record.Kept, 10f, kept);
            Check("14: the artifact is kept", kept.Ok, Where(item));
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var lay = item.Record.Position;
            yield return Go(far);
            yield return Go2(far);
            var unloaded = new Outcome();
            yield return Until(() => SquareGone(lay), 60f, unloaded);
            Check("14: its square unloads with both away", unloaded.Ok);
            var gone = new Outcome();
            yield return Until(() => !prop.Go, 30f, gone);
            Check("14: the game unloads the plain prop", gone.Ok && unloaded.Ok);
            Check("14: the artifact is alive in the active scene and was kept", item.Go && item.Record != null && !item.Record.KeepFailed
                  && item.Go.scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene(), Where(item));
            var held = new Outcome();
            yield return Until(() => item.Go.transform.Find("Physics Holder"), 10f, held);
            Check("14: the game pins it", held.Ok);
            yield return Go2(shore);
            var freed = new Outcome();
            yield return Until(() => !item.Go.transform.Find("Physics Holder"), 30f, freed);
            Check("14: it is loose again with player 2 back", freed.Ok);
            Check("14: it is where it was", item.Go && Vector3.Distance(item.Record.Position, lay) <= 2, Where(item));
        }

        private IEnumerator SplitFloat()
        {
            yield return Go(shore);
            yield return Go2(Beside(shore, 3));
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, Under(sea));
            yield return Floats("14: float with two viewports", item);
        }

        // The mod's page is in the toolkit's Mods window, which no kit call opens for a given player.
        private IEnumerator SplitSwitch()
        {
            Skip("14: the settings page for player 2", "no kit call opens a settings page for a player");
            yield return Go(shore);
            yield return Go2(Beside(shore, 3));
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            var body = item.Record.Body;
            try
            {
                Plugin.Enabled.Value = false;
                Check("14: off with two players in, the tracker is empty", Tracker.ByItem.Count == 0, Tracker.ByItem.Count.ToString());
                Check("14: off, no claim of ours is left", !Claimed(body));
            }
            finally { Plugin.Enabled.Value = true; }
            var back = new Outcome();
            yield return Until(() => item.Record != null, 5f, back);
            Check("14: on again, the record is back", back.Ok);
        }

        private IEnumerator SplitDrop()
        {
            yield return Go(shore);
            yield return Go2(shore);
            if (!Along(40, out var away, "14: the point 40 m further inland")) yield break;
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            Tuning.TimeoutOverride = mpTimeout.Value;
            Mover.Place(item.Record, away);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var lay = item.Record.Position;
            yield return Go(far);
            yield return Go2(far);
            var running = new Outcome();
            yield return Until(() => SquareGone(lay) && item.Record.Clock > 5, 60f, running);
            Check("14: the clock runs before player 2 drops out", running.Ok, Where(item));
            using (var log = new LogCapture(true))
            {
                var dropped = new Outcome();
                yield return DropLocalPlayer(dropped);
                yield return Wait(2f);
                var thrown = log.Lines.Where(l => l.Contains("Exception") || l.Contains("NullReference")).ToArray();
                Check("14: player 2 drops out mid-clock", dropped.Ok && thrown.Length == 0 && Game.PlayerPositions().Count == 1,
                      $"dropped {dropped.Ok}, {Game.PlayerPositions().Count} positions, {string.Join(" | ", thrown.Take(3).ToArray())}");
            }
            var home = new Outcome();
            yield return Until(() => Home(item), mpTimeout.Value + 20, home);
            Check("14: it goes home at the timeout after the drop-out", home.Ok, Where(item));
        }

        // After 14.10, which drops player 2: joins again and drops out with the item in hand.
        private IEnumerator SplitDropHeld()
        {
            yield return Go(shore);
            var joined = new Outcome();
            yield return JoinLocalPlayer(joined);
            if (!joined.Ok || Second == null) { Check("14: player 2 joins again", false, $"{Net.LocalPlayers.Count} local players"); yield break; }
            yield return Go2(shore);
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            var grab = new Grab();
            yield return HandGrab(Second, item.Item, grab);
            if (!grab.Ok) { Skip("14: player 2 drops out while holding it", "the grab did not hold"); yield break; }
            using (var log = new LogCapture(true))
            {
                var dropped = new Outcome();
                yield return DropLocalPlayer(dropped);
                yield return Wait(5f);
                var hands = Grabbers(item, out int count);
                Check("14: nothing holds it 5 s after player 2 dropped out", dropped.Ok && item.Go && count == 0,
                      $"dropped {dropped.Ok}, {hands}; {Where(item)}");
                Noise("14", log);
            }
            yield return Go(far);
            yield return ClockRuns("14: with player 2 gone its clock runs", item);
        }
    }
}
