using System.Collections;
using BepInEx;
using LostAndFound;
using ModdingToolkit.Testing;

namespace LostAndFoundSelfTest
{
    // Never released. The toolkit's runner starts the game, loads a save slot, runs WorldChecks and quits.
    [BepInPlugin("cwan.lostandfoundselftest", "LostAndFoundSelfTest", "0.0.1")]
    [BepInDependency("cwan.moddingtoolkit")]
    // Soft, so a mod that failed to load is a FAIL line below instead of a silent skip of the whole test.
    [BepInDependency("cwan.lostandfound", BepInDependency.DependencyFlags.SoftDependency)]
    public class SelfTest : SelfTestPlugin
    {
        protected override IEnumerator WorldChecks()
        {
            yield return Guard("1 loaded", Loaded());
        }

        private IEnumerator Loaded()
        {
            bool loaded = PluginLoaded("cwan.lostandfound");
            Check("Lost and Found is loaded", loaded);
            if (!loaded) yield break;
            string off = Plugin.PartsOff();
            Check("every part hooked the game", off.Length == 0, off);
            int listed = ItemRules.Items.Count, excluded = ItemRules.Excluded.Count;
            Check("the item lists parsed", listed > 0 && excluded > 0, listed + " listed, " + excluded + " excluded");
            Check("at least 100 ids are listed", listed >= 100, listed.ToString());
            Check("14 ids are excluded", excluded == 14, excluded.ToString());
        }
    }
}
