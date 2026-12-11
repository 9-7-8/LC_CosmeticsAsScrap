using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// Host only. Around RoundManager.SpawnScrapInLevel:
    /// 1. sets the Cosmetic item's rarity on this moon so about TargetPerMoon pieces spawn,
    /// 2. sets its value range from frequency alone (ValuePerMoon / TargetPerMoon),
    /// 3. places more pieces if fewer than MinPerMoon spawned,
    /// 4. puts the moon's table back as it was.
    /// RoundManager / SelectableLevel / RandomScrapSpawn member names are GUESSES for v81 (see BUILD-AND-TEST.md).
    /// </summary>
    internal static class Spawning
    {
        /// <summary>Vanilla multiplies a scrap item's min/max by this when it spawns. Used until a RoundManager exists.</summary>
        public const float DefaultValueMultiplier = 0.4f;

        private static SpawnableItemWithRarity entry;
        private static List<SpawnableItemWithRarity> table;
        private static bool addedEntry;
        private static int oldRarity;
        private static HashSet<ulong> before;
        private static bool active;

        // ---------- value ----------

        public static float AverageValue =>
            Mathf.Max(1f, Plugin.ValuePerMoon.Value) / Mathf.Max(0.1f, Plugin.TargetPerMoon.Value);

        private static (float min, float max) ShownRange()
        {
            float spread = Mathf.Clamp01(Plugin.ValueSpread.Value);
            return (AverageValue * (1f - spread), AverageValue * (1f + spread));
        }

        /// <summary>Item min/max are stored before the game's multiplier, so divide by it.</summary>
        public static void ApplyValueRange(Item item, float multiplier)
        {
            if (item == null) return;
            if (multiplier <= 0f) multiplier = DefaultValueMultiplier;
            var (lo, hi) = ShownRange();
            item.minValue = Mathf.Max(1, Mathf.RoundToInt(lo / multiplier));
            item.maxValue = Mathf.Max(item.minValue + 1, Mathf.RoundToInt(hi / multiplier));
        }

        private static int RollShownValue()
        {
            var (lo, hi) = ShownRange();
            return Mathf.Max(1, Mathf.RoundToInt(Random.Range(lo, hi)));
        }

        // ---------- around SpawnScrapInLevel ----------

        public static void Before(RoundManager rm)
        {
            active = false;
            if (!Net.IsHost || CosmeticItem.Item == null || rm == null) return;
            var level = rm.currentLevel;                       // GUESS (v81 name)
            table = level?.spawnableScrap;                     // GUESS (v81 name)
            if (table == null) return;

            entry = table.FirstOrDefault(e => e != null && e.spawnableItem == CosmeticItem.Item);
            addedEntry = entry == null;
            if (addedEntry)
            {
                // A moon LethalLib didn't reach (some custom moons build their table late). Add for this round only.
                entry = new SpawnableItemWithRarity(CosmeticItem.Item, 0); // v81: the only constructor is (Item newItem, int newRarity) (checked 2026-12-11)
                table.Add(entry);
            }
            oldRarity = entry.rarity;
            before = new HashSet<ulong>(Object.FindObjectsOfType<CosmeticScrap>().Select(c => c.NetworkObjectId));
            active = true;

            ApplyValueRange(CosmeticItem.Item, rm.scrapValueMultiplier); // GUESS (v81 name)

            if (NoneWanted())
            {
                entry.rarity = 0;
                Plugin.Log.LogInfo("Closet is complete; no Cosmetic pieces today.");
                return;
            }

            float expectedScrap = (level.minScrap + level.maxScrap) / 2f * Mathf.Max(0.1f, rm.scrapAmountMultiplier); // GUESS (v81 names)
            int others = table.Where(e => e != null && e != entry).Sum(e => Mathf.Max(0, e.rarity));
            entry.rarity = RarityFor(Plugin.TargetPerMoon.Value, others, expectedScrap);
            Plugin.Log.LogInfo($"{level.PlanetName}: Cosmetic rarity {entry.rarity} against {others} for the rest " + // GUESS PlanetName
                               $"(about {expectedScrap:0.#} scrap, aiming for {Plugin.TargetPerMoon.Value}); value about {AverageValue:0}");
        }

        /// <summary>
        /// Each scrap slot picks by weight, so expected pieces = N * r / (S + r). Solving for T pieces: r = T * S / (N - T).
        /// </summary>
        internal static int RarityFor(float target, int othersTotal, float expectedScrap)
        {
            if (target <= 0f) return 0;
            if (othersTotal <= 0) return 100; // only our item on the table
            if (expectedScrap <= target + 0.01f) return othersTotal * 20; // tiny moon: make it most of the table
            double r = target * othersTotal / (expectedScrap - target);
            return (int)System.Math.Min(int.MaxValue / 4, System.Math.Max(1, System.Math.Ceiling(r)));
        }

        /// <summary>Runs after a successful spawn pass: tops up to MinPerMoon.</summary>
        public static void After(RoundManager rm)
        {
            if (!active || !Net.IsHost || NoneWanted()) return;
            int spawned = Object.FindObjectsOfType<CosmeticScrap>().Count(c => !before.Contains(c.NetworkObjectId));
            int missing = Plugin.MinPerMoon.Value - spawned;
            for (int i = 0; i < missing; i++) SpawnOne(rm);
            if (missing > 0) Plugin.Log.LogInfo($"Placed {missing} extra Cosmetic piece(s) so the moon has at least {Plugin.MinPerMoon.Value}.");
        }

        /// <summary>Always runs (finalizer): put the moon's table back.</summary>
        public static void Restore()
        {
            if (entry != null)
            {
                if (addedEntry) table?.Remove(entry);
                else entry.rarity = oldRarity;
            }
            entry = null; table = null; before = null; addedEntry = false; active = false;
        }

        private static bool NoneWanted() =>
            Plugin.StopSpawningWhenAllOwned.Value && Closet.Ready && Closet.AllEligibleOwned();

        /// <summary>
        /// Places one piece at an unused scrap spot, the way vanilla does, and gives it a value.
        /// Vanilla syncs scrap values in one RPC before this runs, so the value rides on CAS_ItemId instead.
        /// </summary>
        private static void SpawnOne(RoundManager rm)
        {
            var spots = Object.FindObjectsOfType<RandomScrapSpawn>();                     // GUESS (v81 name)
            if (spots.Length == 0) { Plugin.Log.LogWarning("No scrap spots on this moon; can't place a Cosmetic piece."); return; }
            var free = spots.Where(s => !s.spawnUsed).ToArray();                          // GUESS (v81 name)
            var spot = (free.Length > 0 ? free : spots)[Random.Range(0, free.Length > 0 ? free.Length : spots.Length)];
            spot.spawnUsed = true;

            Vector3 pos = spot.transform.position;
            Transform parent = rm.spawnedScrapContainer;                                  // GUESS (v81 name)
            var go = Object.Instantiate(CosmeticItem.Prefab, pos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), parent);
            var piece = go.GetComponent<CosmeticScrap>();
            int value = RollShownValue();
            piece.fallTime = 0f;          // drop to the floor like vanilla scrap (GUESS v81 name)
            piece.SetScrapValue(value);   // GUESS (v81 name)
            piece.HostSetValue = value;
            go.GetComponent<NetworkObject>().Spawn();
            rm.totalScrapValueInLevel += value;                                           // GUESS (v81 name)
        }
    }
}
