namespace LostAndFound
{
    /// <summary>Text players see. ASCII only.</summary>
    internal static class Texts
    {
        internal const string OffNote = "Lost and Found can't work on this game version, so it does nothing here.";

        internal const string PageTitle = "Lost and Found";
        internal const string EnabledLabel = "Keep lost items";
        internal const string TimeoutLabel = "Minutes away before an item goes back";
        internal const string PageNote =
            "Mission items and artifacts float instead of sinking, and are kept when you leave the area. " +
            "An item stays where it is while a player is near it. " +
            "Once everyone has left its area, it goes back to its original place after the minutes set above. " +
            "It also goes back when a player comes near its original place and nobody is near the item. " +
            "Switched off, floating items sink and stay where they are. " +
            "An item that is already in deep water when you switch this on may still vanish. " +
            "In multiplayer only the host's setting counts.";

        // The two feed messages.
        internal static string BackHome(string item) => "The " + item + " is back where it was found.";

        internal static string Rescued(string item) => "The " + item + " was put back on solid ground.";
    }
}
