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
        private ScanNodeProperties scanNode;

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
        }

        // ---------- the cosmetic drawn as the item ----------

        private void BuildVisual()
        {
            if (visual != null) { Destroy(visual); visual = null; }
            SetBaseHidden(false); // the recolored present shows until (and unless) the cosmetic is drawn

            if (!Plugin.ShowCosmeticOnItem.Value) return;
            LazyLoad(CosmeticId);
            if (!CosmeticRegistry.cosmeticInstances.TryGetValue(CosmeticId, out var instance) || instance == null) return;

            try
            {
                visual = Instantiate(instance.gameObject, transform, false);
                visual.name = "CAS_Visual_" + CosmeticId;
                // Strip everything but looks.
                foreach (var c in visual.GetComponentsInChildren<CosmeticInstance>(true)) Destroy(c);
                foreach (var c in visual.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var c in visual.GetComponentsInChildren<Rigidbody>(true)) Destroy(c);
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
                if (largest < 0.0001f) { Destroy(visual); visual = null; return; }
                visual.transform.localScale *= Plugin.ItemVisualSize.Value / largest;
                b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                visual.transform.position += transform.position - b.center;

                SetBaseHidden(true);
            }
            catch (System.Exception e)
            {
                // Some cosmetics may not survive being copied off a player. Keep the present.
                Plugin.Log.LogWarning($"Couldn't draw {CosmeticId} as an item ({e.GetType().Name}); showing the present.");
                if (visual != null) Destroy(visual);
                visual = null;
                SetBaseHidden(false);
            }
        }

        // Lazy Cosmetics (9_7_8.LazyCosmetics) registers an empty stand-in until MoreCompany's ApplyCosmetic asks for the
        // cosmetic; copying the stand-in draws nothing. Ask it to load the real model first, through the same call its
        // ApplyCosmetic hook makes. Without Lazy Cosmetics this does nothing.
        private static System.Reflection.MethodInfo lazyEnsure;
        private static bool lazyLooked;
        private static void LazyLoad(string id)
        {
            if (!lazyLooked)
            {
                lazyLooked = true;
                lazyEnsure = System.Type.GetType("LazyCosmetics.Lazy, LazyCosmetics")?.GetMethod("EnsureLoaded",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                    null, new[] { typeof(string) }, null);
                if (lazyEnsure != null) Plugin.Log.LogInfo("Lazy Cosmetics found; pieces load their cosmetic's model on first show.");
            }
            if (lazyEnsure == null) return;
            try { lazyEnsure.Invoke(null, new object[] { id }); }
            catch (System.Exception e) { Plugin.Log.LogWarning($"Lazy Cosmetics couldn't load {id}: {e.GetBaseException().Message}"); }
        }

        /// <summary>forceRenderingOff survives the game's own renderer.enabled toggling.</summary>
        private void SetBaseHidden(bool hidden)
        {
            foreach (var r in baseRenderers) if (r != null) r.forceRenderingOff = hidden;
        }

        private static void SetLayerRecursive(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            for (int i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i), layer);
        }
    }
}
