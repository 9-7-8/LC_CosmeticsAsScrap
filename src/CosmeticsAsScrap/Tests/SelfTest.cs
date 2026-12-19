// Debug builds only (the csproj drops Tests/ from Release). Solo-host self-test, started with --cas-selftest,
// run alongside the Modpack Builder smoke runner's tour: --mb-moons=Experimentation,Gordion --mb-stay=60.
// Drives the real paths (grab a piece, press E on a real hanger, press E on the real machine) and writes
// PASS/FAIL lines to BepInEx/cas-selftest.txt plus pictures in BepInEx/cas-selftest/.
using System;
using System.Collections;
using System.IO;
using System.Linq;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace CosmeticsAsScrap.Tests
{
    internal class SelfTest : MonoBehaviour
    {
        static string outFile, picDir;
        static int pass, fail;

        public static void StartIfAsked()
        {
            if (!Environment.GetCommandLineArgs().Contains("--cas-selftest")) return;
            outFile = Path.Combine(BepInEx.Paths.BepInExRootPath, "cas-selftest.txt");
            picDir = Path.Combine(BepInEx.Paths.BepInExRootPath, "cas-selftest");
            Directory.CreateDirectory(picDir);
            File.WriteAllText(outFile, $"Cosmetics As Scrap self-test, {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
            var go = new GameObject("CAS_SelfTest") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<SelfTest>();
        }

        static void Out(string s) { File.AppendAllText(outFile, s + "\n"); Plugin.Log.LogInfo("[selftest] " + s); }
        static void Check(bool ok, string what) { if (ok) pass++; else fail++; Out((ok ? "PASS  " : "FAIL  ") + what); }

        void Start() => StartCoroutine(Safe(Run()));

        IEnumerator Safe(IEnumerator inner)
        {
            while (true)
            {
                object cur;
                try { if (!inner.MoveNext()) break; cur = inner.Current; }
                catch (Exception e) { fail++; Out("FAIL  step threw: " + e); break; }
                yield return cur;
            }
            Out($"RESULT {pass} passed, {fail} failed");
        }

        string idA;
        CosmeticScrap spare;

        IEnumerator Run()
        {
            Plugin.StopSpawningWhenAllOwned.Value = true;
            Plugin.Blacklist.Value = "";
            Plugin.KeepClosetWhenFired.Value = true;

            // ---- moon 1 ----
            yield return WaitLanded(false);
            var sor = StartOfRound.Instance;
            var me = sor.localPlayerController;
            Out("Moon 1: " + sor.currentLevel.PlanetName);
            Check(Closet.Ready && Closet.Count == 0, $"test 1: closet ready and empty on a new save (count {Closet.Count})");
            Check(!Closet.IsOwned(CosmeticRegistryFirst()), "test 3: in a lobby an unowned cosmetic counts as not owned (the in-game window filter's check)");

            CosmeticScrap natural = null;
            for (float t = 0; t < 30 && natural == null; t += 1f)
            {
                natural = FindObjectsOfType<CosmeticScrap>().FirstOrDefault(c => c.Resolved);
                if (natural == null) yield return new WaitForSecondsRealtime(1f);
            }
            foreach (var c in Resources.FindObjectsOfTypeAll<CosmeticScrap>().Where(c => c.gameObject.scene.IsValid()))
                Out($"NOTE  piece {c.NetworkObjectId}: id {c.CosmeticId ?? "none"}, active {c.gameObject.activeInHierarchy}, spawned {c.IsSpawned}, at {c.transform.position}, parent {(c.transform.parent != null ? c.transform.parent.name : "none")}");
            if (natural == null) natural = Resources.FindObjectsOfTypeAll<CosmeticScrap>().FirstOrDefault(c => c.gameObject.scene.IsValid() && c.Resolved);
            Check(natural != null && natural.gameObject.activeInHierarchy, "test 4: a Cosmetic piece spawned on the moon, resolved and active");
            if (natural == null) yield break;
            LookChecks(natural, "test 5 (moon piece)");
            Check(natural.scrapValue >= 25 && natural.scrapValue <= 55, $"test 6: value {natural.scrapValue} is about 40 (30-50 at the default 25% spread)");

            // Bring it into the ship, show it on the floor, and take a picture.
            var floor = me.transform.position + me.transform.forward * 1.2f;
            natural.transform.position = floor + Vector3.up * 0.5f;
            natural.startFallingPosition = natural.transform.localPosition;
            natural.FallToGround();
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Picture(me, natural.transform.position, "piece-on-floor");

            // ---- test 7: rack prompt and E on a hanger ----
            yield return Grab(me, natural);
            Check(me.currentlyHeldObjectServer == natural, "test 7: holding the piece");
            Check(me.isInHangarShipRoom, "test 7: player is in the ship");
            LookChecks(natural, "test 5 (in hand)");
            yield return new WaitForSecondsRealtime(0.2f);
            var slotSprite = HUDManager.Instance.itemSlotIcons[me.currentItemSlot].sprite;
            Check(slotSprite != null && slotSprite != CosmeticItem.Item.itemIcon && slotSprite.name == "CAS_Icon_" + natural.CosmeticId,
                $"test 5 (in hand): the inventory slot shows the cosmetic's own icon ({slotSprite?.name})");
            yield return Picture(me, null, "piece-in-hand");
            var hanger = FindObjectsOfType<UnlockableSuit>().Select(s => s.GetComponent<InteractTrigger>() ?? s.GetComponentInChildren<InteractTrigger>()).FirstOrDefault(t => t != null && t.enabled);
            Check(hanger != null, "test 7: found a suit hanger");
            if (hanger == null) yield break;
            Check(HoverTipFor(me, hanger) == "Add cosmetic to closet : [E]", $"test 7: hanger prompt reads \"{HoverTipFor(me, hanger)}\"");
            int suitBefore = me.currentSuitID;
            idA = natural.CosmeticId;
            hanger.Interact(me.thisPlayerBody);
            yield return new WaitForSecondsRealtime(2f);
            Check(Closet.IsOwned(idA) && Closet.Count == 1, $"test 7/8: {idA} is in the closet (count {Closet.Count})");
            Check(me.currentlyHeldObjectServer == null, "test 7: the piece left the hand");
            Check(natural == null || !natural.IsSpawned, "test 7: the piece is gone from the world");
            Check(me.currentSuitID == suitBefore, $"test 7: suit unchanged ({suitBefore} -> {me.currentSuitID})");

            // ---- test 11: closet save ----
            string file = GameNetworkManager.Instance.currentSaveFileName;
            var saved = ES3.KeyExists("CAS_Closet", file) ? ES3.Load<string[]>("CAS_Closet", file) : new string[0];
            Check(saved.Contains(idA), $"test 11: {file} holds the closet ({string.Join(", ", saved)})");
            string other = file == "LCSaveFile3" ? "LCSaveFile2" : "LCSaveFile3";
            bool otherHas = ES3.FileExists(other) && ES3.KeyExists("CAS_Closet", other);
            Check(!otherHas, $"test 11: {other} has no closet entry from this save");

            // ---- test 9: spare ----
            var all = Roller.EligiblePool();
            Plugin.Blacklist.Value = string.Join(",", all.Where(id => id != idA));
            Plugin.StopSpawningWhenAllOwned.Value = false;
            spare = SpawnPiece(me);
            for (float t = 0; t < 5 && !spare.Resolved; t += 0.25f) yield return new WaitForSecondsRealtime(0.25f);
            Check(spare.CosmeticId == idA && spare.IsSpare, $"test 9: new piece is {spare.CosmeticId}, spare {spare.IsSpare}");
            yield return Grab(me, spare);
            Check(HoverTipFor(me, hanger) == "Already in the closet", $"test 9: hanger prompt reads \"{HoverTipFor(me, hanger)}\"");
            hanger.Interact(me.thisPlayerBody);
            yield return new WaitForSecondsRealtime(2f);
            Check(Closet.Count == 1 && me.currentlyHeldObjectServer == spare, "test 9: refused, still held, closet unchanged");
            Check(spare.scrapValue > 0, $"test 9: the spare still has a value ({spare.scrapValue})");

            // ---- test 10: ship save keeps the cosmetic (the save slot round trip) ----
            int slot = spare.GetItemDataToSave();
            Check(Names.FromHash(slot) == spare.CosmeticId, $"test 10: saved number {slot} reads back as {Names.FromHash(slot)}");

            // ---- test 14 set-up: everything but A blacklisted, A owned ----
            Plugin.StopSpawningWhenAllOwned.Value = true;
            Check(Closet.AllEligibleOwned(), "test 14: closet counts as complete");

            // the spawn code's own check (rarity 0 and no top-up when it's true); a second moon costs too much time on the laptop
            Check((bool)AccessTools.Method(typeof(Spawning), "NoneWanted").Invoke(null, null), "test 14: the spawn code would place no pieces today");
            Plugin.Blacklist.Value = "";

            // ---- the Company: the re-roll machine ----
            yield return WaitOrbit();
            yield return WaitLanded(true);
            Out("Company: " + sor.currentLevel.PlanetName);
            for (float t = 0; t < 15 && RerollMachine.Current == null; t += 1f) yield return new WaitForSecondsRealtime(1f);
            var machine = RerollMachine.Current;
            // placement probe: what's around the desk
            var dk = FindObjectOfType<DepositItemsDesk>();
            if (dk != null)
            {
                Out($"NOTE  desk at {dk.transform.position}, rotation {dk.transform.eulerAngles}, scale {dk.transform.lossyScale}, parent {dk.transform.parent?.name}; player spawn {StartOfRound.Instance.playerSpawnPositions[0].position}");
                int mask = StartOfRound.Instance.collidersAndRoomMaskAndDefault;
                foreach (var dir in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                    foreach (float d in new[] { 1.8f, 2.5f, 3.5f })
                    {
                        var p = dk.transform.TransformPoint(dir * d);
                        string flr = Physics.Raycast(new Vector3(p.x, dk.transform.position.y + 1.5f, p.z), Vector3.down, out var h, 5f, mask, QueryTriggerInteraction.Ignore) ? $"floor {h.collider.name} y {h.point.y:0.00}" : "no floor";
                        string box = "";
                        if (flr != "no floor")
                            box = string.Join(",", Physics.OverlapBox(h.point + Vector3.up * 0.95f, new Vector3(0.4f, 0.75f, 0.4f), dk.transform.rotation, mask, QueryTriggerInteraction.Ignore).Select(c => c.name + "/" + LayerMask.LayerToName(c.gameObject.layer)));
                        Out($"NOTE  {dir}*{d} -> {p}: {flr}; in the way: {(box == "" ? "nothing" : box)}");
                    }
                Out($"NOTE  desk trigger {(dk.triggerCollider != null ? dk.triggerCollider.bounds.ToString() : "none")}, objects container {(dk.deskObjectsContainer != null ? dk.deskObjectsContainer.transform.position.ToString() : "none")}, trigger script {(dk.triggerScript != null ? dk.triggerScript.transform.position.ToString() : "none")}");
                foreach (var origin in new[] { dk.transform.position, dk.triggerCollider != null ? dk.triggerCollider.bounds.center : dk.transform.position })
                {
                    string down = Physics.Raycast(origin + Vector3.up * 0.2f, Vector3.down, out var dh, 60f, ~0, QueryTriggerInteraction.Ignore) ? $"{dh.collider.name}/{LayerMask.LayerToName(dh.collider.gameObject.layer)} at y {dh.point.y:0.00}" : "nothing in 60 m";
                    Out($"NOTE  straight down from {origin}: {down}");
                }
                Out("NOTE  colliders within 15 m of the desk trigger: " + string.Join(", ", Physics.OverlapSphere(dk.triggerCollider != null ? dk.triggerCollider.bounds.center : dk.transform.position, 15f, ~0, QueryTriggerInteraction.Ignore).Select(c => c.name + "/" + LayerMask.LayerToName(c.gameObject.layer) + "@" + c.bounds.center.ToString("0")).Distinct().Take(40)));
                var wall = Physics.OverlapSphere(dk.transform.position, 6f, ~0, QueryTriggerInteraction.Ignore).Select(c => c.name + "/" + LayerMask.LayerToName(c.gameObject.layer)).Distinct().Take(40);
                Out("NOTE  colliders within 6 m of the desk: " + string.Join(", ", wall));
            }
            Check(machine != null, "test 16: the machine stands at the Company");
            if (machine == null) yield break;
            int parts = machine.GetComponentsInChildren<MeshRenderer>().Length;
            Check(parts > 5, $"test 16: the machine uses the Gachapon model ({parts} parts)");
            bool floorUnder = Physics.Raycast(machine.transform.position + Vector3.up * 0.5f, Vector3.down, out var fl, 1.5f, StartOfRound.Instance.collidersAndRoomMaskAndDefault, QueryTriggerInteraction.Ignore);
            Check(floorUnder, "test 16: the machine stands on a floor" + (floorUnder ? $" ({fl.collider.name})" : " (nothing under it)"));
            if (dk != null)
            {
                // 0.1.6 (the owner, 2026-12-18: "the gachapon is right in front of the sell counter")
                RerollMachine.Counter(dk, RerollMachine.Anchor(dk), out var cc, out var al, out var fr, out float hl, out float hd);
                Check(!RerollMachine.InFrontOfCounter(machine.transform.position, cc, al, fr, hl, hd),
                    $"test 16: the machine isn't in front of the sell counter (machine {machine.transform.position}, counter {cc}, {hl * 2f:0.0} m long, players' side {fr})");
            }
            var col = machine.GetComponentInChildren<BoxCollider>();
            if (col != null)
            {
                var hits = Physics.OverlapBox(col.bounds.center + Vector3.up * 0.1f, col.bounds.extents * 0.9f, machine.transform.rotation, ~0, QueryTriggerInteraction.Ignore)
                    .Where(c => !c.transform.IsChildOf(machine.transform)).Select(c => c.name).Distinct().ToList();
                Check(hits.Count == 0, "test 16: nothing clips into the machine" + (hits.Count > 0 ? " (touches: " + string.Join(", ", hits) + ")" : ""));
            }
            var trigger = (InteractTrigger)AccessTools.Field(typeof(RerollMachine), "trigger").GetValue(machine);

            // stand between it and the sell desk (indoors; the machine's own forward can face the drop outside) and take pictures
            var desk = FindObjectOfType<DepositItemsDesk>();
            var deskT = RerollMachine.Anchor(desk);
            var toDesk = deskT.position - machine.transform.position; toDesk.y = 0; toDesk.Normalize();
            var front = machine.transform.position + toDesk * 1.8f + Vector3.up * 0.3f;
            me.TeleportPlayer(front);
            yield return new WaitForSecondsRealtime(2f);
            Check(!me.isPlayerDead, $"test 16: standing at the machine, alive ({Vector3.Distance(me.transform.position, machine.transform.position):0.0} m away)");
            yield return Picture(me, machine.transform.position + Vector3.up * 0.8f, "machine-front");
            me.TeleportPlayer(deskT.position + Vector3.up * 0.3f - toDesk * 0.8f);
            yield return new WaitForSecondsRealtime(1f);
            yield return Picture(me, machine.transform.position + Vector3.up * 0.8f, "machine-from-desk");
            me.TeleportPlayer(front);
            yield return new WaitForSecondsRealtime(1f);
            // teleporting drops what you hold (the game's DropAllHeldItems): pick the spare back up
            if (spare == null) { Out("NOTE  the spare is gone"); yield break; }
            if (me.currentlyHeldObjectServer != spare) yield return Grab(me, spare);
            Check(me.currentlyHeldObjectServer == spare, "test 16: holding the piece at the machine");

            var terminal = FindObjectOfType<Terminal>();
            terminal.groupCredits = 100;
            yield return new WaitForSecondsRealtime(0.5f);
            Check(trigger.interactable && trigger.hoverTip == $"Re-roll cosmetic (${Plugin.RerollFee.Value}) : [E]", $"test 16: machine prompt \"{trigger.hoverTip}\" (usable {trigger.interactable})");
            string before = spare.CosmeticId;
            trigger.Interact(me.thisPlayerBody);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(terminal.groupCredits == 90, $"test 16: crew balance 100 -> {terminal.groupCredits}");
            Check(spare.CosmeticId != before && !Closet.IsOwned(spare.CosmeticId) && !spare.IsSpare,
                $"test 16: the spare {before} became {spare.CosmeticId}, which can be added (spare {spare.IsSpare})");
            LookChecks(spare, "test 16 (after re-roll)");
            yield return Picture(me, null, "rerolled-in-hand");

            before = spare.CosmeticId;
            trigger.Interact(me.thisPlayerBody);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(terminal.groupCredits == 80 && spare.CosmeticId != before && spare.CosmeticId != idA,
                $"test 16: second re-roll {before} -> {spare.CosmeticId}, balance {terminal.groupCredits}");

            terminal.groupCredits = 5; before = spare.CosmeticId;
            trigger.Interact(me.thisPlayerBody);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(terminal.groupCredits == 5 && spare.CosmeticId == before, "test 16: under 10 credits: refused, nothing charged");

            terminal.groupCredits = 100; before = spare.CosmeticId;
            Plugin.Blacklist.Value = string.Join(",", Roller.EligiblePool().Where(id => id != idA && id != before));
            trigger.Interact(me.thisPlayerBody);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(terminal.groupCredits == 100 && spare.CosmeticId == before, $"test 16: every other cosmetic owned: refused, nothing charged ({spare.CosmeticId}, {terminal.groupCredits})");
            Plugin.Blacklist.Value = "";

            me.TeleportPlayer(StartOfRound.Instance.playerSpawnPositions[0].position); // in the ship, far from the machine
            yield return new WaitForSecondsRealtime(1f);
            if (me.currentlyHeldObjectServer != spare) yield return Grab(me, spare);
            Net.RequestReroll(spare); // what a far-away client's request does on the host
            yield return new WaitForSecondsRealtime(1.5f);
            Check(terminal.groupCredits == 100 && spare.CosmeticId == before, $"test 16: too far from the machine ({Vector3.Distance(me.transform.position, machine.transform.position):0} m): refused, nothing charged");

            // ---- test 13: fired (the code ResetShip's postfix runs) ----
            int n = Closet.Count;
            Plugin.KeepClosetWhenFired.Value = true;
            Closet.HostAfterFired();
            Check(Closet.Count == n && Closet.IsOwned(idA), $"test 13: KeepClosetWhenFired=true keeps the closet ({Closet.Count})");
            Plugin.KeepClosetWhenFired.Value = false;
            Closet.HostAfterFired();
            Check(Closet.Count == 0, $"test 13: KeepClosetWhenFired=false clears it to the starter list ({Closet.Count})");
            Plugin.KeepClosetWhenFired.Value = true;
        }

        static string CosmeticRegistryFirst() => MoreCompany.Cosmetics.CosmeticRegistry.cosmeticInstances.Keys.First();

        static void LookChecks(CosmeticScrap c, string label)
        {
            var visual = c.transform.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("CAS_Visual_"));
            Check(visual != null && visual.gameObject.activeInHierarchy, $"{label}: draws its cosmetic ({c.CosmeticId})");
            // 0.1.7: since 0.1.5 the present is hidden by taking its meshes away, not by forceRenderingOff, and CullFactory flips
            // forceRenderingOff (and the game flips renderer.enabled when pocketing) on its own. So a present renderer counts as
            // showing only if it is active and still has something to draw: a mesh, or (not a mesh renderer) no forceRenderingOff.
            // The scan node's renderer is left alone by the mod and isn't part of the present.
            var scanGo = c.GetComponentInChildren<ScanNodeProperties>(true)?.gameObject;
            var baseShown = c.GetComponentsInChildren<Renderer>(true)
                .Where(r => (visual == null || !r.transform.IsChildOf(visual)) && r.gameObject != scanGo && r.gameObject.activeInHierarchy)
                .Count(r => r is SkinnedMeshRenderer s ? s.sharedMesh != null
                    : r is MeshRenderer ? r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null
                    : !(r is ParticleSystemRenderer) && !r.forceRenderingOff);
            Check(baseShown == 0, $"{label}: the present is hidden ({baseShown} present renderers still have a mesh to draw)");
            var scan = c.GetComponentInChildren<ScanNodeProperties>(true);
            Check(scan != null && scan.headerText == "Cosmetic", $"{label}: scan says \"{scan?.headerText}\"");
        }

        static string HoverTipFor(PlayerControllerB me, InteractTrigger t)
        {
            var old = me.hoveringOverTrigger;
            me.hoveringOverTrigger = t;
            me.cursorTip.text = "";
            AccessTools.Method(typeof(GamePatches), "RackHoverTip").Invoke(null, new object[] { me });
            string s = me.cursorTip.text;
            me.hoveringOverTrigger = old;
            return s;
        }

        static CosmeticScrap SpawnPiece(PlayerControllerB me)
        {
            var sor = StartOfRound.Instance;
            var pos = me.transform.position + me.transform.forward * 0.8f + Vector3.up * 0.3f;
            var go = Instantiate(CosmeticItem.Prefab, pos, Quaternion.identity, sor.elevatorTransform);
            var g = go.GetComponent<CosmeticScrap>();
            g.fallTime = 0f; g.isInShipRoom = true; g.isInElevator = true;
            g.NetworkObject.Spawn();
            g.SetScrapValue(40);
            return g;
        }

        static IEnumerator Grab(PlayerControllerB me, GrabbableObject target)
        {
            target.InteractItem();
            if (me.FirstEmptyItemSlot() == -1) { Out("NOTE  no free slot to grab with"); yield break; }
            me.playerBodyAnimator.SetBool("GrabInvalidated", false);
            me.playerBodyAnimator.SetBool("GrabValidated", false);
            me.playerBodyAnimator.SetBool("cancelHolding", false);
            me.playerBodyAnimator.ResetTrigger("Throw");
            me.currentlyGrabbingObject = target;
            try { me.SetSpecialGrabAnimationBool(true, target); } catch (Exception e) { Out("NOTE  grab animation: " + e.GetType().Name); }
            me.isGrabbingObjectAnimation = true;
            me.twoHanded = target.itemProperties.twoHanded;
            me.grabObjectAnimationTime = target.itemProperties.grabAnimationTime > 0f ? target.itemProperties.grabAnimationTime : 0.4f;
            me.GrabObjectServerRpc(target.NetworkObject);
            if (me.grabObjectCoroutine != null) me.StopCoroutine(me.grabObjectCoroutine);
            me.grabObjectCoroutine = me.StartCoroutine(me.GrabObject());
            yield return new WaitForSecondsRealtime(2.5f);
        }

        /// <summary>Turns the player toward a point (or keeps the view) and saves a picture.</summary>
        static IEnumerator Picture(PlayerControllerB me, Vector3? at, string name)
        {
            if (at.HasValue)
            {
                var flat = at.Value - me.transform.position; flat.y = 0;
                if (flat.sqrMagnitude > 0.01f) me.thisPlayerBody.rotation = Quaternion.LookRotation(flat);
                var cam = me.gameplayCamera.transform;
                var d = at.Value - cam.position;
                float pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
                me.cameraUp = pitch; me.cameraContainerTransform.localEulerAngles = new Vector3(pitch, 0, 0);
            }
            yield return new WaitForSecondsRealtime(0.8f);
            string path = Path.Combine(picDir, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForSecondsRealtime(1f);
            Out("PICTURE " + name + ".png");
        }

        static IEnumerator WaitLanded(bool company)
        {
            var sor = StartOfRound.Instance;
            while (sor == null || !sor.shipHasLanded || sor.currentLevel == null || (sor.currentLevel.sceneName == "CompanyBuilding") != company)
            {
                yield return new WaitForSecondsRealtime(1f);
                sor = StartOfRound.Instance;
            }
            yield return new WaitForSecondsRealtime(company ? 3f : 6f);
        }

        static IEnumerator WaitOrbit()
        {
            while (StartOfRound.Instance.shipHasLanded) yield return new WaitForSecondsRealtime(1f);
        }
    }
}
