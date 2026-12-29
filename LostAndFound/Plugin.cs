using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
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
    // Only builds that have passed the self-test in the game.
    [TestedGameVersions("1.2.0.0", "1.1.0.0", "1.0.0.3")]
    public class Plugin : ToolkitMod
    {
        internal static Plugin Instance { get; private set; }

        /// <summary>The mod's log, for the static classes.</summary>
        internal static ManualLogSource LogLines => Instance.Log;

        internal static ConfigEntry<bool> Enabled { get; private set; }
        internal static ConfigEntry<int> TimeoutMinutes { get; private set; }

        private static readonly string[] PartNames = { "water", "origin", "barrier", "scenes" };
        private static readonly List<PatchGroup> Parts = new List<PatchGroup>();

        /// <summary>For the self-test: the patch groups that are missing or off, "" for none.</summary>
        internal static string PartsOff() => string.Join("; ", PartNames
            .Where(n => !Parts.Any(g => g.Name == n && g.Active))
            .Select(n => n + " (" + (Parts.FirstOrDefault(g => g.Name == n)?.Error ?? "never installed") + ")").ToArray());

        // False until the lists are loaded and the parts the mod can't do without have hooked the game.
        private static bool ready;

        // In a world that isn't free roam.
        private static bool idle;

        /// <summary>Whether the parts the mod can't do without have hooked the game.</summary>
        internal static bool Ready => ready;

        /// <summary>Whether the mod does anything right now: switched on, the host, and not in a menu or arcade world.</summary>
        internal static bool Active => ready && Enabled.Value && !idle && Net.IsAuthority;

        private void Awake() => Instance = this;

        private void Update()
        {
            if (!Active) return;
            // Rescues first: the tracker must not act on an item that still waits at its barrier.
            ModSafe.Run(this, "rescue queue", Barrier.Step);
            ModSafe.Run(this, "tracker", Tracker.Tick);
        }

        private void FixedUpdate()
        {
            if (Active) ModSafe.Run(this, "floating step", Floater.Step);
        }

        protected override bool AutoPatch => false;

        protected override void OnModLoaded()
        {
            Enabled = BindConfig("General", "Enabled", true, "Keep lost mission items and artifacts. The host's setting counts.");
            TimeoutMinutes = BindConfig("General", "TimeoutMinutes", 5, "Minutes after everyone has left a lost item's area before it goes back to its place. The host's setting counts.");

            ItemRules.Load(Resource("items.txt"), Resource("items-exclude.txt"));

            var water = ModPatches.Group(this, PartNames[0], Floater.Install);
            var origin = ModPatches.Group(this, PartNames[1], Tracker.Install);
            Parts.Add(water);
            Parts.Add(origin);
            Parts.Add(ModPatches.Group(this, PartNames[2], Barrier.Install));
            Parts.Add(ModPatches.Group(this, PartNames[3], Keep.Install));
            // Without records nothing counts, and without the water part nothing floats.
            ready = water.Active && origin.Active;
            if (!ready) Log.LogError("Lost and Found does nothing on this game version: " + PartsOff());

            Page.Add(this);

            idle = ModWorld.Kind != WorldKind.None && !ModWorld.IsFreeRoam;
            ModWorld.Unloading += _ =>
            {
                Forget();
                idle = false;
            };
            ModWorld.Loaded += _ =>
            {
                idle = !ModWorld.IsFreeRoam;
                if (idle) Forget();
            };
        }

        // Every record goes; no object is touched.
        private static void Forget()
        {
            Barrier.Clear();
            Tracker.Clear();
        }

        private static string Resource(string name)
        {
            using (var reader = new StreamReader(typeof(Plugin).Assembly.GetManifestResourceStream(name)))
                return reader.ReadToEnd();
        }
    }
}
