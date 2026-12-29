using System;
using System.Collections.Generic;

namespace LostAndFound
{
    /// <summary>
    /// The baked item lists (items.txt and items-exclude.txt, written by tools/gen-items.py). A line is
    /// "guid" or "guid kind name"; "#" starts a comment. No Unity types: the offline tests link this file.
    /// </summary>
    internal static class ItemRules
    {
        /// <summary>The ids in items.txt, normalized. Empty until Load.</summary>
        internal static HashSet<string> Items { get; private set; } = new HashSet<string>();

        /// <summary>The ids in items-exclude.txt, normalized. Empty until Load.</summary>
        internal static HashSet<string> Excluded { get; private set; } = new HashSet<string>();

        internal static void Load(string items, string excluded)
        {
            Items = Parse(items);
            Excluded = Parse(excluded);
        }

        /// <summary>An asset id without dashes, in lower case.</summary>
        internal static string Normalize(string guid) => (guid ?? "").Replace("-", "").ToLowerInvariant();

        internal static bool Listed(string guid) => Items.Contains(Normalize(guid));

        /// <summary>Whether an item is one the mod looks after. The exclude list isn't consulted here.</summary>
        internal static bool Counts(bool artifact, bool marked, string assetId) => artifact || marked || Listed(assetId);

        /// <summary>The ids of one list file. A malformed line throws a FormatException with its number.</summary>
        internal static HashSet<string> Parse(string text)
        {
            var ids = new HashSet<string>();
            var lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                int comment = lines[i].IndexOf('#');
                var line = comment < 0 ? lines[i] : lines[i].Substring(0, comment);
                var parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) continue;

                var id = Normalize(parts[0].TrimStart('\uFEFF'));
                bool kind = parts.Length >= 3 && (parts[1] == "spawn" || parts[1] == "deliver" || parts[1] == "hand");
                if (!IsId(id) || (parts.Length > 1 && !kind))
                    throw new FormatException("line " + (i + 1) + ": not \"guid\" or \"guid kind name\": " + line.Trim());
                ids.Add(id);
            }
            return ids;
        }

        private static bool IsId(string id)
        {
            if (id.Length != 32) return false;
            foreach (var c in id)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) return false;
            return true;
        }
    }
}
