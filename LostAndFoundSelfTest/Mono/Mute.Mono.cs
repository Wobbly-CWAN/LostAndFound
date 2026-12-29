using System;
using FMODUnity;
using UnityEngine;

namespace LostAndFoundSelfTest
{
    // The game's sound is FMOD: AudioListener alone does nothing. The master channel group and bus:/ are muted every frame.
    internal sealed class Mute : MonoBehaviour
    {
        private static Action<string> line;
        private static Mute instance;
        private static bool open;
        private float born, lastApply, lastRead;

        /// <summary>Makes the hidden object that keeps the game silent. Touches FMOD only once it is up.</summary>
        internal static void Install(Action<string> log, bool on)
        {
            line = log;
            if (!on) { line("mute: off by config"); return; }
            if (instance) return;
            var host = new GameObject("LostAndFoundSelfTest mute") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            instance = host.AddComponent<Mute>();
            instance.born = Time.realtimeSinceStartup;
            bool up = false;
            try { up = RuntimeManager.IsInitialized; }
            catch (Exception) { }
            line($"mute: on at {Time.realtimeSinceStartup:F1} s, frame {Time.frameCount}, FMOD was already up: {up}");
            Apply();
        }

        /// <summary>The meter's control: the sound back for a while, or muted again.</summary>
        internal static void Set(bool heard)
        {
            open = heard;
            line(heard ? "mute: OFF for the meter" : "mute: ON again");
            Apply();
            ReadBack();
        }

        private void Update() => Tick();

        private void LateUpdate() => Tick();

        private void Tick()
        {
            float now = Time.realtimeSinceStartup;
            if (now - born < 120f || now - lastApply >= 1f)
            {
                lastApply = now;
                Apply();
            }
            if (now - lastRead >= 30f)
            {
                lastRead = now;
                ReadBack();
            }
        }

        private static void Apply()
        {
            try { AudioListener.volume = open ? 1f : 0f; }
            catch (Exception) { }
            try
            {
                if (!RuntimeManager.IsInitialized) return;
                RuntimeManager.CoreSystem.getMasterChannelGroup(out var group);
                group.setMute(!open);
                group.setVolume(open ? 1f : 0f);
            }
            catch (Exception) { }
            // Throws until the master bank is loaded.
            try { if (RuntimeManager.IsInitialized) RuntimeManager.GetBus("bus:/").setMute(!open); }
            catch (Exception) { }
        }

        private static void ReadBack()
        {
            string group = "not up", bus = "not up";
            try
            {
                if (RuntimeManager.IsInitialized)
                {
                    RuntimeManager.CoreSystem.getMasterChannelGroup(out var g);
                    g.getMute(out var muted);
                    g.getVolume(out var volume);
                    group = $"{muted} volume {volume:F2}";
                }
            }
            catch (Exception e) { group = "failed: " + e.Message; }
            try
            {
                if (RuntimeManager.IsInitialized)
                {
                    RuntimeManager.GetBus("bus:/").getMute(out var muted);
                    bus = muted.ToString();
                }
            }
            catch (Exception e) { bus = "failed: " + e.Message; }
            line($"mute: group mute {group}, bus mute {bus}, listener {AudioListener.volume:F2}");
        }
    }
}
