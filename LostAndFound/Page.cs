using ModdingToolkit;

namespace LostAndFound
{
    /// <summary>The settings page in the Mods window.</summary>
    internal static class Page
    {
        internal static void Add(Plugin mod) => ModSettings.AddPage(mod, Texts.PageTitle, page =>
        {
            page.Toggle(Texts.EnabledLabel, Plugin.Enabled);
            page.Slider(Texts.TimeoutLabel, Plugin.TimeoutMinutes, 1, 30);
            page.Note(Texts.PageNote);
        });
    }
}
