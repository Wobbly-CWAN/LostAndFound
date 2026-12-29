using System;

namespace LostAndFoundSelfTest
{
    // Not ported to Game Pass: the behaviour there would need ClassInjector. No Game Pass run of these sections yet.
    internal static class Mute
    {
        internal static void Install(Action<string> log, bool on) => log("mute: not available on this edition");

        internal static void Set(bool heard) { }
    }
}
