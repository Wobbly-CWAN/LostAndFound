using System;
using LostAndFound;

namespace LostAndFoundSelfTest
{
    // The one guest step that names the mod: called only when the mod is loaded on the guest.
    public partial class SelfTest
    {
        private void GuestIdle(Action<string> detail) =>
            Reply("idle", detail, !Plugin.Active && Tracker.ByItem.Count == 0,
                  $"active {Plugin.Active};records {Tracker.ByItem.Count};ready {Plugin.Ready};parts off '{Plugin.PartsOff()}'");
    }
}
