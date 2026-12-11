using System.Collections.Generic;
using System.Linq;
using MoreCompany.Cosmetics;
using UnityEngine;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// Host only: decides which cosmetic a piece becomes. Every cosmetic left in the pool has the same chance.
    /// Taken out of the pool first: blacklisted ones, ones already in the closet, and ones another piece in the world already rolled.
    /// </summary>
    internal static class Roller
    {
        /// <summary>Every registered cosmetic that may roll at all (not blacklisted).</summary>
        public static List<string> EligiblePool()
        {
            var black = Names.SplitList(Plugin.Blacklist.Value);
            return CosmeticRegistry.cosmeticInstances.Keys
                .Where(id => !black.Any(p => Names.Matches(p, id)))
                .ToList();
        }

        /// <summary>
        /// Returns the cosmetic for a new piece, or null if no cosmetics exist at all.
        /// spare = true when nothing unowned was left, so the piece shows an owned cosmetic and can't be added.
        /// </summary>
        public static string Roll(CosmeticScrap self, out bool spare)
        {
            spare = false;
            var pool = EligiblePool();
            if (pool.Count == 0)
            {
                // Everything is blacklisted: fall back to any cosmetic, as a spare.
                pool = CosmeticRegistry.cosmeticInstances.Keys.ToList();
                if (pool.Count == 0) return null;
                spare = true;
                return Pick(pool);
            }

            var circulating = new HashSet<string>();
            if (Plugin.AvoidDuplicatesInCirculation.Value)
                foreach (var other in Object.FindObjectsOfType<CosmeticScrap>())
                    if (other != self && !string.IsNullOrEmpty(other.CosmeticId)) circulating.Add(other.CosmeticId);

            var candidates = pool.Where(id => !Closet.IsOwned(id) && !circulating.Contains(id)).ToList();
            if (candidates.Count == 0)
                candidates = pool.Where(id => !Closet.IsOwned(id)).ToList(); // allow a duplicate in circulation before a spare

            if (candidates.Count == 0)
            {
                spare = true;
                return Pick(pool);
            }
            return Pick(candidates);
        }

        /// <summary>
        /// For the re-roll machine: a cosmetic that is not the one put in and not in the closet (and, where possible,
        /// not held by another piece in the world). Null when nothing qualifies, so the host refuses and charges nothing.
        /// </summary>
        public static string RollReplacement(CosmeticScrap piece)
        {
            string input = piece.CosmeticId;
            var pool = EligiblePool().Where(id => id != input && !Closet.IsOwned(id)).ToList();
            if (pool.Count == 0) return null;
            var circulating = new HashSet<string>();
            foreach (var other in Object.FindObjectsOfType<CosmeticScrap>())
                if (other != piece && !string.IsNullOrEmpty(other.CosmeticId)) circulating.Add(other.CosmeticId);
            var fresh = pool.Where(id => !circulating.Contains(id)).ToList();
            return Pick(fresh.Count > 0 ? fresh : pool);
        }

        private static string Pick(List<string> ids) => ids[Random.Range(0, ids.Count)];
    }
}
