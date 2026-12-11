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
                uint h = 2166136261;
                foreach (char c in s) { h ^= c; h *= 16777619; }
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

        public static List<string> SplitList(string csv) =>
            (csv ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

        /// <summary>Exact ID, or a pattern ending in * that matches a prefix. Case-insensitive.</summary>
        public static bool Matches(string pattern, string id)
        {
            if (pattern.EndsWith("*"))
                return id.StartsWith(pattern.Substring(0, pattern.Length - 1), System.StringComparison.OrdinalIgnoreCase);
            return string.Equals(pattern, id, System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
