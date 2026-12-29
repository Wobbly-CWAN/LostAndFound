using ModdingToolkit;

namespace LostAndFound
{
    /// <summary>The settings page in the Mods window.</summary>
    internal static class Page
    {
        internal static void Add(Plugin mod)
        {
            ModSettings.AddPage(mod, Texts.PageTitle, page =>
            {
                if (!Plugin.Ready) page.Note(Texts.OffNote);
                page.Toggle(Texts.EnabledLabel, Plugin.Enabled);
                page.Slider(Texts.TimeoutLabel, Plugin.TimeoutMinutes, 1, 30);
                page.Note(Texts.PageNote);
            });
            Plugin.Enabled.SettingChanged += (_, __) => ModSafe.Run(mod, "on and off", OnEnabledChanged);
        }

        // Switched off, every item is let go. Switched on, what is already in the world is picked up.
        private static void OnEnabledChanged()
        {
            if (Plugin.Enabled.Value)
            {
                if (Plugin.Active) Tracker.Sweep();
                return;
            }
            Barrier.TurnOff();
            Tracker.TurnOff();
        }
    }
}
