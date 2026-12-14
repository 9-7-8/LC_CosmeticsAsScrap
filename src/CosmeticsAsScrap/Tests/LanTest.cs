// Debug builds only (the csproj drops Tests/ from Release). Two-client test, started with --cas-lan on both game copies of
// Modpack Builder's LAN harness (tools/smoketest/lan.py run MP-<profile> <out> --cas-lan --mb-moon=Gordion --mb-lan-nodie).
// Covers what the solo self-test can't: test 8 (Reveal, seen by another player), test 12 (Late joiner) and the re-roll
// machine's balance on the other player's terminal. Each side drives the game's own paths (grab, E on a real hanger, E on
// the real machine) and writes "CASL FACT/PASS/FAIL/SKIP" lines to its log and to BepInEx/cas-lan.txt, ending with
// "CASL RESULT PASSED (n checks)" or "CASL RESULT FAILED: <reason>".
//
// Host:   in the ship, before the client joins: wears A and B (MoreCompany selection), racks a piece rolled as A.
//         Once the client is in: racks a piece rolled as B. At the Company: re-rolls a piece at the machine, then leaves a
//         second piece at the machine for the client and waits for the client's re-roll to show on its own terminal.
// Client: on joining: has A in its closet copy, sees A on the host and nothing unowned (B hidden). After B's add: sees B on
//         the host. At the Company: sees the host's re-roll on its terminal, then re-rolls the piece left for it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using MoreCompany.Cosmetics;
using Unity.Netcode;
using UnityEngine;

namespace CosmeticsAsScrap.Tests
{
    internal class LanTest : MonoBehaviour
    {
        const string Flag = "--cas-lan";
        static string outFile;
        static int pass, fail;
        static string firstFail;
        static bool done;

        public static void StartIfAsked()
        {
            if (!Environment.GetCommandLineArgs().Contains(Flag)) return;
            outFile = Path.Combine(BepInEx.Paths.BepInExRootPath, "cas-lan.txt");
            File.WriteAllText(outFile, $"Cosmetics As Scrap LAN test, {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
            var go = new GameObject("CAS_LanTest") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<LanTest>();
        }

        static void Out(string s) { try { File.AppendAllText(outFile, s + "\n"); } catch { } Plugin.Log.LogInfo(s); }
        static void Fact(string s) => Out("CASL FACT " + s);
        static void Skip(string s) => Out("CASL SKIP " + s);
        static void Check(bool ok, string name, string detail = "")
        {
            if (ok) pass++; else { fail++; firstFail = firstFail ?? name; }
            Out($"CASL {(ok ? "PASS" : "FAIL")} {name}{(detail != "" ? ": " + detail : "")}");
        }
        static void Result(string abort = null)
        {
            if (done) return;
            done = true;
            if (abort != null) { fail++; firstFail = firstFail ?? abort; }
            Out(fail == 0 && pass > 0 ? $"CASL RESULT PASSED ({pass} checks)"
                : $"CASL RESULT FAILED: {(abort ?? (fail == 0 ? "no checks ran" : $"{fail} of {pass + fail} failed, first: {firstFail}"))}");
        }

        void Start() => StartCoroutine(Safe(Run()));

        string oldBlacklist;
        List<string> oldSelection;

        IEnumerator Safe(IEnumerator inner)
        {
            while (true)
            {
                object cur;
                try { if (!inner.MoveNext()) break; cur = inner.Current; }
                catch (Exception e) { Result("a step threw: " + e.GetType().Name + ": " + e.Message); Out(e.ToString()); break; }
                yield return cur;
            }
            // put back what the host changed (the Blacklist setting is written to the cfg file)
            if (oldBlacklist != null) Plugin.Blacklist.Value = oldBlacklist;
            if (oldSelection != null) CosmeticRegistry.locallySelectedCosmetics = oldSelection;
            Result();
        }

        IEnumerator Run()
        {
            StartOfRound sor = null;
            for (float t = 0; t < 600 && !(sor != null && sor.localPlayerController != null && NetworkManager.Singleton != null && Closet.Ready); t += 1f)
            {
                yield return new WaitForSecondsRealtime(1f);
                sor = StartOfRound.Instance;
            }
            if (sor == null || sor.localPlayerController == null || !Closet.Ready) { Result("never got into a lobby with the closet ready"); yield break; }
            bool host = NetworkManager.Singleton.IsServer;
            Fact($"side = {(host ? "host" : "client")}, player #{sor.localPlayerController.playerClientId}, closet {Closet.Count}, reroll fee {Plugin.RerollFee.Value}, reroll on {Plugin.EnableReroll.Value}");
            yield return host ? Host(sor) : Client(sor);
        }

        // ---------------- helpers ----------------

        static int Credits => UnityEngine.Object.FindObjectOfType<Terminal>()?.groupCredits ?? -1;

        static int Others(StartOfRound sor) => sor.allPlayerScripts.Count(p => p != null && p.isPlayerControlled && p != sor.localPlayerController);

        static CosmeticApplication AppOf(PlayerControllerB p) => p?.transform.Find("ScavengerModel")?.Find("metarig")?.GetComponent<CosmeticApplication>();

        /// <summary>What this game shows on a player (MoreCompany's spawned cosmetics on their model).</summary>
        static List<string> Shown(PlayerControllerB p) => AppOf(p)?.spawnedCosmeticsIds?.ToList() ?? new List<string>();

        /// <summary>What MoreCompany delivered for a player before CAS filtered it (CAS's own cache).</summary>
        static List<string> Raw(int playerId)
        {
            var raw = AccessTools.Field(typeof(MoreCompanyPatches), "raw")?.GetValue(null) as Dictionary<int, List<string>>;
            return raw != null && raw.TryGetValue(playerId, out var l) ? l.ToList() : new List<string>();
        }

        static string Show(IEnumerable<string> ids) { var l = ids.ToList(); return l.Count == 0 ? "none" : string.Join(" | ", l); }

        static bool Plain(string id) => !string.IsNullOrEmpty(id) && id.Trim() == id && !id.Contains(",") && !id.Contains("*");

        static CosmeticScrap SpawnPiece(Vector3 at, Transform parent, bool inShip)
        {
            var go = Instantiate(CosmeticItem.Prefab, at, Quaternion.identity, parent);
            var g = go.GetComponent<CosmeticScrap>();
            g.fallTime = 0f; g.isInShipRoom = inShip; g.isInElevator = inShip;
            g.NetworkObject.Spawn();
            g.SetScrapValue(40);
            return g;
        }

        /// <summary>Host: a piece rolled as exactly this cosmetic (every other one blacklisted for the roll), then racked as
        /// the local player does it: grab it, press E on a real hanger.</summary>
        IEnumerator RackAs(PlayerControllerB me, string id, string label)
        {
            if (oldBlacklist == null) oldBlacklist = Plugin.Blacklist.Value;
            Plugin.Blacklist.Value = string.Join(",", Roller.EligiblePool().Where(x => x != id));
            var piece = SpawnPiece(me.transform.position + me.transform.forward * 0.8f + Vector3.up * 0.3f, StartOfRound.Instance.elevatorTransform, true);
            for (float t = 0; t < 5 && !piece.Resolved; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            Plugin.Blacklist.Value = oldBlacklist;
            Check(piece.CosmeticId == id, $"{label}: a piece rolled as {id}", $"rolled {piece.CosmeticId ?? "nothing"}");
            yield return Grab(me, piece);
            var hanger = FindObjectsOfType<UnlockableSuit>().Select(s => s.GetComponent<InteractTrigger>() ?? s.GetComponentInChildren<InteractTrigger>()).FirstOrDefault(t => t != null && t.enabled);
            if (hanger == null) { Check(false, $"{label}: found a suit hanger"); yield break; }
            hanger.Interact(me.thisPlayerBody);
            yield return new WaitForSecondsRealtime(2f);
            Check(Closet.IsOwned(id), $"{label}: {id} is in the host's closet", $"closet {Closet.Count}, others in the lobby {Others(StartOfRound.Instance)}");
        }

        static IEnumerator Grab(PlayerControllerB me, GrabbableObject target)
        {
            target.InteractItem();
            if (me.FirstEmptyItemSlot() == -1) { Fact("no free slot to grab with"); yield break; }
            me.playerBodyAnimator.SetBool("GrabInvalidated", false);
            me.playerBodyAnimator.SetBool("GrabValidated", false);
            me.playerBodyAnimator.SetBool("cancelHolding", false);
            me.playerBodyAnimator.ResetTrigger("Throw");
            me.currentlyGrabbingObject = target;
            try { me.SetSpecialGrabAnimationBool(true, target); } catch (Exception e) { Fact("grab animation: " + e.GetType().Name); }
            me.isGrabbingObjectAnimation = true;
            me.twoHanded = target.itemProperties.twoHanded;
            me.grabObjectAnimationTime = target.itemProperties.grabAnimationTime > 0f ? target.itemProperties.grabAnimationTime : 0.4f;
            me.GrabObjectServerRpc(target.NetworkObject);
            if (me.grabObjectCoroutine != null) me.StopCoroutine(me.grabObjectCoroutine);
            me.grabObjectCoroutine = me.StartCoroutine(me.GrabObject());
            yield return new WaitForSecondsRealtime(2.5f);
        }

        static IEnumerator WaitCompany(StartOfRound sor, float seconds)
        {
            for (float t = 0; t < seconds && !(sor.shipHasLanded && sor.currentLevel != null && sor.currentLevel.sceneName == "CompanyBuilding"); t += 1f)
                yield return new WaitForSecondsRealtime(1f);
        }

        /// <summary>A spot in front of the machine on the desk's side (indoors), as the self-test stands.</summary>
        static Vector3 MachineFront()
        {
            var machine = RerollMachine.Current;
            var desk = FindObjectOfType<DepositItemsDesk>();
            var toDesk = (desk != null ? RerollMachine.Anchor(desk).position : machine.transform.position + machine.transform.forward) - machine.transform.position;
            toDesk.y = 0; toDesk.Normalize();
            return machine.transform.position + toDesk * 1.8f + Vector3.up * 0.3f;
        }

        /// <summary>Spawned pieces are normal scene objects on this side: no hide flags (a guest's copies kept the LethalLib prefab's
        /// HideAndDontSave before the CosmeticScrap.OnNetworkSpawn fix), and FindObjectsOfType, which other mods use, finds them all.</summary>
        void HideFlagsChecks(string side)
        {
            var pieces = SpawnedPieces();
            if (pieces.Count == 0) { Skip($"hide flags ({side}): no spawned pieces to look at"); return; }
            var flagged = pieces.Where(c => c.GetComponentsInChildren<Transform>(true).Any(t => t.gameObject.hideFlags != HideFlags.None)).ToList();
            Check(flagged.Count == 0, $"hide flags ({side}): every spawned piece is a normal scene object",
                flagged.Count == 0 ? $"{pieces.Count} pieces, all HideFlags.None" : string.Join(", ", flagged.Select(c => $"object {c.NetworkObjectId} {c.gameObject.hideFlags}")));
            int found = FindObjectsOfType<CosmeticScrap>().Count(c => c.IsSpawned);
            Check(found == pieces.Count, $"hide flags ({side}): FindObjectsOfType finds every spawned piece (other mods look this way)", $"{found} of {pieces.Count}");
        }

        /// <summary>Every piece in Netcode's spawned list (where the mod's own Net.Find looks), on any side.</summary>
        static List<CosmeticScrap> SpawnedPieces() => NetworkManager.Singleton.SpawnManager.SpawnedObjectsList
            .Select(o => o != null ? o.GetComponent<CosmeticScrap>() : null).Where(c => c != null).ToList();

        static InteractTrigger MachineTrigger() => (InteractTrigger)AccessTools.Field(typeof(RerollMachine), "trigger").GetValue(RerollMachine.Current);

        /// <summary>Back into the ship before the harness pulls the lever (a player left at the Company dies when the ship leaves).</summary>
        static IEnumerator BackToShip(StartOfRound sor, PlayerControllerB me)
        {
            me.TeleportPlayer(sor.playerSpawnPositions[(int)me.playerClientId].position);
            me.isInsideFactory = false; me.isInElevator = true; me.isInHangarShipRoom = true;
            yield return new WaitForSecondsRealtime(1f);
        }

        // ---------------- host ----------------

        IEnumerator Host(StartOfRound sor)
        {
            var me = sor.localPlayerController;
            var pool = Roller.EligiblePool().Where(id => Plain(id) && !Closet.IsOwned(id)).ToList();
            Fact($"cosmetics that can roll: {Roller.EligiblePool().Count} ({pool.Count} plain and unowned)");
            if (pool.Count < 4) { Result($"too few cosmetics in this profile ({pool.Count} plain and unowned; 4 needed): add a cosmetic pack"); yield break; }
            string a = pool[0], b = pool[1];
            Fact($"A = {a}; B = {b}");

            // wear A and B (MoreCompany's own selection), and tell everyone as MoreCompany does
            oldSelection = CosmeticRegistry.locallySelectedCosmetics.ToList();
            CosmeticRegistry.locallySelectedCosmetics = new List<string> { a, b };
            MoreCompanyPatches.ResendOwn();
            yield return new WaitForSecondsRealtime(1f);

            // test 12 set-up: A goes in before the client is in
            int othersAtA = Others(sor);
            yield return RackAs(me, a, "test 12 set-up");
            Fact($"players besides the host when A was added: {othersAtA}{(othersAtA > 0 ? " (the client was already in: this run's join isn't a late join)" : "")}");
            yield return new WaitForSecondsRealtime(1f);
            var own = Shown(me);
            Check(own.Contains(a) && !own.Contains(b), "test 8 (host's own model): A shown, B hidden", Show(own));

            // the client
            for (float t = 0; t < 420 && Others(sor) == 0; t += 1f) yield return new WaitForSecondsRealtime(1f);
            if (Others(sor) == 0) { Skip("no second client joined in 7 minutes: run it with Modpack Builder's lan.py"); Result("skipped: no second client"); yield break; }
            Fact("the client is in");
            yield return new WaitForSecondsRealtime(8f);   // the client checks its late-join view meanwhile

            // test 8: B goes in while the client watches
            yield return RackAs(me, b, "test 8");
            yield return new WaitForSecondsRealtime(1f);
            own = Shown(me);
            Check(own.Contains(a) && own.Contains(b), "test 8 (host's own model): A and B shown after adding B", Show(own));

            // ---- the Company: re-roll balance on both terminals ----
            yield return WaitCompany(sor, 300);
            if (!(sor.shipHasLanded && sor.currentLevel?.sceneName == "CompanyBuilding")) { Skip("never landed at the Company (run with --mb-moon=Gordion): re-roll balance not checked"); yield break; }
            for (float t = 0; t < 15 && RerollMachine.Current == null; t += 1f) yield return new WaitForSecondsRealtime(1f);
            if (RerollMachine.Current == null) { Check(false, "re-roll: the machine stands at the Company"); yield break; }
            yield return new WaitForSecondsRealtime(8f);   // the client takes its own baseline first
            int fee = Mathf.Max(0, Plugin.RerollFee.Value), c0 = Credits;
            Fact($"host credits at the Company: {c0}");
            if (c0 < 2 * fee) { Skip($"re-roll: only {c0} credits, two re-rolls of {fee} needed"); yield return BackToShip(sor, me); yield break; }
            if (Others(sor) == 0) { Skip("re-roll: the client has left"); yield return BackToShip(sor, me); yield break; }

            var front = MachineFront();
            me.TeleportPlayer(front);
            yield return new WaitForSecondsRealtime(2f);
            var parent = RoundManager.Instance != null ? RoundManager.Instance.spawnedScrapContainer : null;
            var mine = SpawnPiece(me.transform.position + me.transform.forward * 0.6f + Vector3.up * 0.3f, parent, false);
            for (float t = 0; t < 5 && !mine.Resolved; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            yield return Grab(me, mine);
            string before = mine.CosmeticId;
            MachineTrigger().Interact(me.thisPlayerBody);
            yield return new WaitForSecondsRealtime(2f);
            Check(Credits == c0 - fee && mine.CosmeticId != before, $"re-roll (host): charged on the host's terminal and the piece changed", $"{c0} -> {Credits}, {before} -> {mine.CosmeticId}");

            // a piece left at the machine for the client; its re-roll must show on this terminal
            var theirs = SpawnPiece(front + Vector3.up * 0.2f, parent, false);
            for (float t = 0; t < 5 && !theirs.Resolved; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            Fact($"left a piece for the client at the machine: {theirs.CosmeticId} (object {theirs.NetworkObjectId}) at {theirs.transform.position}, {Vector3.Distance(theirs.transform.position, RerollMachine.Current.transform.position):0.0} m from the machine");
            HideFlagsChecks("host");
            string theirsBefore = theirs.CosmeticId;
            int c1 = Credits;
            for (float t = 0; t < 45 && Credits == c1; t += 1f) yield return new WaitForSecondsRealtime(1f);
            Check(Credits == c1 - fee, "re-roll balance on the other terminal: the client's re-roll shows on the host's terminal", $"{c1} -> {Credits} (fee {fee})");
            Check(theirs != null && theirs.CosmeticId != theirsBefore, "re-roll (client's piece): it changed on the host's side", $"{theirsBefore} -> {(theirs != null ? theirs.CosmeticId : "gone")}");
            yield return BackToShip(sor, me);
        }

        // ---------------- client ----------------

        IEnumerator Client(StartOfRound sor)
        {
            var me = sor.localPlayerController;
            var hostPlayer = sor.allPlayerScripts.FirstOrDefault(p => p != null && p.playerClientId == 0);
            if (hostPlayer == null) { Result("can't find the host's player"); yield break; }

            // test 12: joined after A was added
            for (float t = 0; t < 20 && Shown(hostPlayer).Count == 0; t += 1f) yield return new WaitForSecondsRealtime(1f);
            yield return new WaitForSecondsRealtime(2f);
            var ownedAtJoin = Closet.All.ToList();
            var shownAtJoin = Shown(hostPlayer);
            Fact($"at join: closet copy {Show(ownedAtJoin)}; host shows {Show(shownAtJoin)}; delivered for the host {Show(Raw(0))}");
            Check(ownedAtJoin.Count >= 1, "test 12: the late joiner got the host's closet", $"{ownedAtJoin.Count} owned");
            Check(shownAtJoin.Any(ownedAtJoin.Contains), "test 12: the late joiner sees a closeted cosmetic (A) on the host", Show(shownAtJoin));
            Check(shownAtJoin.All(Closet.IsOwned), "test 8/12: nothing unowned shows on the host (B hidden)", Show(shownAtJoin.Where(id => !Closet.IsOwned(id))));

            // test 8 + 12: the host adds B; this client's view updates
            int n = Closet.Count;
            for (float t = 0; t < 90 && Closet.Count == n; t += 1f) yield return new WaitForSecondsRealtime(1f);
            if (Closet.Count == n) Check(false, "test 8: the host's next add reached this client", $"closet still {n}");
            else
            {
                string added = Closet.All.First(id => !ownedAtJoin.Contains(id));
                yield return new WaitForSecondsRealtime(4f);   // the add message, then everyone re-sends their selection
                var shown = Shown(hostPlayer);
                Fact($"after the add of {added}: host shows {Show(shown)}; delivered for the host {Show(Raw(0))}");
                Check(!shownAtJoin.Contains(added), $"test 8: {added} was hidden on the host before it was added", Show(shownAtJoin));
                Check(shown.Contains(added), $"test 8/12: after the add, {added} shows on the host for this client", Show(shown));
                Check(shown.All(Closet.IsOwned), "test 8: still nothing unowned on the host", Show(shown.Where(id => !Closet.IsOwned(id))));
            }

            // ---- the Company: re-roll balance ----
            yield return WaitCompany(sor, 300);
            if (!(sor.shipHasLanded && sor.currentLevel?.sceneName == "CompanyBuilding")) { Skip("never landed at the Company: re-roll balance not checked"); yield break; }
            yield return new WaitForSecondsRealtime(3f);
            int fee = Mathf.Max(0, Plugin.RerollFee.Value), c0 = Credits;
            Fact($"client credits at the Company: {c0}");
            if (c0 < 2 * fee) { Skip($"re-roll: only {c0} credits"); yield break; }
            for (float t = 0; t < 40 && Credits == c0; t += 1f) yield return new WaitForSecondsRealtime(1f);
            Check(Credits == c0 - fee, "re-roll balance on the other terminal: the host's re-roll shows on the client's terminal", $"{c0} -> {Credits} (fee {fee})");

            // this client's own re-roll, on the piece the host left at the machine
            for (float t = 0; t < 15 && RerollMachine.Current == null; t += 1f) yield return new WaitForSecondsRealtime(1f);
            if (RerollMachine.Current == null) { Check(false, "re-roll (client): the machine stands at the Company on this side"); yield break; }
            // 2026-12-13 laptop runs: FindObjectsOfType<CosmeticScrap>() found nothing on this client (the list was empty), though this
            // client had just seen the host pick up a "Cosmetic" piece. The mod itself finds pieces by NetworkObjectId in Netcode's
            // spawned list (Net.Find), so the test now looks there too, and says what each spawned "Cosmetic" object really is:
            // a copy without CosmeticScrap would mean guests can't use pieces at all (a sync bug); copies that only
            // FindObjectsOfType misses mean the old lookup was the problem.
            CosmeticScrap piece = null;
            var machinePos = RerollMachine.Current.transform.position;
            for (float t = 0; t < 20 && piece == null; t += 1f)
            {
                var loose = SpawnedPieces().Where(c => c.Resolved && !c.isHeld && !c.isInShipRoom).ToList();
                piece = loose.Where(c => Vector3.Distance(c.transform.position, machinePos) < 8f).OrderBy(c => Vector3.Distance(c.transform.position, machinePos)).FirstOrDefault()
                    ?? (t >= 6f ? loose.OrderByDescending(c => c.NetworkObjectId).FirstOrDefault() : null);
                if (piece == null) yield return new WaitForSecondsRealtime(1f);
            }
            var spawnedCosmetics = NetworkManager.Singleton.SpawnManager.SpawnedObjectsList
                .Select(o => o != null ? o.GetComponent<GrabbableObject>() : null)
                .Where(g => g != null && g.itemProperties != null && g.itemProperties.itemName == CosmeticItem.Item.itemName).ToList();
            int found = FindObjectsOfType<CosmeticScrap>().Length;
            Fact($"spawned \"{CosmeticItem.Item.itemName}\" objects on this client: {spawnedCosmetics.Count}; with CosmeticScrap {spawnedCosmetics.Count(g => g is CosmeticScrap)}; FindObjectsOfType<CosmeticScrap> finds {found}");
            Fact("pieces this client sees: " + string.Join(" | ", spawnedCosmetics.Select(g =>
                $"object {g.NetworkObjectId} {g.GetType().Name} {(g is CosmeticScrap c ? c.CosmeticId ?? "unresolved" : "-")} held {g.isHeld} in ship {g.isInShipRoom} active {g.gameObject.activeInHierarchy} hideFlags {g.gameObject.hideFlags} {Vector3.Distance(g.transform.position, machinePos):0.0} m from the machine")));
            if (spawnedCosmetics.Count > 0)
                Check(spawnedCosmetics.All(g => g is CosmeticScrap), "every spawned piece is a CosmeticScrap on this client too (guests can use pieces)",
                    string.Join(", ", spawnedCosmetics.Select(g => g.GetType().Name).Distinct()));
            HideFlagsChecks("client");
            if (piece == null) { Check(false, "re-roll (client): found the piece the host left at the machine"); yield return BackToShip(sor, me); yield break; }
            Fact($"re-roll (client): using object {piece.NetworkObjectId} {piece.CosmeticId}, {Vector3.Distance(piece.transform.position, machinePos):0.0} m from the machine");
            me.TeleportPlayer(MachineFront());
            yield return new WaitForSecondsRealtime(2f);   // the host must see this player at the machine
            yield return Grab(me, piece);
            Check(me.currentlyHeldObjectServer == piece, "re-roll (client): holding the piece at the machine", $"{piece.CosmeticId}, {Vector3.Distance(me.transform.position, RerollMachine.Current.transform.position):0.0} m from it");
            string before = piece.CosmeticId;
            int c1 = Credits;
            MachineTrigger().Interact(me.thisPlayerBody);
            for (float t = 0; t < 8 && Credits == c1; t += 0.5f) yield return new WaitForSecondsRealtime(0.5f);
            yield return new WaitForSecondsRealtime(1f);
            Check(Credits == c1 - fee && piece.CosmeticId != before, "re-roll (client): the client's own re-roll is charged on its terminal and the piece changed", $"{c1} -> {Credits}, {before} -> {piece.CosmeticId}");
            yield return BackToShip(sor, me);
        }
    }
}
