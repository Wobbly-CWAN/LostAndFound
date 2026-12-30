using System.Collections;
using System.Linq;
using LostAndFound;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LostAndFoundSelfTest
{
    // Sections 3 to 6: floating, shallow water, the kill barrier and the search for dry ground.
    public partial class SelfTest
    {
        private GameObject barrier;
        private GameObject mask;
        private Spawned rescued;

        private Vector3 Under(Vector3 at) => new Vector3(at.x, SeaLevel(at) - 2, at.z);

        private static bool AtSurface(Spawned item) =>
            Mathf.Abs(item.Record.Body.worldCenterOfMass.y - SeaLevel(item.Record.Position)) <= 0.4f;

        private static string Floating(Spawned item) => item.Go
            ? $"centre {item.Record?.Body.worldCenterOfMass.y:F2}, surface {SeaLevel(item.Go.transform.position):F2}, speed {item.Record?.Body.velocity.magnitude:F2}"
            : "destroyed";

        /// <summary>An artifact put 2 m under the sea comes up, is claimed and wet, and stays.</summary>
        private IEnumerator Floats(string what, Spawned item)
        {
            var calm = new Outcome();
            float next = Time.time;
            yield return Until(() =>
            {
                if (Time.time >= next && item.Record != null)
                {
                    next = Time.time + 0.25f;
                    Info($"{what}: {SeaLevel(item.Record.Position) - item.Record.Body.worldCenterOfMass.y:F2} m under the surface, "
                         + $"speed {item.Record.Body.velocity.magnitude:F2}, t={Time.time:F2}");
                }
                return AtSurface(item) && item.Record.Body.velocity.magnitude < 0.3f;
            }, 15f, calm);
            Check($"{what}: it comes to the surface and calms down", calm.Ok, $"{calm.Seconds:F1} s, {Floating(item)}");
            if (!calm.Ok) yield break;
            var wet = new Outcome();
            yield return Until(() => item.Record.Wet, 2f, wet);
            bool claimed = ModPhysics.IsClaimed(item.Record.Body, out var by, out _) && by == Plugin.Instance;
            Check($"{what}: its body is claimed by the mod and it is wet", claimed && wet.Ok, $"claimed {claimed}, wet {wet.Ok}");
            var stays = new Outcome();
            yield return Stays(() => item.Go && AtSurface(item), 10f, stays);
            Check($"{what}: it stays alive at the surface for 10 s", stays.Ok, Floating(item));
        }

        // What the game's water delete goes by, for a prop that outlives it.
        private void PropState(Spawned prop)
        {
            var position = prop.Go.transform.position;
            var item = prop.Item;
            object Read(string name) => TryRead(item, name, out var value) ? value : null;
            string under = TryGround(position, out var ground) ? ground.y.ToString("F2") : "none";
            Info($"3: prop at {position}, {position.y - SeaLevel(position):F2} m over the surface, ground {under}, no record {Tracker.Of(item) == null}, "
                 + $"override {Read("bOverrideDestoryInWater")}, countdown {Read("inWaterDestroyCoroutine") != null}, "
                 + $"mask {(Read("waterMask") as Object) != null}, water objects {(Read("waterObjects") as System.Array)?.Length}");
        }

        private IEnumerator Float()
        {
            if (!Need("3", (hasShore, "SHORE and SEA"), (hasInland, "INLAND"), (artifact != null, "ARTIFACT"), (plain != null, "PLAIN")))
                yield break;
            yield return Go(shore);
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            // Into the sea from above, along the shore and not toward the land.
            var drop = sea + Vector3.Cross(Vector3.up, landward) * 3;
            drop.y = SeaLevel(sea) + 1;
            var prop = new Spawned();
            yield return Make(plain, drop, prop, "the plain prop");
            var fell = new Outcome();
            yield return Until(() => prop.Called && (!prop.Go || prop.Go.transform.position.y < SeaLevel(sea)), 5f, fell);
            Check("3: the plain prop falls into the sea", fell.Ok, prop.Go ? prop.Go.transform.position.ToString() : "destroyed");
            var gone = new Outcome();
            float next = Time.time;
            yield return Until(() =>
            {
                if (prop.Go && Time.time >= next)
                {
                    next = Time.time + 1;
                    PropState(prop);
                }
                return prop.Called && !prop.Go;
            }, 12f, gone);
            if (!gone.Ok && prop.Go) PropState(prop);
            Check("3: the water deletes the plain prop, as vanilla does", gone.Ok, $"{gone.Seconds:F1} s");
            Mover.Place(item.Record, Under(sea));
            yield return Floats("3", item);
            if (item.Record == null) yield break;
            Info($"3: waters while floating: {item.Record.Waters.Count}, in a mask {Floater.Masked(item.Record)}");
            Mover.Place(item.Record, inland);
            yield return Wait(1f);
            Info($"3: waters after leaving: {item.Record?.Waters.Count}");
        }

        private IEnumerator Shallow()
        {
            if (!Need("4", (hasShore, "SHORE"), (hasInland, "INLAND"), (hasSurf, "SURF"), (artifact != null, "ARTIFACT"))) yield break;
            yield return Go(shore);
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, surf + Vector3.up * 0.5f);
            // It is at rest where it was put until the fall starts.
            yield return Until(() => item.Record.Body.velocity.magnitude > 0.1f, 3f);
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            Check("4: it comes to rest in the surf", rest.Ok, item.Go ? item.Record.Position + ", speed " + item.Record.Body.velocity.magnitude : "destroyed");
            if (!rest.Ok) yield break;
            var at = item.Record.Position;
            var stays = new Outcome();
            yield return Stays(() => item.Go && Vector3.Distance(item.Record.Position, at) <= 0.5f, 8f, stays);
            Check("4: it stays where it came to rest for 8 s", stays.Ok, item.Go ? $"{Vector3.Distance(item.Record.Position, at):F2} m away" : "destroyed");
        }

        private void RemoveMask()
        {
            if (mask) Object.Destroy(mask);
        }

        /// <summary>The game's mask field, its exit call and its grab hook.</summary>
        private IEnumerator Hooks()
        {
            if (!Need("3h", (hasShore, "SHORE and SEA"), (hasInland, "INLAND"), (artifact != null, "ARTIFACT"))) yield break;
            yield return Go(shore);
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            Mover.Place(item.Record, Under(sea));
            yield return Floats("3h", item);
            if (item.Record == null) yield break;

            // The mask, built in the same order as the barrier.
            RemoveMask();
            mask = new GameObject("LostAndFoundSelfTest mask");
            mask.transform.position = item.Record.Position;
            var box = mask.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(6, 40, 6);
            mask.AddComponent<WaterMask>();
            var marked = new Outcome();
            yield return Until(() => item.Record == null || Floater.Masked(item.Record), 3f, marked);
            Check("3h: the game marks the artifact as inside the mask",
                marked.Ok && item.Record != null && TryRead(item.Item, "waterMask", out var held) && (held as Object) != null,
                $"{marked.Seconds:F1} s");
            var let = new Outcome();
            yield return Until(() => item.Record == null || (item.Record.Claim == null && !item.Record.Wet), 3f, let);
            Check("3h: inside a mask the mod lets go of it", let.Ok && item.Record != null, Floating(item));
            RemoveMask();
            var cleared = new Outcome();
            yield return Until(() => item.Record == null || !Floater.Masked(item.Record), 3f, cleared);
            Check("3h: with the mask destroyed the mark is gone", cleared.Ok && item.Record != null, $"{cleared.Seconds:F1} s");
            if (item.Record == null) yield break;
            yield return Floats("3h, after the mask", item);
            if (item.Record == null) yield break;

            // The game's exit call. Moved directly, not by Mover.Place, whose re-read would empty the set by itself.
            int before = item.Record.Waters.Count;
            item.Record.Body.transform.position = inland + Vector3.up;
            Physics.SyncTransforms();
            var left = new Outcome();
            yield return Until(() => item.Record == null || item.Record.Waters.Count == 0, 3f, left);
            int now = item.Record?.Waters.Count ?? -1;
            Check("3h: carried out of the sea, the game's exit call takes its water off the record",
                item.Record != null && before > 0 && now < before, $"{before} before, {now} now");
            if (item.Record == null) yield break;

            // The grab hook, by a direct call: no hand is automated.
            var hand = FindAll(typeof(RagdollHandJoint)).Select(o => o as RagdollHandJoint).FirstOrDefault(h => h);
            var who = FindAll(typeof(PlayerCharacter)).Select(o => o as PlayerCharacter).FirstOrDefault(c => c);
            Check("3h: a player and a hand are there", hand && who);
            if (!hand || !who) yield break;
            item.Record.Rescued = true;
            item.Item.OnPlayerArmGrab(who, hand);
            Check("3h: a direct call of the game's grab method runs the mod's hook",
                !item.Record.Rescued && item.Item.HasGrabbers());
            item.Item.OnPlayerArmRelease(who, hand);
            Check("3h: after the release call nothing holds it", !item.Item.HasGrabbers());
        }

        // ================================================================== the barrier

        private Vector3 BuildBarrier(float height, bool sparePlayers = false)
        {
            RemoveBarrier();
            TryGround(shore + landward * 35, out var ground);
            barrier = new GameObject("LostAndFoundSelfTest barrier");
            barrier.transform.position = ground + Vector3.up * height;
            var box = barrier.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(4, 2, 4);
            var destroyer = barrier.AddComponent<DestroyBarrier>();
            if (sparePlayers && !SparePlayers(destroyer)) Check("the test barrier can spare players", false);
            return barrier.transform.position;
        }

        private void RemoveBarrier()
        {
            if (barrier) Object.Destroy(barrier);
        }

        // Its centre in the middle of the trigger.
        private static void Into(Spawned item, Vector3 centre) =>
            Mover.Place(item.Record, centre - Vector3.up * (Game.HeightOf(item.Item) / 2 + 0.1f));

        private static bool OnGround(Spawned item, out Vector3 ground)
        {
            bool hit = Physics.Raycast(item.Record.Position + Vector3.up * 0.3f, Vector3.down, out var under,
                Game.HeightOf(item.Item) / 2 + 1.5f, Game.GroundMask, QueryTriggerInteraction.Ignore);
            ground = under.point;
            return hit;
        }

        private IEnumerator BarrierRescue()
        {
            rescued = null;
            if (!Need("5", (hasShore, "SHORE"), (hasInland, "INLAND"), (artifact != null, "ARTIFACT"), (plain != null, "PLAIN"))) yield break;
            yield return Go(shore);
            var centre = BuildBarrier(6);
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;

            var toward = centre - inland;
            toward.y = 0;
            for (int step = 1; step <= 10; step++)
            {
                TryGround(inland + toward * (step / 10f), out var at);
                Mover.Place(item.Record, at);
                // Moving at every frame: a dry point is only stored when the mod's half-second tick sees motion,
                // and ground friction stops a single push within a few frames.
                yield return Until(() => { item.Record.Body.velocity = toward.normalized; return false; }, 0.6f);
            }
            Info($"5: a dry point is stored: {item.Record.Trail.Newest.HasValue}");

            Told.Clear();
            var name = Game.NameOf(item.Item);
            Into(item, centre);
            var saved = new Outcome();
            yield return Until(() => item.Record.Rescued, 5f, saved);
            Check("5: the barrier rescues the artifact", saved.Ok, item.Go ? item.Record.Position.ToString() : "destroyed");
            if (!saved.Ok) yield break;
            rescued = item;
            Info($"5: search step {ShoreSearch.LastStep}, rays {ShoreSearch.LastRays}, checks {ShoreSearch.LastChecks}, " +
                 $"{Vector3.Distance(item.Record.Position, centre):F1} m from the contact");
            var rest = new Outcome();
            yield return AtRest(item, 10f, rest);
            Check("5: it is alive and active", item.Go && item.Go.activeInHierarchy);
            var ground = default(Vector3);
            bool stands = item.Go && OnGround(item, out ground);
            Check("5: it is on dry ground", stands && ModWorld.WaterDepth(ground) == 0, stands ? ground.ToString() : "no ground under it");
            Check("5: within 16 m of the contact, at a close dry point", item.Go && Vector3.Distance(item.Record.Position, centre) <= 16
                  && ShoreSearch.LastStep == 1, $"step {ShoreSearch.LastStep}");
            Check("5: the feed says so", Told.Contains(Texts.Rescued(name)), string.Join(" | ", Told.ToArray()));

            var prop = new Spawned();
            yield return Make(plain, centre, prop, "the plain prop");
            var gone = new Outcome();
            yield return Until(() => prop.Called && !prop.Go, 5f, gone);
            Check("5: the barrier destroys the plain prop", gone.Ok);
        }

        private IEnumerator FloatAgain()
        {
            if (!Need("5b", (rescued != null && rescued.Record != null, "section 5's rescued artifact"))) yield break;
            Mover.Place(rescued.Record, Under(sea));
            yield return Floats("5b", rescued);
        }

        private IEnumerator Search()
        {
            if (!Need("6", (hasShore, "SHORE"), (hasInland, "INLAND"), (artifact != null, "ARTIFACT"))) yield break;
            yield return Go(shore);
            // Under the terrain: an item that fell through the map into a kill volume.
            var centre = BuildBarrier(-3);
            var item = new Spawned();
            yield return MakeItem(artifact, inland + Vector3.up, item, "the artifact");
            if (item.Record == null) yield break;
            item.Record.Trail = new DryTrail();
            ShoreSearch.LastStep = ShoreSearch.LastRays = ShoreSearch.LastChecks = 0;
            Into(item, centre);
            var saved = new Outcome();
            yield return Until(() => item.Record.Rescued, 5f, saved);
            var found = item.Go ? item.Record.Position : Vector3.zero;
            TryGround(centre, out var below);
            Info($"6: contact {centre}, {centre.y - below.y:+0.0;-0.0} m over the ground; step {ShoreSearch.LastStep}, rays {ShoreSearch.LastRays}, " +
                 $"checks {ShoreSearch.LastChecks}, item at {found}");
            Check("6: the barrier rescues the artifact", saved.Ok);
            Check("6: the ring search answered", ShoreSearch.LastStep == 2, "step " + ShoreSearch.LastStep);
            Check("6: at most 72 rays and 12 checks", ShoreSearch.LastRays <= 72 && ShoreSearch.LastChecks <= 12,
                  $"{ShoreSearch.LastRays} rays, {ShoreSearch.LastChecks} checks");
            Check("6: within 32 m of the contact", saved.Ok && Vector3.Distance(found, centre) <= 32, $"{Vector3.Distance(found, centre):F1} m");
        }
    }
}
