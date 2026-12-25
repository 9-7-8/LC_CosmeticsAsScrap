using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace CosmeticsAsScrap
{
    /// <summary>Auto: allow adding anywhere in the ship only when no suit hanger can be used (a mod hid or replaced the rack).</summary>
    public enum AddAnywhereMode { Auto, On, Off }

    /// <summary>MoreCompany cosmetics become scrap: pieces spawn on moons, are added to a closet kept with the save at
    /// the suit rack, and only closeted cosmetics show while in a lobby. Settings are bound here; the work is in the
    /// other classes.</summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(MoreCompanyGuid, BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(LethalLibGuid, BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency(CompanyRnDMove.Guid, BepInDependency.DependencyFlags.SoftDependency)] // lets players move the machine with B
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "9_7_8.CosmeticsAsScrap";
        public const string Name = "Cosmetics As Scrap";
        public const string Version = "0.1.9";
        private const string MoreCompanyGuid = "me.swipez.melonloader.morecompany";
        private const string LethalLibGuid = "evaisa.lethallib";

        /// <summary>Bump when the CAS_ messages change shape.</summary>
        public const byte Protocol = 3;

        internal static ManualLogSource Log;

        // Spawning (host)
        internal static ConfigEntry<float> TargetPerMoon;
        internal static ConfigEntry<int> MinPerMoon;
        internal static ConfigEntry<int> ValuePerMoon;
        internal static ConfigEntry<float> ValueSpread;
        internal static ConfigEntry<float> WeightPounds;
        internal static ConfigEntry<bool> StopSpawningWhenAllOwned;
        internal static ConfigEntry<string> BaseItem;
        // Rolling (host)
        internal static ConfigEntry<string> Blacklist;
        internal static ConfigEntry<bool> AvoidDuplicatesInCirculation;
        // Closet (host)
        internal static ConfigEntry<bool> KeepClosetWhenFired;
        internal static ConfigEntry<string> StarterCosmetics;
        internal static ConfigEntry<AddAnywhereMode> AddAnywhereInShip;
        internal static ConfigEntry<bool> UnlockEverything;
        // Re-roll machine (host, except the placement, which every player should match)
        internal static ConfigEntry<bool> EnableReroll;
        internal static ConfigEntry<int> RerollFee;
        internal static ConfigEntry<float> MachineGap;
        internal static ConfigEntry<float> MachineReach;
        // Client
        internal static ConfigEntry<bool> ShowCosmeticOnItem;
        internal static ConfigEntry<float> ItemVisualSize;
        internal static ConfigEntry<string> PresentColor;

        private void Awake()
        {
            Log = Logger;

            TargetPerMoon = Config.Bind("Spawning", "TargetPerMoon", 1.5f,
                "Average number of Cosmetic pieces per moon. CAS works out the item's rarity on each moon from the other scrap there, so this holds on modded moons too.");
            MinPerMoon = Config.Bind("Spawning", "MinPerMoon", 1,
                "If fewer pieces than this spawned on a moon, CAS places more at free scrap spots. 0 turns this off.");
            ValuePerMoon = Config.Bind("Spawning", "ValuePerMoon", 60,
                "Average total value of all Cosmetic pieces on one moon, in in-game credits. Each piece is worth about ValuePerMoon / TargetPerMoon, so more pieces means each one is worth less. Which cosmetic it is never changes its value.");
            ValueSpread = Config.Bind("Spawning", "ValueSpread", 0.25f, "How far one piece's value can sit from the average (0.25 = 25% either way).");
            WeightPounds = Config.Bind("Spawning", "WeightPounds", 4f, "Carry weight in pounds.");
            StopSpawningWhenAllOwned = Config.Bind("Spawning", "StopSpawningWhenAllOwned", true,
                "Stop Cosmetic pieces from spawning once this save's closet holds every cosmetic that can roll.");
            BaseItem = Config.Bind("Spawning", "BaseItem", "Gift",
                "Vanilla one-handed scrap whose prefab the Cosmetic item copies. Its model is the recolored fallback look. Needs a restart.");

            Blacklist = Config.Bind("Rolling", "Blacklist", "", "Comma-separated cosmetic IDs that never roll. A trailing * matches a prefix.");
            AvoidDuplicatesInCirculation = Config.Bind("Rolling", "AvoidDuplicatesInCirculation", true,
                "Don't roll a cosmetic that another Cosmetic piece in the world already rolled.");

            KeepClosetWhenFired = Config.Bind("Closet", "KeepClosetWhenFired", true, "Keep the closet when the crew is fired (game over).");
            StarterCosmetics = Config.Bind("Closet", "StarterCosmetics", "", "Comma-separated cosmetic IDs every new save starts with.");
            AddAnywhereInShip = Config.Bind("Closet", "AddAnywhereInShip", AddAnywhereMode.Auto,
                "Also add a piece by using it (left click) anywhere inside the ship. Auto turns this on only when no suit hanger can be used, for mods that hide or replace the rack.");
            UnlockEverything = Config.Bind("Closet", "UnlockEverything", false, "Debug: treat every cosmetic as owned. Nothing is saved.");

            EnableReroll = Config.Bind("Reroll", "EnableReroll", true,
                "Put a re-roll machine at the Company. Put a Cosmetic piece in, pay the fee, and it becomes a cosmetic that isn't the one you put in and isn't in the closet.");
            RerollFee = Config.Bind("Reroll", "RerollFee", 10, "Credits taken from the crew's balance for each re-roll.");
            MachineGap = Config.Bind("Reroll", "MachineGap", 1.5f, new ConfigDescription(
                "How far past the end of the Company sell counter the re-roll machine stands, in metres, beside the counter on the players' side. It never stands in front of the counter. With Company R&D 0.19.11 or newer, move it with B instead (the host keeps that spot for everyone). Every player should use the same value.",
                new AcceptableValueRange<float>(RerollMachine.MinGap, RerollMachine.MaxGap)));
            MachineReach = Config.Bind("Reroll", "MachineReach", 3f, "How close (metres) a player must stand to the machine for the host to accept a re-roll.");

            ShowCosmeticOnItem = Config.Bind("Client", "ShowCosmeticOnItem", true,
                "Draw the actual cosmetic as the item, on the ground and in hand. Off, or if the cosmetic can't be drawn, it looks like a recolored present.");
            ItemVisualSize = Config.Bind("Client", "ItemVisualSize", 0.4f, "Largest side of the cosmetic drawn as the item, in metres.");
            PresentColor = Config.Bind("Client", "PresentColor", "#7B4FD6", "Color of the fallback present, as #RRGGBB. Needs a restart.");

            Closet.Changed += GamePatches.OnClosetChanged;
            RerollMachine.StartWatcher();
            new Harmony(Guid).PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo($"{Name} {Version} loaded");
#if DEBUG
            Tests.SelfTest.StartIfAsked(); // test code: Debug builds only
            Tests.LanTest.StartIfAsked();  // two-client test (--cas-lan): Debug builds only
#endif
        }
    }
}
