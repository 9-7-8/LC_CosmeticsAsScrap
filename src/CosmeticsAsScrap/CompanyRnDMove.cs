using System;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// 0.1.6 (the owner, 2026-12-18: "it should be allowed to be moved with B when crd is installed"): with Company R&amp;D
    /// 0.19.11 or newer (soft dependency, found by reflection), the re-roll machine is handed to its
    /// <c>CompanyRnD.Api.AddMovable</c>. Players then move it with B like Company R&amp;D's benches; Company R&amp;D's host keeps
    /// the spot in its save and sends it to everyone, and puts every player's machine there on later visits. Without Company
    /// R&amp;D, or with an older one, the machine stays where <see cref="RerollMachine"/> puts it.
    /// </summary>
    internal static class CompanyRnDMove
    {
        internal const string Guid = "nine78.companyrnd";
        internal const string Id = "CosmeticsAsScrap.RerollMachine";
        private static MethodInfo add;
        private static bool looked, saidOld;

        internal static void Register(GameObject machine)
        {
            try
            {
                if (!Find()) return;
                bool ok = (bool)add.Invoke(null, new object[] { Id, machine, "Re-roll machine" });
                Plugin.Log.LogInfo(ok ? "Re-roll machine: Company R&D moves it with B (Api.AddMovable)" : "Re-roll machine: Company R&D refused it (Api.AddMovable returned false)");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Re-roll machine: couldn't hand it to Company R&D: {e.GetBaseException().Message}"); }
        }

        private static bool Find()
        {
            if (looked) return add != null;
            looked = true;
            if (!Chainloader.PluginInfos.TryGetValue(Guid, out var info) || info?.Instance == null) return false;
            var api = info.Instance.GetType().Assembly.GetType("CompanyRnD.Api");
            add = api?.GetMethod("AddMovable", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(GameObject), typeof(string) }, null);
            if (add == null && !saidOld)
            {
                saidOld = true;
                Plugin.Log.LogInfo($"Re-roll machine: Company R&D {info.Metadata.Version} can't move other mods' things (needs 0.19.11 or newer); the machine stays where it's put.");
            }
            return add != null;
        }
    }
}
