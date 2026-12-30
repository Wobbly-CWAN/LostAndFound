using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LostAndFoundSelfTest
{
    // What differs on Steam. Il2Cpp/Edition.Il2Cpp.cs has the same names for Game Pass.
    public partial class SelfTest
    {
        private static Object[] FindAll(Type type) => Object.FindObjectsOfType(type);

        /// <summary>A game object's field, of the class or one it derives from; false where there is none.</summary>
        [SuppressMessage("GamePass", "CWAN006", Justification = "Steam build only; Game Pass reads the property.")]
        private static bool TryRead(object on, string name, out object value)
        {
            for (var type = on.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field == null) continue;
                value = field.GetValue(on);
                return true;
            }
            value = null;
            return false;
        }

        /// <summary>Makes a kill barrier leave characters alone; false where its field isn't there.</summary>
        [SuppressMessage("GamePass", "CWAN006", Justification = "Steam build only; no hand drives a grab on Game Pass.")]
        private static bool SparePlayers(DestroyBarrier barrier)
        {
            var field = typeof(DestroyBarrier).GetField("bDestroyCharacters", BindingFlags.Instance | BindingFlags.NonPublic);
            field?.SetValue(barrier, false);
            return field != null;
        }

        /// <summary>The items of a game array or list; false for anything else.</summary>
        private static bool TryItems(object value, out IEnumerable<object> items)
        {
            items = value is IEnumerable many && !(value is string) ? many.Cast<object>() : null;
            return items != null;
        }

        private static object HookUnityLog(Action<string, string, LogType> handler)
        {
            Application.LogCallback callback = (text, trace, type) => handler(text, trace, type);
            Application.logMessageReceived += callback;
            return callback;
        }

        private static void UnhookUnityLog(object token) => Application.logMessageReceived -= (Application.LogCallback)token;
    }
}
