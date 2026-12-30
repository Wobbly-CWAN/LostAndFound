using System;
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using UnityEngine;

namespace LostAndFoundSelfTest
{
    // Keeps a character's left arm button pressed from the host, so a grab holds. Without it the next physics step's
    // SetPointing(false) calls ForceUngrab. Host only, and never called from guest code. Also says why a hand let go.
    internal static class HandDrive
    {
        private sealed class State
        {
            internal bool Pressed;
            internal float Until;
        }

        private static readonly Dictionary<PlayerCharacterMovement, State> Driven = new Dictionary<PlayerCharacterMovement, State>();
        private static readonly HashSet<RagdollHandJoint> Watched = new HashSet<RagdollHandJoint>();
        private static Harmony harmony;
        private static Action<string> say;

        internal static bool Available => true;

        internal static void Install(Action<string> log)
        {
            say = log;
            if (harmony != null) return;
            harmony = new Harmony("cwan.lostandfoundselftest.hands");
            harmony.Patch(AccessTools.Method(typeof(PlayerCharacterMovement), "SimulateInput"),
                prefix: new HarmonyMethod(typeof(HandDrive), nameof(InputPrefix)));
            harmony.Patch(AccessTools.Method(typeof(RagdollHandJoint), "ForceUngrab"),
                prefix: new HarmonyMethod(typeof(HandDrive), nameof(UngrabPrefix)));
            harmony.Patch(AccessTools.Method(typeof(RagdollHandJoint), "OnJointBreak"),
                prefix: new HarmonyMethod(typeof(HandDrive), nameof(BreakPrefix)));
        }

        internal static void Press(PlayerCharacter who) => Of(who).Pressed = true;

        /// <summary>The button goes up and the character is driven for 1 s more, so the release happens even with its controls off.</summary>
        internal static void Let(PlayerCharacter who)
        {
            var movement = who.GetPlayerCharacterMovement();
            if (!movement || !Driven.TryGetValue(movement, out var state) || !state.Pressed) return;
            state.Pressed = false;
            state.Until = Time.time + 1f;
        }

        internal static void Watch(RagdollHandJoint hand) => Watched.Add(hand);

        internal static void Clear()
        {
            Driven.Clear();
            Watched.Clear();
            harmony?.UnpatchSelf();
            harmony = null;
        }

        private static State Of(PlayerCharacter who)
        {
            var movement = who.GetPlayerCharacterMovement();
            if (!Driven.TryGetValue(movement, out var state)) Driven[movement] = state = new State();
            return state;
        }

        private static void InputPrefix(PlayerCharacterMovement __instance, ref PlayerInput input, ref bool bInputEnabled)
        {
            if (!Driven.TryGetValue(__instance, out var state)) return;
            if (!state.Pressed && Time.time > state.Until)
            {
                Driven.Remove(__instance);
                return;
            }
            input.horizontal = input.vertical = 0f;
            input.bJump = input.bRagdoll = false;
            input.xRotationAngle = 0f;
            input.bGameplayCameraExists = true;
            input.bRightArmGrab = false;
            input.bLeftArmGrab = state.Pressed;
            bInputEnabled = true;
        }

        private static void UngrabPrefix(RagdollHandJoint __instance)
        {
            try
            {
                if (!Watched.Contains(__instance) || !__instance.IsGrabbing()) return;
                // Frame 0 is this prefix and 1 the patched ForceUngrab.
                var trace = new StackTrace();
                var names = new List<string>();
                for (int i = 2; i < trace.FrameCount && names.Count < 5; i++)
                {
                    var method = trace.GetFrame(i).GetMethod();
                    names.Add(method.DeclaringType == null ? method.Name : method.DeclaringType.Name + "." + method.Name);
                }
                var ragdoll = __instance.GetComponentInParent<RagdollController>();
                say($"hand: let go, called by {string.Join(" < ", names.ToArray())}, pointing {__instance.IsPointing()}, "
                    + $"active ragdoll {(ragdoll ? ragdoll.IsActiveRagdoll().ToString() : "?")}");
            }
            catch (Exception e) { say("hand: the let-go line failed: " + e.Message); }
        }

        private static void BreakPrefix(RagdollHandJoint __instance, float breakForce)
        {
            try
            {
                if (Watched.Contains(__instance)) say($"hand: JOINT BROKE at {breakForce}");
            }
            catch (Exception e) { say("hand: the joint line failed: " + e.Message); }
        }
    }
}
