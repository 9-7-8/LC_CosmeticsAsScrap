using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// The inventory slot picture of a piece. MoreCompany cosmetics come with no icon, so each game draws each cosmetic
    /// once, off screen, into a small picture and keeps it for the rest of the session (one per cosmetic id). Every player
    /// makes their own; nothing goes over the network.
    /// The picture is drawn flat (each material's own color and texture, no lights, no exposure, no post-processing), so it
    /// looks the same on every moon, in the facility or outside. Transparency comes from drawing it twice, on black and on
    /// white: the game's color buffer may have no alpha channel.
    /// The shared Cosmetic Item is never changed: the game saves ship items by matching itemProperties against its item list,
    /// so a per-piece Item copy would drop pieces from the ship save. The piece puts its picture in the holder's HUD slot itself.
    /// </summary>
    internal static class SlotIcon
    {
        private const int Size = 128;
        /// <summary>A model smaller than this (metres) can't be framed or scaled.</summary>
        internal const float TooSmall = 0.0001f;
        private const int MinAlpha = 8; // fainter pixels are left see-through: they are noise from the two-pass difference
        private static readonly Vector3 Stage = new Vector3(0f, -4000f, 0f); // far below every map; drawn and removed in one call
        private static readonly Dictionary<string, Sprite> made = new Dictionary<string, Sprite>();
        private static readonly HashSet<string> failed = new HashSet<string>();
        private static Shader unlit;
        private static bool unlitLooked;

        /// <summary>The picture for this cosmetic, drawn from the piece's own copy of it the first time. Null: no picture
        /// (the slot keeps the present's).</summary>
        internal static Sprite For(string id, GameObject model)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (made.TryGetValue(id, out var s) && s != null) return s;
            if (failed.Contains(id) || model == null) return null;

            var watch = System.Diagnostics.Stopwatch.StartNew();
            Sprite sprite = null;
            try { sprite = Draw(id, model); }
            catch (System.Exception e) { Plugin.Log.LogWarning($"Couldn't draw {id}'s slot icon ({e.GetType().Name}: {e.Message}); the slot shows the present."); }
            watch.Stop();
            if (sprite == null) { failed.Add(id); return null; }
            made[id] = sprite;
            Plugin.Log.LogInfo($"Cosmetics As Scrap: made {id}'s slot icon ({watch.ElapsedMilliseconds} ms)");
            return sprite;
        }

        private static Sprite Draw(string id, GameObject model)
        {
            GameObject copy = null, camGo = null;
            RenderTexture rt = null, oldActive = RenderTexture.active;
            var temps = new List<Object>();
            try
            {
                copy = Object.Instantiate(model);
                copy.name = "CAS_IconModel";
                copy.hideFlags = HideFlags.HideAndDontSave;
                copy.transform.SetPositionAndRotation(Stage, Quaternion.identity);
                copy.SetActive(true);
                int layer = model.layer;

                var renderers = new List<Renderer>();
                foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) { r.enabled = false; continue; }
                    r.gameObject.layer = layer;
                    r.enabled = true;
                    r.forceRenderingOff = false;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    MakeFlat(r, temps);
                    renderers.Add(r);
                }
                if (renderers.Count == 0) { Plugin.Log.LogWarning($"{id} has no model to draw a slot icon from; the slot shows the present."); return null; }
                Bounds b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                float radius = b.extents.magnitude;
                if (radius < TooSmall) return null;

                // Three-quarter view from the front (a cosmetic's front faces the player's forward, +z), a little from above.
                camGo = new GameObject("CAS_IconCamera") { hideFlags = HideFlags.HideAndDontSave };
                var cam = camGo.AddComponent<Camera>();
                cam.enabled = false;
                var dir = new Vector3(0.45f, 0.3f, 1f).normalized;
                camGo.transform.position = b.center + dir * (radius * 3f);
                camGo.transform.LookAt(b.center);
                cam.orthographic = true;
                cam.orthographicSize = radius * 1.02f;
                cam.nearClipPlane = radius * 0.5f;
                cam.farClipPlane = radius * 5.5f;
                cam.cullingMask = 1 << layer;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.allowHDR = false;
                cam.allowMSAA = false;
                var hd = camGo.AddComponent<HDAdditionalCameraData>();
                hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
                hd.volumeLayerMask = 0;   // no volume of the level (fog, exposure, the game's custom passes)
                hd.probeLayerMask = 0;
                hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
                hd.customRenderingSettings = true;
                foreach (var f in new[] { FrameSettingsField.Postprocess, FrameSettingsField.ExposureControl, FrameSettingsField.CustomPass,
                    FrameSettingsField.AtmosphericScattering, FrameSettingsField.Volumetrics, FrameSettingsField.ShadowMaps,
                    FrameSettingsField.ContactShadows, FrameSettingsField.SSAO, FrameSettingsField.SSR, FrameSettingsField.Decals,
                    FrameSettingsField.SkyReflection, FrameSettingsField.Refraction })
                {
                    hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                    hd.renderingPathCustomFrameSettings.SetEnabled(f, false);
                }

                rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "CAS_IconTarget" };
                rt.Create();
                cam.targetTexture = rt;

                var onBlack = Grab(cam, hd, rt, Color.black);
                var onWhite = Grab(cam, hd, rt, Color.white);
                cam.targetTexture = null;

                // alpha = 1 - (white - black); color = black / alpha
                var px = new Color32[onBlack.Length];
                bool any = false;
                for (int i = 0; i < px.Length; i++)
                {
                    Color32 k = onBlack[i], w = onWhite[i];
                    int diff = ((w.r - k.r) + (w.g - k.g) + (w.b - k.b)) / 3;
                    int a = Mathf.Clamp(255 - diff, 0, 255);
                    if (a < MinAlpha) { px[i] = new Color32(0, 0, 0, 0); continue; }
                    any = true;
                    px[i] = new Color32((byte)Mathf.Min(255, k.r * 255 / a), (byte)Mathf.Min(255, k.g * 255 / a), (byte)Mathf.Min(255, k.b * 255 / a), (byte)a);
                }
                if (!any) { Plugin.Log.LogWarning($"{id}'s slot icon came out empty; the slot shows the present."); return null; }

                var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "CAS_Icon_" + id, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                tex.SetPixels32(px);
                tex.Apply(false, true); // no longer readable: frees the CPU copy
                var sprite = Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
                sprite.name = "CAS_Icon_" + id;
                return sprite;
            }
            finally
            {
                RenderTexture.active = oldActive;
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
                if (camGo != null) Object.DestroyImmediate(camGo);
                if (copy != null) Object.DestroyImmediate(copy);
                foreach (var t in temps) if (t != null) Object.DestroyImmediate(t);
            }
        }

        private static Color32[] Grab(Camera cam, HDAdditionalCameraData hd, RenderTexture rt, Color background)
        {
            hd.backgroundColorHDR = background;
            cam.backgroundColor = background;
            cam.Render();
            RenderTexture.active = rt;
            var read = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            try
            {
                read.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
                read.Apply(false);
                return read.GetPixels32();
            }
            finally { Object.DestroyImmediate(read); }
        }

        /// <summary>Gives the copy's renderer flat stand-ins of its materials: HDRP/Unlit with the same color and texture.
        /// Without that shader in the game, the cosmetic's own materials are kept (drawn without lights, so darker).</summary>
        private static void MakeFlat(Renderer r, List<Object> temps)
        {
            if (!unlitLooked) { unlitLooked = true; unlit = Shader.Find("HDRP/Unlit"); }
            if (unlit == null) return;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var src = mats[i];
                if (src == null) continue;
                var m = new Material(unlit) { name = "CAS_IconFlat" };
                Texture tex = src.HasProperty("_BaseColorMap") ? src.GetTexture("_BaseColorMap") : null;
                if (tex == null && src.HasProperty("_MainTex")) tex = src.GetTexture("_MainTex");
                Color col = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white;
                col.a = 1f;
                if (tex != null) m.SetTexture("_UnlitColorMap", tex);
                m.SetColor("_UnlitColor", col);
                try { HDMaterial.ValidateMaterial(m); } // keywords and passes, as the editor would set them
                catch { } // without them the picture is drawn anyway, and an empty one is reported by Draw
                temps.Add(m);
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
    }
}
