using System;

namespace LostAndFoundSelfTest
{
    // Not ported to Game Pass: the held checks are skipped there.
    internal static class HandDrive
    {
        internal static bool Available => false;

        internal static void Install(Action<string> log) { }

        internal static void Press(PlayerCharacter who) { }

        internal static void Let(PlayerCharacter who) { }

        internal static void Watch(RagdollHandJoint hand) { }

        internal static void Clear() { }
    }
}
