using System.Collections;
using System.Collections.Generic;
using MoreCompany.Cosmetics;
using UnityEngine;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// The one "Cosmetic" scrap item. The host picks its cosmetic one frame after it spawns
    /// (or restores it from the ship save) and tells everyone. It scans as "Cosmetic" whatever it rolled.
    /// It looks like the cosmetic it rolled; if that can't be drawn, it keeps the recolored present it was copied from.
    /// Game members used here are the usual GrabbableObject/PhysicsProp API; they are GUESSES for v81
    /// until checked against the decompiled DLL (see BUILD-AND-TEST.md).
    /// </summary>
    public class CosmeticScrap : PhysicsProp
    {
        public const string ScanName = "Cosmetic";

        public string CosmeticId { get; private set; }
        public bool IsSpare { get; private set; }
        public bool Resolved => !string.IsNullOrEmpty(CosmeticId);

        /// <summary>Value set by the host for a piece CAS placed itself (the game's own value sync had already run). -1 = untouched.</summary>
        internal int HostSetValue = -1;

        private bool restoredFromSave;
        private GameObject visual;
        private readonly List<Renderer> baseRenderers = new List<Renderer>();
        /// <summary>0.1.5: the present's meshes, kept while the cosmetic is drawn (null: not hidden).</summary>
        private Dictionary<Component, Mesh> hiddenMeshes;
        private ScanNodeProperties scanNode;
        /// <summary>0.1.7: this piece's inventory slot picture (null: the present's, from the shared Item).</summary>
        private Sprite slotIcon;
        private Coroutine iconJob;

        /// <summary>The prefab is a LethalLib clone (PrefabUtils.ClonePrefab), which marks it HideAndDontSave. Netcode instantiates a
        /// guest's copies straight from that prefab and the flag stays on them (2026-12-13 LAN run: on the guest both pieces had
        /// HideAndDontSave, and FindObjectsOfType found none). Such objects are skipped by FindObjectsOfType, so other mods
        /// (scanners, sell-all, Ship Inventory, loot counters) and our own late-join id request missed pieces on guests. Every
        /// spawned copy, on every side, is made a normal scene object again; the prefab itself is never spawned, so it keeps its flags.</summary>
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            ClearHideFlags(gameObject);
        }

        internal static void ClearHideFlags(GameObject go)
        {
            if (go == null) return;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t.gameObject.hideFlags != HideFlags.None) t.gameObject.hideFlags = HideFlags.None;
        }

        public override void Start()
        {
            base.Start();
            scanNode = GetComponentInChildren<ScanNodeProperties>(true);
            foreach (var r in GetComponentsInChildren<Renderer>(true)) baseRenderers.Add(r);
            if (scanNode != null) scanNode.headerText = ScanName;

            if (Net.IsHost)
                StartCoroutine(ResolveNextFrame());
            else if (!Resolved)
                Net.RequestItemId(NetworkObjectId);
        }

        private IEnumerator ResolveNextFrame()
        {
            yield return null; // let LoadItemSaveData run first for pieces restored from the ship
            if (restoredFromSave || Resolved) yield break;
            HostResolve();
        }

        internal void HostResolve()
        {
            string id = Roller.Roll(this, out bool spare);
            if (id == null)
            {
                Plugin.Log.LogWarning("No MoreCompany cosmetics are registered; this piece stays plain scrap.");
                return;
            }
            Apply(id, spare);
            Net.BroadcastItemId(this);
        }

        /// <summary>Runs on every machine when the cosmetic is known.</summary>
        internal void Apply(string id, bool spare)
        {
            CosmeticId = id;
            IsSpare = spare || (Closet.Ready && Closet.IsOwned(id));
            BuildVisual();
        }

        internal void RefreshSpare()
        {
            if (Resolved && !IsSpare && Closet.IsOwned(CosmeticId)) IsSpare = true;
        }

        /// <summary>Client side of the host's value for a piece CAS placed itself.</summary>
        internal void ApplyHostValue(int value)
        {
            if (value < 0 || HostSetValue == value) return;
            HostSetValue = value;
            SetScrapValue(value); // GUESS (v81 name); also updates the scan node's value line
            if (scanNode != null) scanNode.headerText = ScanName;
        }

        // ---------- ship save: keep the cosmetic in the game's one-int item slot ----------

        public override int GetItemDataToSave()
        {
            base.GetItemDataToSave();
            return Resolved ? Names.Hash(CosmeticId) : 0;
        }

        public override void LoadItemSaveData(int saveData)
        {
            base.LoadItemSaveData(saveData);
            if (!Net.IsHost) return;
            restoredFromSave = true;
            string id = saveData == 0 ? null : Names.FromHash(saveData);
            if (id == null)
            {
                Plugin.Log.LogInfo("A saved Cosmetic piece's cosmetic is no longer installed; rolling a new one.");
                HostResolve();
                return;
            }
            Apply(id, false);
            Net.BroadcastItemId(this);
        }

        // ---------- using it ----------

        public override void ItemActivate(bool used, bool buttonDown = true)
        {
            base.ItemActivate(used, buttonDown);
            if (!buttonDown || playerHeldBy == null || !IsOwner) return;
            if (!GamePatches.AddAnywhereActive()) return;
            if (!playerHeldBy.isInHangarShipRoom) return;
            Net.RequestAdd(this, viaRack: false);
        }

        public override void LateUpdate()
        {
            base.LateUpdate();
            // The game toggles MeshRenderers when pocketing; cosmetics may use SkinnedMeshRenderers, so follow it here.
            if (visual != null && visual.activeSelf == isPocketed) visual.SetActive(!isPocketed);
            SyncSlotIcon();
        }

        // ---------- the inventory slot picture (0.1.7) ----------

        /// <summary>Drawn a frame after the cosmetic, once the stripped parts of the copy are really gone.</summary>
        private void QueueSlotIcon()
        {
            if (iconJob != null) StopCoroutine(iconJob);
            iconJob = StartCoroutine(MakeSlotIcon(CosmeticId));
        }

        private IEnumerator MakeSlotIcon(string id)
        {
            yield return null;
            iconJob = null;
            if (id != CosmeticId || visual == null) yield break;
            slotIcon = SlotIcon.For(id, visual);
        }

        /// <summary>The game puts itemProperties.itemIcon (the shared present picture) in the slot whenever the piece is picked
        /// up or switched to; for the local holder, the slot holding this piece shows its own picture instead. Only the local
        /// player's HUD is touched, so each player's game does this for itself.</summary>
        private void SyncSlotIcon()
        {
            var holder = playerHeldBy;
            if (holder == null || GameNetworkManager.Instance == null || holder != GameNetworkManager.Instance.localPlayerController) return;
            var hud = HUDManager.Instance;
            if (hud == null) return;
            var want = slotIcon != null ? slotIcon : itemProperties != null ? itemProperties.itemIcon : null;
            if (want == null) return;
            var slots = holder.ItemSlots;
            if (slots != null && hud.itemSlotIcons != null)
                for (int i = 0; i < slots.Length && i < hud.itemSlotIcons.Length; i++)
                    if (slots[i] == this && hud.itemSlotIcons[i] != null && hud.itemSlotIcons[i].sprite != want) hud.itemSlotIcons[i].sprite = want;
            if (holder.ItemOnlySlot == this && hud.itemOnlySlotIcon != null && hud.itemOnlySlotIcon.sprite != want) hud.itemOnlySlotIcon.sprite = want;
        }

        // ---------- the cosmetic drawn as the item ----------

        private void BuildVisual()
        {
            if (visual != null) { Destroy(visual); visual = null; }
            slotIcon = null; // back to the present's picture until the new cosmetic's is made
            SetBaseHidden(false); // the recolored present shows until (and unless) the cosmetic is drawn

            if (!Plugin.ShowCosmeticOnItem.Value) { CullFactoryRefresh(); return; }
            LazyLoad(CosmeticId);
            if (!CosmeticRegistry.cosmeticInstances.TryGetValue(CosmeticId, out var instance) || instance == null)
            {
                Plugin.Log.LogWarning($"{CosmeticId} isn't a cosmetic MoreCompany knows on this game; showing the present.");
                CullFactoryRefresh();
                return;
            }

            try
            {
                visual = Instantiate(instance.gameObject, transform, false);
                visual.name = "CAS_Visual_" + CosmeticId;
                // Strip everything but looks.
                foreach (var c in visual.GetComponentsInChildren<CosmeticInstance>(true)) Destroy(c);
                foreach (var c in visual.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var c in visual.GetComponentsInChildren<Rigidbody>(true)) Destroy(c);
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = false; // a culled original's flag isn't the copy's
                SetLayerRecursive(visual.transform, gameObject.layer);
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.SetActive(true);

                // Scale so the largest side is ItemVisualSize, then centre it on the item.
                var renderers = visual.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) { Plugin.Log.LogWarning($"{CosmeticId} has no model to draw; showing the present."); Destroy(visual); visual = null; return; }
                Bounds b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                float largest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (largest < 0.0001f) { Plugin.Log.LogWarning($"{CosmeticId}'s model has no size; showing the present."); Destroy(visual); visual = null; CullFactoryRefresh(); return; }
                visual.transform.localScale *= Plugin.ItemVisualSize.Value / largest;
                b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                visual.transform.position += transform.position - b.center;

                SetBaseHidden(true);
                CullFactoryRefresh();
                QueueSlotIcon();
            }
            catch (System.Exception e)
            {
                // Some cosmetics may not survive being copied off a player. Keep the present.
                Plugin.Log.LogWarning($"Couldn't draw {CosmeticId} as an item ({e.GetType().Name}); showing the present.");
                if (visual != null) Destroy(visual);
                visual = null;
                SetBaseHidden(false);
                CullFactoryRefresh();
            }
        }

        // Lazy Cosmetics (nine78.lazycosmetics) registers an empty stand-in until MoreCompany's ApplyCosmetic asks for the
        // cosmetic; copying the stand-in draws nothing. Ask it to load the real model first through its public
        // Api.EnsureLoaded(string) (Lazy Cosmetics 0.2.1+). Older versions (0.1.0, 0.2.0) have no Api; for those, fall back
        // to the internal Lazy.EnsureLoaded(string) that their own ApplyCosmetic hook calls. Without Lazy Cosmetics this does nothing.
        private const string LazyGuid = "nine78.lazycosmetics";
        private static System.Func<string, bool> lazyEnsure;
        private static bool lazyLooked;
        private static void LazyLoad(string id)
        {
            if (!lazyLooked)
            {
                lazyLooked = true;
                lazyEnsure = FindLazyEnsure();
            }
            if (lazyEnsure == null) return;
            try { lazyEnsure(id); }
            catch (System.Exception e) { Plugin.Log.LogWarning($"Lazy Cosmetics couldn't load {id}: {e.GetBaseException().Message}"); }
        }

        private static System.Func<string, bool> FindLazyEnsure()
        {
            if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(LazyGuid, out var info)) return null;
            try
            {
                // the type from the plugin's own assembly, not by name across every assembly
                var asm = info.Instance != null ? info.Instance.GetType().Assembly : System.Type.GetType("LazyCosmetics.Lazy, LazyCosmetics")?.Assembly;
                var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public;
                var m = asm?.GetType("LazyCosmetics.Api")?.GetMethod("EnsureLoaded", flags, null, new[] { typeof(string) }, null);
                string how = "its public Api";
                if (m == null)
                {
                    m = asm?.GetType("LazyCosmetics.Lazy")?.GetMethod("EnsureLoaded", flags | System.Reflection.BindingFlags.NonPublic,
                        null, new[] { typeof(string) }, null);
                    how = "the internal call of older versions; update Lazy Cosmetics to 0.2.1 or newer";
                }
                if (m == null || m.ReturnType != typeof(bool))
                {
                    Plugin.Log.LogWarning($"Lazy Cosmetics {info.Metadata.Version} is installed but has no EnsureLoaded; pieces may show the present instead of their cosmetic.");
                    return null;
                }
                Plugin.Log.LogInfo($"Lazy Cosmetics {info.Metadata.Version} found ({how}); pieces load their cosmetic's model on first show.");
                return (System.Func<string, bool>)System.Delegate.CreateDelegate(typeof(System.Func<string, bool>), m);
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't hook up Lazy Cosmetics ({e.GetBaseException().Message}); pieces may show the present instead of their cosmetic.");
                return null;
            }
        }

        /// <summary>0.1.5: the present is hidden by taking its meshes away on this copy (put back for the fallback). Until 0.1.4 it
        /// was hidden with renderer.forceRenderingOff, but CullFactory (fumiko) uses that same flag to cull items: each time it
        /// refreshes an item (it starts, falls, is picked up, shown or hidden) or shows it again, it sets forceRenderingOff = false
        /// on every renderer of the item, so the present came back around the small cosmetic. A renderer with no mesh draws
        /// nothing whatever its flags, and the game's own renderer.enabled toggling (pocketing) doesn't bring it back either.</summary>
        private void SetBaseHidden(bool hidden)
        {
            if (hidden)
            {
                if (hiddenMeshes != null) return;
                hiddenMeshes = new Dictionary<Component, Mesh>();
                foreach (var r in baseRenderers)
                {
                    if (r == null || scanNode != null && r.gameObject == scanNode.gameObject) continue;
                    if (r is SkinnedMeshRenderer s) { hiddenMeshes[s] = s.sharedMesh; s.sharedMesh = null; }
                    else if (r.TryGetComponent<MeshFilter>(out var f)) { hiddenMeshes[f] = f.sharedMesh; f.sharedMesh = null; }
                    else r.forceRenderingOff = true; // not a mesh (none on the present; kept for safety)
                }
            }
            else
            {
                if (hiddenMeshes == null) return;
                foreach (var kv in hiddenMeshes)
                {
                    if (kv.Key is SkinnedMeshRenderer s && s != null) s.sharedMesh = kv.Value;
                    else if (kv.Key is MeshFilter f && f != null) f.sharedMesh = kv.Value;
                }
                hiddenMeshes = null;
            }
        }

        /// <summary>CullFactory keeps a list of each item's renderers, made when the item starts, before the cosmetic is drawn:
        /// it's told the item changed (its public DynamicObjectsAPI), so it lists the cosmetic's renderers and the item's size
        /// again. Without CullFactory this does nothing.</summary>
        private static System.Action<GrabbableObject> cullRefresh;
        private static bool cullLooked;
        private void CullFactoryRefresh()
        {
            if (!cullLooked)
            {
                cullLooked = true;
                if (BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("com.fumiko.CullFactory", out var info) && info.Instance != null)
                {
                    var m = info.Instance.GetType().Assembly.GetType("CullFactory.Behaviours.API.DynamicObjectsAPI")
                        ?.GetMethod("RefreshGrabbableObjectPosition", new[] { typeof(GrabbableObject) });
                    if (m != null) cullRefresh = (System.Action<GrabbableObject>)System.Delegate.CreateDelegate(typeof(System.Action<GrabbableObject>), m);
                    else Plugin.Log.LogWarning($"CullFactory {info.Metadata.Version} has no DynamicObjectsAPI.RefreshGrabbableObjectPosition; it may cull a piece by the present's size.");
                }
            }
            if (cullRefresh == null) return;
            try { cullRefresh(this); }
            catch (System.Exception e) { Plugin.Log.LogWarning($"CullFactory couldn't refresh a piece: {e.GetBaseException().Message}"); }
        }

        private static void SetLayerRecursive(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i), layer);
        }
    }
}
