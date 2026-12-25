using System;
using System.Collections.Generic;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace CosmeticsAsScrap
{
    /// <summary>
    /// Host-authoritative sync over Netcode named messages (the same mechanism MoreCompany uses), so no NetcodePatcher step.
    /// </summary>
    internal static class Net
    {
        private const string Hello = "CAS_Hello";
        private const string ClosetFull = "CAS_Closet";
        private const string ClosetAdded = "CAS_ClosetAdded";
        private const string ItemIdRequest = "CAS_ItemIdRequest";
        private const string ItemId = "CAS_ItemId";
        private const string AddRequest = "CAS_AddRequest";
        private const string AddResult = "CAS_AddResult";
        private const string RerollRequest = "CAS_RerollRequest";
        private const string Rerolled = "CAS_Rerolled";
        private const string RerollResult = "CAS_RerollResult";

        internal enum Result : byte
        {
            Ok, NotFound, NotResolved, NotHeldByYou, NotInShip, AlreadyOwned, RackOnly,
            RerollOff, NotAtMachine, NotEnoughCredits, NothingLeft
        }

        // The game's two ways to take an item out of a hand, looked up once on first use (see RemoveFromHand).
        private static System.Reflection.MethodInfo despawnHeld, destroySlot;
        private static bool removersLooked;

        private const int StartBufferBytes = 256;
        private const int FragmentOverBytes = 1300; // the size MoreCompany switches to fragmented delivery at
        private const string NotSortedYet = "This cosmetic hasn't been sorted yet. Try again in a moment.";
        private const string UnknownPlayer = "Someone";

        private static bool registered;
        private static bool warnedVersion;
        private static readonly Dictionary<ulong, (string id, bool spare, int value)> pendingIds = new Dictionary<ulong, (string, bool, int)>();

        public static bool IsHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
        private static CustomMessagingManager Msg => NetworkManager.Singleton.CustomMessagingManager;
        private static ulong Self => NetworkManager.Singleton.LocalClientId;

        // ---------- lifecycle ----------

        public static void Register()
        {
            if (registered || NetworkManager.Singleton?.CustomMessagingManager == null) return;
            registered = true;
            if (IsHost)
            {
                Msg.RegisterNamedMessageHandler(Hello, OnHello);
                Msg.RegisterNamedMessageHandler(ItemIdRequest, OnItemIdRequest);
                Msg.RegisterNamedMessageHandler(AddRequest, OnAddRequest);
                Msg.RegisterNamedMessageHandler(RerollRequest, OnRerollRequest);
            }
            Msg.RegisterNamedMessageHandler(ClosetFull, OnClosetFull);
            Msg.RegisterNamedMessageHandler(ClosetAdded, OnClosetAdded);
            Msg.RegisterNamedMessageHandler(ItemId, OnItemId);
            Msg.RegisterNamedMessageHandler(AddResult, OnAddResult);
            Msg.RegisterNamedMessageHandler(Rerolled, OnRerolled);
            Msg.RegisterNamedMessageHandler(RerollResult, OnRerollResult);

            if (IsHost) return;
            Send(NetworkManager.ServerClientId, Hello, w => w.WriteValueSafe(Plugin.Protocol));
            // Pieces that spawned here before our handlers existed (scene sync on join) ask now.
            // (Netcode's spawned list, not FindObjectsOfType: that one skipped guests' pieces while they kept the prefab's HideAndDontSave)
            foreach (var a in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList.Select(o => o != null ? o.GetComponent<CosmeticScrap>() : null).Where(c => c != null).ToList())
                if (!a.Resolved && a.IsSpawned) Send(NetworkManager.ServerClientId, ItemIdRequest, w => w.WriteValueSafe(a.NetworkObjectId));
        }

        public static void Unregister()
        {
            if (registered && NetworkManager.Singleton?.CustomMessagingManager != null)
                foreach (var n in new[] { Hello, ClosetFull, ClosetAdded, ItemIdRequest, ItemId, AddRequest, AddResult, RerollRequest, Rerolled, RerollResult })
                    Msg.UnregisterNamedMessageHandler(n);
            registered = false;
            warnedVersion = false;
            pendingIds.Clear();
            Closet.Reset();
            MoreCompanyPatches.ClearCache();
        }

        // ---------- send helpers ----------

        private static void Send(ulong to, string name, Action<FastBufferWriter> write)
        {
            var w = new FastBufferWriter(StartBufferBytes, Allocator.Temp, int.MaxValue);
            using (w)
            {
                write(w);
                Msg.SendNamedMessage(name, to, w, Delivery(w));
            }
        }

        private static void SendAll(string name, Action<FastBufferWriter> write)
        {
            var w = new FastBufferWriter(StartBufferBytes, Allocator.Temp, int.MaxValue);
            using (w)
            {
                write(w);
                Msg.SendNamedMessageToAll(name, w, Delivery(w));
            }
        }

        // Big messages (a full closet) must be sent in pieces or Netcode drops them.
        private static NetworkDelivery Delivery(FastBufferWriter w) =>
            w.Length > FragmentOverBytes ? NetworkDelivery.ReliableFragmentedSequenced : NetworkDelivery.ReliableSequenced;

        private static void WriteCloset(FastBufferWriter w)
        {
            w.WriteValueSafe(Plugin.Protocol);
            w.WriteValueSafe(Closet.Everything);
            w.WriteValueSafe(string.Join("\n", Closet.All));
        }

        // ---------- host ----------

        public static void BroadcastCloset()
        {
            if (IsHost && registered) SendAll(ClosetFull, WriteCloset);
        }

        private static void OnHello(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out byte protocol);
            if (protocol != Plugin.Protocol)
                Plugin.Log.LogWarning($"Client {sender} runs CAS protocol {protocol}, host runs {Plugin.Protocol}. Update everyone to the same version.");
            Send(sender, ClosetFull, WriteCloset);
        }

        public static void BroadcastItemId(CosmeticScrap item)
        {
            if (!registered) return;
            SendAll(ItemId, w => WriteItemId(w, item));
        }

        private static void WriteItemId(FastBufferWriter w, CosmeticScrap item)
        {
            w.WriteValueSafe(item.NetworkObjectId);
            w.WriteValueSafe(item.CosmeticId);
            w.WriteValueSafe(item.IsSpare);
            w.WriteValueSafe(item.HostSetValue); // -1 unless CAS placed the piece itself
        }

        private static void OnItemIdRequest(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out ulong objId);
            var item = Find(objId);
            if (item == null || !item.Resolved) return; // the host's broadcast arrives once it resolves
            Send(sender, ItemId, w => WriteItemId(w, item));
        }

        private static void OnAddRequest(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out ulong objId);
            r.ReadValueSafe(out bool viaRack);
            HostHandleAdd(sender, objId, viaRack);
        }

        private static void HostHandleAdd(ulong sender, ulong objId, bool viaRack)
        {
            var item = Find(objId);
            Result res = Validate(sender, item, viaRack);
            if (res == Result.Ok)
            {
                string who = PlayerFor(sender)?.playerUsername ?? UnknownPlayer;
                Closet.HostAdd(item.CosmeticId);
                item.Apply(item.CosmeticId, true); // now a spare until its holder removes it, so it can't be added twice
                SendAll(ClosetAdded, w => { w.WriteValueSafe(item.CosmeticId); w.WriteValueSafe(who); });
                Plugin.Log.LogInfo($"{who} added {item.CosmeticId} to the closet ({Closet.Count} owned)");
            }

            if (sender == Self) HandleResult(objId, res);
            else Send(sender, AddResult, w => { w.WriteValueSafe(objId); w.WriteValueSafe((byte)res); });
        }

        private static Result Validate(ulong sender, CosmeticScrap item, bool viaRack)
        {
            if (item == null) return Result.NotFound;
            if (!item.Resolved) return Result.NotResolved;
            var holder = item.playerHeldBy;
            if (holder == null || holder.actualClientId != sender) return Result.NotHeldByYou;
            if (!holder.isInHangarShipRoom) return Result.NotInShip;
            if (item.IsSpare || Closet.IsOwned(item.CosmeticId)) return Result.AlreadyOwned;
            if (!viaRack && !GamePatches.AddAnywhereActive()) return Result.RackOnly;
            return Result.Ok;
        }

        // ---------- client (and host as a player) ----------

        public static void RequestItemId(ulong objId)
        {
            if (pendingIds.TryGetValue(objId, out var p)) { ApplyPending(objId, p); return; }
            if (!registered || IsHost) return;
            Send(NetworkManager.ServerClientId, ItemIdRequest, w => w.WriteValueSafe(objId));
        }

        public static void RequestAdd(CosmeticScrap item, bool viaRack)
        {
            if (item == null) return;
            if (!item.Resolved) { Tip("Not ready", NotSortedYet, true); return; }
            if (IsHost) { HostHandleAdd(Self, item.NetworkObjectId, viaRack); return; }
            Send(NetworkManager.ServerClientId, AddRequest, w => { w.WriteValueSafe(item.NetworkObjectId); w.WriteValueSafe(viaRack); });
        }

        private static void OnClosetFull(ulong sender, FastBufferReader r)
        {
            if (IsHost) return;
            r.ReadValueSafe(out byte protocol);
            r.ReadValueSafe(out bool everything);
            r.ReadValueSafe(out string joined);
            if (protocol != Plugin.Protocol && !warnedVersion)
            {
                warnedVersion = true;
                Tip("Cosmetics As Scrap", $"The host runs a different version (protocol {protocol}, yours {Plugin.Protocol}). Some things may not sync.", true);
            }
            Closet.SetFromHost(joined.Split('\n'), everything);
        }

        private static void OnClosetAdded(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out string id);
            r.ReadValueSafe(out string who);
            if (!IsHost) Closet.AddFromHost(id);
            Tip("Closet", $"{who} added a cosmetic to the closet: {Names.Pretty(id)}.", false); // the one place a piece's own name shows
            // Everyone re-sends their own equipped list once, so late joiners (who got host-filtered lists) catch up.
            MoreCompanyPatches.ResendOwn();
        }

        private static void OnItemId(ulong sender, FastBufferReader r)
        {
            if (IsHost) return;
            r.ReadValueSafe(out ulong objId);
            r.ReadValueSafe(out string id);
            r.ReadValueSafe(out bool spare);
            r.ReadValueSafe(out int value);
            var item = Find(objId);
            if (item == null) { pendingIds[objId] = (id, spare, value); return; } // arrives before the object spawns here
            item.ApplyHostValue(value);
            item.Apply(id, spare);
        }

        private static void ApplyPending(ulong objId, (string id, bool spare, int value) p)
        {
            pendingIds.Remove(objId);
            var item = Find(objId);
            if (item == null) return;
            item.ApplyHostValue(p.value);
            item.Apply(p.id, p.spare);
        }

        private static void OnAddResult(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out ulong objId);
            r.ReadValueSafe(out byte res);
            HandleResult(objId, (Result)res);
        }

        private static void HandleResult(ulong objId, Result res)
        {
            switch (res)
            {
                case Result.Ok: RemoveFromHand(objId); break;
                case Result.NotInShip: Tip("Closet", "Bring it inside the ship first.", true); break;
                case Result.AlreadyOwned: Tip("Closet", "That's already in the closet. You can still sell it.", true); break;
                case Result.RackOnly: Tip("Closet", "Look at the suit rack and press E to add it.", true); break;
                case Result.NotResolved: Tip("Closet", NotSortedYet, true); break;
                default: Plugin.Log.LogWarning($"Add to closet failed: {res}"); break;
            }
        }

        /// <summary>The holder removes the item through the game's own despawn path. Looked up by name and tried in order, so a
        /// game version that drops one of them still works.</summary>
        private static void RemoveFromHand(ulong objId)
        {
            var me = StartOfRound.Instance?.localPlayerController;
            var item = Find(objId);
            if (me == null || item == null || me.currentlyHeldObjectServer != item) return;

            if (!removersLooked)
            {
                removersLooked = true;
                despawnHeld = AccessTools.Method(typeof(PlayerControllerB), "DespawnHeldObject");
                if (despawnHeld != null && despawnHeld.GetParameters().Length != 0) despawnHeld = null;
                if (despawnHeld == null) destroySlot = AccessTools.Method(typeof(PlayerControllerB), "DestroyItemInSlotAndSync", new[] { typeof(int) });
            }
            if (despawnHeld != null) { despawnHeld.Invoke(me, null); return; }
            if (destroySlot != null) { destroySlot.Invoke(me, new object[] { me.currentItemSlot }); return; }

            Plugin.Log.LogError("Couldn't find a way to remove the held Cosmetic piece; it stays as a spare.");
        }

        // ---------- re-roll machine ----------

        public static void RequestReroll(CosmeticScrap item)
        {
            if (item == null) return;
            if (!item.Resolved) { Tip("Not ready", NotSortedYet, true); return; }
            if (IsHost) { HostHandleReroll(Self, item.NetworkObjectId); return; }
            Send(NetworkManager.ServerClientId, RerollRequest, w => w.WriteValueSafe(item.NetworkObjectId));
        }

        private static void OnRerollRequest(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out ulong objId);
            HostHandleReroll(sender, objId);
        }

        private static void HostHandleReroll(ulong sender, ulong objId)
        {
            var item = Find(objId);
            var terminal = UnityEngine.Object.FindObjectOfType<Terminal>();
            string newId = null;
            Result res;
            if (!Plugin.EnableReroll.Value) res = Result.RerollOff;
            else if (item == null) res = Result.NotFound;
            else if (!item.Resolved) res = Result.NotResolved;
            else if (item.playerHeldBy == null || item.playerHeldBy.actualClientId != sender) res = Result.NotHeldByYou;
            else if (!RerollMachine.InReach(item.playerHeldBy)) res = Result.NotAtMachine;
            else if (terminal == null || terminal.groupCredits < Plugin.RerollFee.Value) res = Result.NotEnoughCredits;
            else if ((newId = Roller.RollReplacement(item)) == null) res = Result.NothingLeft;
            else res = Result.Ok;

            if (res == Result.Ok)
            {
                string who = PlayerFor(sender)?.playerUsername ?? UnknownPlayer;
                terminal.groupCredits -= Mathf.Max(0, Plugin.RerollFee.Value);
                int credits = terminal.groupCredits;
                string oldId = item.CosmeticId;
                item.Apply(newId, false);
                SendAll(Rerolled, w =>
                {
                    w.WriteValueSafe(item.NetworkObjectId);
                    w.WriteValueSafe(newId);
                    w.WriteValueSafe(credits);
                });
                Plugin.Log.LogInfo($"{who} re-rolled {oldId} into {newId} for {Plugin.RerollFee.Value} credits ({credits} left)");
            }

            if (sender == Self) HandleRerollResult(res);
            else Send(sender, RerollResult, w => { w.WriteValueSafe(objId); w.WriteValueSafe((byte)res); });
        }

        private static void OnRerolled(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out ulong objId);
            r.ReadValueSafe(out string id);
            r.ReadValueSafe(out int credits);
            if (IsHost) return; // the host already applied both
            var terminal = UnityEngine.Object.FindObjectOfType<Terminal>();
            if (terminal != null) terminal.groupCredits = credits;
            var item = Find(objId);
            if (item != null) item.Apply(id, false);
            else pendingIds[objId] = (id, false, -1);
        }

        private static void OnRerollResult(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out ulong objId);
            r.ReadValueSafe(out byte res);
            HandleRerollResult((Result)res);
        }

        private static void HandleRerollResult(Result res)
        {
            switch (res)
            {
                case Result.Ok: Tip("Re-roll", "Your cosmetic changed into one the closet doesn't have yet.", false); break;
                case Result.NotEnoughCredits: Tip("Re-roll", $"It costs {Plugin.RerollFee.Value} credits.", true); break;
                case Result.NothingLeft: Tip("Re-roll", "There's no other cosmetic left that the closet doesn't have.", true); break;
                case Result.NotAtMachine: Tip("Re-roll", "Stand at the machine to re-roll.", true); break;
                case Result.NotResolved: Tip("Re-roll", NotSortedYet, true); break;
                case Result.RerollOff: Tip("Re-roll", "The host has re-rolling turned off.", true); break;
                default: Plugin.Log.LogWarning($"Re-roll failed: {res}"); break;
            }
        }

        // ---------- utilities ----------

        private static CosmeticScrap Find(ulong objId)
        {
            var spawned = NetworkManager.Singleton?.SpawnManager?.SpawnedObjects;
            if (spawned != null && spawned.TryGetValue(objId, out var no) && no != null) return no.GetComponent<CosmeticScrap>();
            return null;
        }

        private static PlayerControllerB PlayerFor(ulong clientId) =>
            StartOfRound.Instance?.allPlayerScripts?.FirstOrDefault(p => p != null && p.actualClientId == clientId);

        public static void Tip(string header, string body, bool warning)
        {
            try { HUDManager.Instance?.DisplayTip(header, body, warning); }
            catch (Exception e) { Plugin.Log.LogInfo($"{header}: {body} ({e.GetType().Name})"); }
        }
    }
}
