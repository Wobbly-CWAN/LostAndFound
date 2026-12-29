using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using ModdingToolkit;

// Lets the self-test project read the internal members below.
[assembly: InternalsVisibleTo("LostAndFoundSelfTest")]

namespace LostAndFound
{
    /// <summary>
    /// Mission items and artifacts float instead of sinking, are kept when their area unloads, and go back to
    /// their place after being lost for a while. The host's game decides.
    /// </summary>
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInDependency(ModdingToolkitPlugin.PluginGuid, MyPluginInfo.TOOLKIT_MIN)]
    [ModNetwork(NetworkSide.Host)]
    [TestedGameVersions("1.2.0.0", "1.1.0.0", "1.0.0.3", "0.9.6.5")]
    public class Plugin : ToolkitMod
    {
        internal static Plugin Instance { get; private set; }

        internal static ConfigEntry<bool> Enabled { get; private set; }
        internal static ConfigEntry<int> TimeoutMinutes { get; private set; }

        private static readonly string[] PartNames = { "water", "origin", "barrier" };
        private static readonly List<PatchGroup> Parts = new List<PatchGroup>();

        /// <summary>For the self-test: the patch groups that are missing or off, "" for none.</summary>
        internal static string PartsOff() => string.Join("; ", PartNames
            .Where(n => !Parts.Any(g => g.Name == n && g.Active))
            .Select(n => n + " (" + (Parts.FirstOrDefault(g => g.Name == n)?.Error ?? "never installed") + ")").ToArray());

        private void Awake() => Instance = this;

        protected override bool AutoPatch => false;

        protected override void OnModLoaded()
        {
            Enabled = BindConfig("General", "Enabled", true, "Keep lost mission items and artifacts. The host's setting counts.");
            TimeoutMinutes = BindConfig("General", "TimeoutMinutes", 5, "Minutes until a lost item goes back to its place. The host's setting counts.");

            ItemRules.Load(Resource("items.txt"), Resource("items-exclude.txt"));

            foreach (var name in PartNames) Parts.Add(ModPatches.Group(this, name, g => { }));

            Page.Add(this);
        }

        private static string Resource(string name)
        {
            using (var reader = new StreamReader(typeof(Plugin).Assembly.GetManifestResourceStream(name)))
                return reader.ReadToEnd();
        }
    }
}
