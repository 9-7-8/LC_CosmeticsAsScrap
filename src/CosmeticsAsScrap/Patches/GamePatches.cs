using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// Patches on the game itself.
    /// </summary>
    [HarmonyPatch]
    internal static class GamePatches
    {
        // ---------- lifecycle ----------

        // The main menu: the network prefab list exists, and no lobby has started, so the item can still be registered.
        [HarmonyPatch(typeof(GameNetworkManager), "Start")]
        [HarmonyPostfix]
        private static void CreateItem() => CosmeticItem.CreateOnce();

        [HarmonyPatch(typeof(PlayerControllerB), "ConnectClientToPlayerObject")] // same hook MoreCompany registers its messages in
        [HarmonyPostfix]
        private static void RegisterMessages() => Net.Register();

        [HarmonyPatch(typeof(GameNetworkManager), "SetInstanceValuesBackToDefault")] // same hook MoreCompany unregisters in
        [HarmonyPostfix]
        private static void UnregisterMessages() => Net.Unregister();

        // A lobby's ship has just loaded: the save file is known, so the host can read the closet.
        [HarmonyPatch(typeof(StartOfRound), "Start")]
        [HarmonyPostfix]
        private static void LoadCloset()
        {
            if (Net.IsHost) Closet.HostLoad();
        }

        // Called on every machine when the crew is fired.
        [HarmonyPatch(typeof(StartOfRound), "ResetShip")]
        [HarmonyPostfix]
        private static void AfterFired()
        {
            if (!Net.IsHost) return;
            Closet.HostAfterFired();
            Net.BroadcastCloset();
        }

        // ---------- spawning: rarity per moon, value from frequency, top-up to MinPerMoon ----------

        // Before the game picks scrap: give the Cosmetic item its rarity and value for this moon.
        [HarmonyPatch(typeof(RoundManager), "SpawnScrapInLevel")]
        [HarmonyPrefix]
        private static void BeforeScrap(RoundManager __instance) => Spawning.Before(__instance);

        // After the game placed its scrap: count the pieces and place more up to MinPerMoon.
        [HarmonyPatch(typeof(RoundManager), "SpawnScrapInLevel")]
        [HarmonyPostfix]
        private static void AfterScrap(RoundManager __instance) => Spawning.After(__instance);

        // Whether or not spawning threw: the moon's scrap table goes back to what it was.
        [HarmonyPatch(typeof(RoundManager), "SpawnScrapInLevel")]
        [HarmonyFinalizer]
        private static System.Exception RestoreScrapTable(System.Exception __exception)
        {
            Spawning.Restore();
            return __exception;
        }

        // ---------- the suit rack ----------
        // CAS adds, moves, hides and removes no suits, and never patches PositionSuitsOnRack or SwitchSuitToThis,
        // so More Suits (which adds real hangers and repositions them) and TooManySuits (which pages real hangers by
        // switching their InteractTrigger off) work as they do without CAS. While a player holds a Cosmetic piece,
        // CAS takes over pressing E on any hanger that the game still lets them use.

        private static CosmeticScrap HeldCosmetic(PlayerControllerB p) => p?.currentlyHeldObjectServer as CosmeticScrap;

        private static bool IsSuit(InteractTrigger t) =>
            t != null && (t.GetComponent<UnlockableSuit>() != null || t.GetComponentInParent<UnlockableSuit>() != null);

        /// <summary>True when at least one suit hanger in the ship can be pressed (TooManySuits' current page counts).</summary>
        internal static bool RackUsable()
        {
            foreach (var suit in Object.FindObjectsOfType<UnlockableSuit>())
            {
                if (suit == null || !suit.isActiveAndEnabled) continue;
                var t = suit.GetComponent<InteractTrigger>() ?? suit.GetComponentInChildren<InteractTrigger>();
                if (t != null && t.enabled && t.interactable) return true;
            }
            return false;
        }

        internal static bool AddAnywhereActive()
        {
            switch (Plugin.AddAnywhereInShip.Value)
            {
                case AddAnywhereMode.On: return true;
                case AddAnywhereMode.Off: return false;
                default: return !RackUsable();
            }
        }

        // Runs every frame for the local player; swap "Change: suit" for the closet prompt while holding a piece.
        [HarmonyPatch(typeof(PlayerControllerB), "SetHoverTipAndCurrentInteractTrigger")]
        [HarmonyPostfix]
        private static void RackHoverTip(PlayerControllerB __instance)
        {
            if (!__instance.IsOwner || __instance.cursorTip == null) return;
            var piece = HeldCosmetic(__instance);
            if (piece == null || !IsSuit(__instance.hoveringOverTrigger)) return;
            __instance.cursorTip.text = !piece.Resolved ? "Cosmetic isn't sorted yet"
                : piece.IsSpare ? "Already in the closet"
                : "Add cosmetic to closet : [E]";
        }

        // Pressing E on a hanger while holding a piece adds it instead of changing suits. Stopping the trigger itself
        // (rather than SwitchSuitToThis) means suit-saving or suit-sync mods that patch SwitchSuitToThis never see a
        // suit change that didn't happen.
        [HarmonyPatch(typeof(InteractTrigger), "Interact")]
        [HarmonyPrefix]
        private static bool RackInteract(InteractTrigger __instance, Transform playerTransform)
        {
            if (playerTransform == null || !IsSuit(__instance)) return true;
            var local = StartOfRound.Instance?.localPlayerController;
            var p = playerTransform.GetComponent<PlayerControllerB>() ?? playerTransform.GetComponentInParent<PlayerControllerB>();
            if (p == null || p != local) return true;
            var piece = HeldCosmetic(p);
            if (piece == null) return true;
            Net.RequestAdd(piece, viaRack: true);
            return false;
        }

        // ---------- closet changes ----------

        internal static void OnClosetChanged()
        {
            foreach (var c in Object.FindObjectsOfType<CosmeticScrap>()) c.RefreshSpare();
            MoreCompanyPatches.ReapplyAll();
            MoreCompanyPatches.RefreshInGameMenu();
        }
    }
}
