using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using ModdingToolkit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LostAndFoundSelfTest
{
    // What differs on Game Pass. Mono/Edition.Mono.cs has the same names for Steam.
    public partial class SelfTest
    {
        private static Object[] FindAll(Type type) => Object.FindObjectsOfType(Il2CppType.From(type)).ToArray();

        // Only the held rescue asks, and it is skipped here (HandDrive).
        private static bool SparePlayers(DestroyBarrier barrier) => false;

        /// <summary>A game object's field, a property of the interop class here; false where there is none.</summary>
        private static bool TryRead(object on, string name, out object value)
        {
            for (var type = on.GetType(); type != null; type = type.BaseType)
            {
                var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (property == null) continue;
                value = property.GetValue(on);
                return true;
            }
            value = null;
            return false;
        }

        /// <summary>The items of a game array or list; false for anything else. A game list is no .NET IEnumerable here.</summary>
        private static bool TryItems(object value, out IEnumerable<object> items)
        {
            // The array check as the toolkit writes it (the analyzer takes the interop base class for a game interface).
            bool many = typeof(Il2CppArrayBase).IsInstanceOfType(value)
                        || value.GetType().IsGenericType && value.GetType().Name.StartsWith("List`", StringComparison.Ordinal);
            items = many ? ModInterop.Items<object>(value).ToArray() : null;
            return many;
        }

        private static object HookUnityLog(Action<string, string, LogType> handler)
        {
            var callback = DelegateSupport.ConvertDelegate<Application.LogCallback>(handler);
            Application.add_logMessageReceived(callback);
            return callback;
        }

        private static void UnhookUnityLog(object token) => Application.remove_logMessageReceived((Application.LogCallback)token);
    }
}
