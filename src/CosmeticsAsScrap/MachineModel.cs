using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// The re-roll machine's look: "Gachapon Machine" by Stephanie V (@Booftus), CC BY 4.0
    /// (https://sketchfab.com/3d-models/gachapon-machine-ba7dd992be614b3185d24177dde6a127), recoloured.
    /// The embedded bundle holds meshes only. Each part is named "name|i,j,..." with one palette index per material slot;
    /// each slot gets a copy of a game material (HDRP Lit) in that palette colour, with its texture taken off.
    /// </summary>
    internal static class MachineModel
    {
        // Same order as the bundle builder: grey, dark grey, dull orange, dull red (the ship's paint and warning colours).
        private static readonly Color[] Palette =
        {
            new Color(0.42f, 0.42f, 0.40f),
            new Color(0.16f, 0.16f, 0.15f),
            new Color(0.62f, 0.33f, 0.12f),
            new Color(0.45f, 0.13f, 0.11f),
        };

        private const string BundleResource = "CosmeticsAsScrap.cas_machine", PrefabName = "CAS_GachaponMachine";
        private static readonly string[] TextureSlots = { "_BaseColorMap", "_MainTex", "_MaskMap", "_NormalMap", "_EmissiveColorMap" };
        private const float PaintSmoothness = 0.35f, PaintMetallic = 0.2f; // dull painted metal

        private static GameObject prefab;
        private static bool tried;
        private static Material[] mats;

        private static GameObject Load()
        {
            if (tried) return prefab;
            tried = true;
            try
            {
                using (var s = typeof(MachineModel).Assembly.GetManifestResourceStream(BundleResource))
                {
                    if (s == null) { Plugin.Log.LogWarning("Re-roll machine model missing from the DLL; using a box."); return null; }
                    var bytes = new byte[s.Length];
                    s.Read(bytes, 0, bytes.Length);
                    var bundle = AssetBundle.LoadFromMemory(bytes);
                    prefab = bundle != null ? bundle.LoadAsset<GameObject>(PrefabName) : null;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Re-roll machine model didn't load; using a box. " + e.Message); }
            return prefab;
        }

        /// <summary>Puts the machine's model under root, standing on the floor. False if the model can't be used.</summary>
        public static bool Place(Transform root, Material basis)
        {
            if (basis == null || Load() == null) return false;
            if (mats == null)
            {
                mats = new Material[Palette.Length];
                for (int i = 0; i < Palette.Length; i++)
                {
                    var m = new Material(basis) { name = "CAS machine paint " + i };
                    foreach (var tex in TextureSlots)
                        if (m.HasProperty(tex)) m.SetTexture(tex, null);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Palette[i]);
                    if (m.HasProperty("_Color")) m.SetColor("_Color", Palette[i]);
                    if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", PaintSmoothness);
                    if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", PaintMetallic);
                    mats[i] = m;
                }
            }

            var model = UnityEngine.Object.Instantiate(prefab, root, false);
            model.name = "Body";
            var bounds = new Bounds();
            bool first = true;
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                int bar = r.name.LastIndexOf('|');
                var slots = new List<Material>();
                if (bar >= 0)
                    foreach (var part in r.name.Substring(bar + 1).Split(','))
                        slots.Add(mats[int.TryParse(part, out int k) && k >= 0 && k < mats.Length ? k : 0]);
                while (slots.Count < r.sharedMaterials.Length) slots.Add(mats[0]);
                r.sharedMaterials = slots.ToArray();
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                var toModel = model.transform.worldToLocalMatrix * r.transform.localToWorldMatrix; // box in the model's own axes
                for (int c = 0; c < 8; c++)
                {
                    var p = toModel.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)));
                    if (first) { bounds = new Bounds(p, Vector3.zero); first = false; } else bounds.Encapsulate(p);
                }
            }

            // One solid box around it so players and items don't walk through.
            var col = model.AddComponent<BoxCollider>();
            col.center = bounds.center;
            col.size = bounds.size;
            return true;
        }
    }
}
