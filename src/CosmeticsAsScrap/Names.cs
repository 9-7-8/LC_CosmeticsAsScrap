using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using MoreCompany.Cosmetics;

namespace CosmeticsAsScrap
{
    internal static class Names
    {
        /// <summary>MoreCompany cosmetics have only an ID, so build a readable name from it.</summary>
        public static string Pretty(string cosmeticId)
        {
            if (string.IsNullOrEmpty(cosmeticId)) return "Cosmetic";
            var sb = new StringBuilder(cosmeticId.Length + 4);
            char prev = ' ';
            foreach (char c in cosmeticId)
            {
                if (c == '_' || c == '-' || c == '.') { sb.Append(' '); prev = ' '; continue; }
                if (char.IsUpper(c) && char.IsLower(prev)) sb.Append(' ');
                sb.Append(c);
                prev = c;
            }
            string spaced = string.Join(" ", sb.ToString().Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries));
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(spaced.ToLowerInvariant());
        }

        /// <summary>32-bit FNV-1a. Used to keep a piece's cosmetic in the game's one-int item save slot.</summary>
        public static int Hash(string s)
        {
            unchecked
            {
                const uint FnvOffset = 2166136261, FnvPrime = 16777619;
                uint h = FnvOffset;
                foreach (char c in s) { h ^= c; h *= FnvPrime; }
                return (int)h;
            }
        }

        public static string FromHash(int hash)
        {
            string found = null;
            foreach (var id in CosmeticRegistry.cosmeticInstances.Keys)
            {
                if (Hash(id) != hash) continue;
                if (found != null) { Plugin.Log.LogWarning($"Hash collision between {found} and {id}; using {found}"); break; }
                found = id;
            }
            return found;
        }

        /// <summary>
        /// Splits a comma-separated list of cosmetic IDs. Some cosmetic IDs contain a comma themselves (seen in the pack:
        /// "SpookyFingas,BongoCat"), so a run of parts that together spell a registered ID is read as that one ID.
        /// </summary>
        public static List<string> SplitList(string csv)
        {
            var parts = (csv ?? "").Split(',').Select(x => x.Trim()).ToList();
            // IDs are compared with outer spaces ignored: some have one (seen: " hgg.naruto.mask.tobi").
            var known = new HashSet<string>((CosmeticRegistry.cosmeticInstances?.Keys ?? Enumerable.Empty<string>()).Select(k => k.Trim()), System.StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();
            for (int i = 0; i < parts.Count; i++)
            {
                int take = 1;
                if (known.Count > 0)
                    for (int j = parts.Count; j > i + 1; j--)
                        if (known.Contains(string.Join(",", parts.Skip(i).Take(j - i)))) { take = j - i; break; }
                string item = string.Join(",", parts.Skip(i).Take(take));
                i += take - 1;
                if (item.Length > 0) result.Add(item);
            }
            return result;
        }

        /// <summary>Exact ID, or a pattern ending in * that matches a prefix. Case-insensitive.</summary>
        public static bool Matches(string pattern, string id)
        {
            pattern = pattern.Trim(); id = id.Trim();
            if (pattern.EndsWith("*"))
                return id.StartsWith(pattern.Substring(0, pattern.Length - 1), System.StringComparison.OrdinalIgnoreCase);
            return string.Equals(pattern, id, System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
