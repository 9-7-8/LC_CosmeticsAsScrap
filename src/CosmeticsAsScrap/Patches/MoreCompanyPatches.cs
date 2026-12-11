using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MoreCompany;
using MoreCompany.Cosmetics;
using UnityEngine;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// Every MoreCompany name here was read from its source at 1.14.0 (commit ea4ddf9); see research/MORECOMPANY-HOOKS.md.
    /// CAS never changes the player's own selection (locallySelectedCosmetics / the .mcs file). It only filters
    /// what is shown while in a lobby, so the main menu keeps everything and closeting something reveals it at once.
    /// </summary>
    [HarmonyPatch]
    internal static class MoreCompanyPatches
    {
        /// <summary>Each player's equipped list as MoreCompany delivered it, before CAS filtered it.</summary>
        private static readonly Dictionary<int, List<string>> raw = new Dictionary<int, List<string>>();

        // ---------- players, dead bodies, Masked ----------

        // The one place every machine applies a player's cosmetics (and fills playerIdsAndCosmetics,
        // which dead bodies and Masked copy). Filtering here covers all three.
        [HarmonyPatch(typeof(CosmeticSyncPatch), nameof(CosmeticSyncPatch.UpdateCosmeticsForPlayer))]
        [HarmonyPrefix]
        private static void FilterPlayer(int playerClientId, ref List<string> splitMessage)
        {
            if (!Closet.InLobby || splitMessage == null) return;
            raw[playerClientId] = new List<string>(splitMessage);
            splitMessage = Closet.FilterOwned(splitMessage);
        }

        public static void ReapplyAll()
        {
            var players = StartOfRound.Instance?.allPlayerScripts;
            if (players == null) return;
            foreach (var kv in raw.ToList())
            {
                if (kv.Key < 0 || kv.Key >= players.Length || players[kv.Key] == null) continue;
                try { CosmeticSyncPatch.UpdateCosmeticsForPlayer(kv.Key, new List<string>(kv.Value)); }
                catch (Exception e) { Plugin.Log.LogWarning($"Couldn't refresh cosmetics for player {kv.Key}: {e.Message}"); }
            }
        }

        /// <summary>Send our own (unfiltered) equipped list again, so others' caches are complete.</summary>
        public static void ResendOwn()
        {
            if (StartOfRound.Instance?.localPlayerController == null) return;
            try { CosmeticSyncPatch.SyncCosmeticsToOtherClients(); }
            catch (Exception e) { Plugin.Log.LogWarning($"Couldn't re-send cosmetics: {e.Message}"); }
        }

        public static void ClearCache() => raw.Clear();

        [HarmonyPatch(typeof(StartOfRound), "OnPlayerDC")] // MoreCompany patches the same method with this parameter name
        [HarmonyPostfix]
        private static void ForgetPlayer(int playerObjectNumber) => raw.Remove(playerObjectNumber);

        // ---------- in-game cosmetic window ----------

        private static bool FilterUi => CosmeticRegistry.menuIsInGame && Closet.InLobby;

        // List only closeted cosmetics in the in-game window. The main-menu window (menuIsInGame == false) is untouched.
        [HarmonyPatch(typeof(CosmeticRegistry), nameof(CosmeticRegistry.PopulateCosmetics))]
        [HarmonyPrefix]
        private static void SwapRegistry(out Dictionary<string, CosmeticInstance> __state)
        {
            __state = null;
            if (!FilterUi) return;
            __state = CosmeticRegistry.cosmeticInstances;
            CosmeticRegistry.cosmeticInstances = __state.Where(kv => Closet.IsOwned(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        [HarmonyPatch(typeof(CosmeticRegistry), nameof(CosmeticRegistry.PopulateCosmetics))]
        [HarmonyFinalizer]
        private static Exception RestoreRegistry(Exception __exception, Dictionary<string, CosmeticInstance> __state)
        {
            if (__state != null) CosmeticRegistry.cosmeticInstances = __state;
            return __exception;
        }

        // The preview model in the in-game window wears only equipped + closeted cosmetics.
        [HarmonyPatch(typeof(CosmeticRegistry), nameof(CosmeticRegistry.UpdateCosmeticsOnDisplayGuy))]
        [HarmonyPrefix]
        private static void SwapSelection(out List<string> __state)
        {
            __state = null;
            if (!FilterUi) return;
            __state = CosmeticRegistry.locallySelectedCosmetics;
            CosmeticRegistry.locallySelectedCosmetics = Closet.FilterOwned(__state);
        }

        [HarmonyPatch(typeof(CosmeticRegistry), nameof(CosmeticRegistry.UpdateCosmeticsOnDisplayGuy))]
        [HarmonyFinalizer]
        private static Exception RestoreSelection(Exception __exception, List<string> __state)
        {
            if (__state != null) CosmeticRegistry.locallySelectedCosmetics = __state;
            return __exception;
        }

        /// <summary>Rebuild the in-game window and preview after the closet changes.</summary>
        public static void RefreshInGameMenu()
        {
            if (!CosmeticRegistry.menuIsInGame || CosmeticRegistry.cosmeticGUIGlobalScale == null) return;
            try
            {
                CosmeticRegistry.PopulateCosmetics();
                // displayGuyCosmeticApplication is internal in MoreCompany.
                var displayGuy = AccessTools.Field(typeof(CosmeticRegistry), "displayGuyCosmeticApplication")?.GetValue(null) as Component;
                if (displayGuy != null) CosmeticRegistry.UpdateCosmeticsOnDisplayGuy(true);
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Couldn't refresh the cosmetics window: {e.Message}"); }
        }
    }
}
