using System;
using System.Linq;
using HarmonyLib;
using LethalLib.Modules;
using Unity.Netcode;
using UnityEngine;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// Builds the Cosmetic item at runtime from a vanilla one-handed scrap prefab (the Gift by default), so CAS needs
    /// no Unity asset bundle. The copied model, recolored, is the fallback look when the cosmetic itself can't be drawn.
    /// Runs once, at the main menu, before any lobby starts.
    /// </summary>
    internal static class CosmeticItem
    {
        public static Item Item { get; private set; }
        public static GameObject Prefab { get; private set; }

        public static void CreateOnce()
        {
            if (Item != null) return;
            var nm = NetworkManager.Singleton;
            if (nm == null) { Plugin.Log.LogError("No NetworkManager at the main menu; Cosmetic not registered."); return; }

            GameObject basePrefab = FindBasePrefab(nm, Plugin.BaseItem.Value);
            if (basePrefab == null) { Plugin.Log.LogError("No usable vanilla scrap prefab to copy; Cosmetic not registered."); return; }

            // LethalLib's clone gives a stable GlobalObjectIdHash from our assembly name + prefab name (verified in LethalLib source).
            Prefab = LethalLib.Modules.NetworkPrefabs.CloneNetworkPrefab(basePrefab, "CAS_Cosmetic");
            if (!nm.NetworkConfig.Prefabs.Contains(Prefab)) nm.AddNetworkPrefab(Prefab); // in case LethalLib's own pass already ran

            // Swap the base item's script (GiftBoxItem for the Gift) for ours, keeping what GrabbableObject holds
            // (itemProperties, grab points, scan node links, floor offsets).
            var old = Prefab.GetComponent<GrabbableObject>();
            var neu = Prefab.AddComponent<CosmeticScrap>();
            CopyFields(old, neu);
            UnityEngine.Object.DestroyImmediate(old);

            Tint(Prefab, Plugin.PresentColor.Value);

            var item = ScriptableObject.Instantiate(neu.itemProperties);
            item.name = "CAS_CosmeticItem";
            item.itemName = "Cosmetic";
            item.spawnPrefab = Prefab;
            item.isScrap = true;
            Spawning.ApplyValueRange(item, Spawning.DefaultValueMultiplier); // set again on each moon with the real multiplier
            item.weight = 1f + Plugin.WeightPounds.Value / 105f; // the game shows (weight - 1) * 105 lb
            item.twoHanded = false;
            item.isConductiveMetal = false;
            item.saveItemVariable = true;                       // so GetItemDataToSave keeps the cosmetic in the ship save
            item.toolTips = new[] { "Add to closet : look at the suit rack [E]" };
            neu.itemProperties = item;
            Item = item;

            // Rarity 1 is a placeholder: Spawning sets the real rarity on each moon from TargetPerMoon.
            Items.RegisterScrap(item, 1, Levels.LevelTypes.All); // verified signature in LethalLib source
            Plugin.Log.LogInfo($"Registered Cosmetic (copied from {basePrefab.name}) on every moon, about {Plugin.TargetPerMoon.Value} per moon");
        }

        /// <summary>Wanted item by name first; otherwise any one-handed scrap, preferring a plain PhysicsProp.</summary>
        private static GameObject FindBasePrefab(NetworkManager nm, string wanted)
        {
            GameObject plain = null, any = null;
            foreach (var np in nm.NetworkConfig.Prefabs.Prefabs)
            {
                var go = np?.Prefab;
                if (go == null) continue;
                var prop = go.GetComponent<GrabbableObject>();
                if (prop == null || prop.itemProperties == null) continue;
                if (!prop.itemProperties.isScrap || prop.itemProperties.twoHanded) continue;
                if (string.Equals(prop.itemProperties.itemName, wanted, StringComparison.OrdinalIgnoreCase)) return go;
                if (plain == null && prop.GetType() == typeof(PhysicsProp)) plain = go;
                if (any == null) any = go;
            }
            var fallback = plain ?? any;
            if (fallback != null) Plugin.Log.LogWarning($"BaseItem \"{wanted}\" not found; using {fallback.name}");
            return fallback;
        }

        /// <summary>Copies every instance field GrabbableObject declares (and PhysicsProp's, if the base was one).</summary>
        private static void CopyFields(GrabbableObject from, GrabbableObject to)
        {
            var types = from is PhysicsProp ? new[] { typeof(GrabbableObject), typeof(PhysicsProp) } : new[] { typeof(GrabbableObject) };
            foreach (var t in types)
                foreach (var f in AccessTools.GetDeclaredFields(t).Where(f => !f.IsStatic && !f.IsLiteral && !f.IsInitOnly))
                    f.SetValue(to, f.GetValue(from));
        }

        /// <summary>Recolors the copied model so it doesn't pass for the vanilla item. HDRP Lit uses _BaseColor.</summary>
        private static void Tint(GameObject prefab, string hex)
        {
            if (!ColorUtility.TryParseHtmlString(hex, out Color color))
            {
                Plugin.Log.LogWarning($"PresentColor \"{hex}\" isn't a #RRGGBB color; keeping the base colors.");
                return;
            }
            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    var m = new Material(mats[i]) { name = mats[i].name + " (CAS)" };
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", color);
                    mats[i] = m;
                }
                r.sharedMaterials = mats; // only this clone's renderers change; the vanilla prefab keeps its own
            }
        }
    }
}
