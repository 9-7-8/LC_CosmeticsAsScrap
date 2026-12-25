using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// The closet: cosmetics this save owns. The host loads and saves it; clients hold a copy the host sends.
    /// Nothing here ever removes an entry except a new save or firing with KeepClosetWhenFired off.
    /// </summary>
    internal static class Closet
    {
        private const string SaveKey = "CAS_Closet";
        private const string ChallengeSaveFile = "LCChallengeFile"; // the game's weekly challenge save: no closet is kept for it

        private static readonly HashSet<string> owned = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Set when loading failed, so a broken read never overwrites the real save.</summary>
        private static bool saveDisabled;

        /// <summary>True once the host has loaded it, or a client has received it.</summary>
        public static bool Ready { get; private set; }

        /// <summary>Host's UnlockEverything setting, mirrored to clients.</summary>
        public static bool Everything { get; private set; }

        public static int Count => owned.Count;
        public static IEnumerable<string> All => owned;

        public static event Action Changed;

        /// <summary>Only matters in a lobby. Outside one (main menu) everything counts as owned.</summary>
        public static bool InLobby => StartOfRound.Instance != null && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        public static bool IsOwned(string id)
        {
            if (!InLobby) return true;
            if (!Ready) return false;          // hide until the closet arrives, so nothing flickers on and off
            return Everything || owned.Contains(id);
        }

        public static List<string> FilterOwned(IEnumerable<string> ids) => ids.Where(IsOwned).ToList();

        // ---------- host ----------

        private static string SaveFile => GameNetworkManager.Instance?.currentSaveFileName;
        private static bool IsChallenge =>
            SaveFile == ChallengeSaveFile || (StartOfRound.Instance != null && StartOfRound.Instance.isChallengeFile);

        public static void HostLoad()
        {
            owned.Clear();
            saveDisabled = false;
            Everything = Plugin.UnlockEverything.Value;
            string file = SaveFile;
            try
            {
                if (!IsChallenge && file != null && ES3.KeyExists(SaveKey, file))
                {
                    foreach (var id in ES3.Load<string[]>(SaveKey, file, new string[0])) owned.Add(id);
                    Plugin.Log.LogInfo($"Closet loaded: {owned.Count} cosmetics from {file}");
                }
                else
                {
                    foreach (var id in Names.SplitList(Plugin.StarterCosmetics.Value)) owned.Add(id);
                    Plugin.Log.LogInfo($"New closet for {file} with {owned.Count} starter cosmetics");
                    HostSave();
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Couldn't load the closet from {file}; starting empty and not saving over it this session. {e}");
                saveDisabled = true;
            }
            Ready = true;
            Changed?.Invoke();
        }

        public static void HostSave()
        {
            if (saveDisabled || Everything || IsChallenge || SaveFile == null) return;
            try { ES3.Save(SaveKey, owned.ToArray(), SaveFile); }
            catch (Exception e) { Plugin.Log.LogError($"Couldn't save the closet: {e}"); }
        }

        /// <summary>Returns false if it was already owned.</summary>
        public static bool HostAdd(string id)
        {
            if (!owned.Add(id)) return false;
            HostSave();
            Changed?.Invoke();
            return true;
        }

        /// <summary>After firing. Re-saves (the game resets its own keys) or clears, per config.</summary>
        public static void HostAfterFired()
        {
            if (!Plugin.KeepClosetWhenFired.Value)
            {
                owned.Clear();
                foreach (var id in Names.SplitList(Plugin.StarterCosmetics.Value)) owned.Add(id);
                Changed?.Invoke();
            }
            HostSave();
        }

        // ---------- client ----------

        public static void SetFromHost(IEnumerable<string> ids, bool everything)
        {
            owned.Clear();
            foreach (var id in ids) if (id.Length > 0) owned.Add(id);
            Everything = everything;
            Ready = true;
            Changed?.Invoke();
        }

        public static void AddFromHost(string id)
        {
            if (owned.Add(id)) Changed?.Invoke();
        }

        public static void Reset()
        {
            owned.Clear();
            Ready = false;
            Everything = false;
        }

        /// <summary>True when every cosmetic that can roll is already owned.</summary>
        public static bool AllEligibleOwned() => Everything || Roller.EligiblePool().All(owned.Contains);
    }
}
