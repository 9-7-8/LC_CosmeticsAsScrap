// Debug builds only (the csproj drops Tests/ from Release). Solo-host self-test, started with --cas-selftest,
// run alongside the Modpack Builder smoke runner's tour: --mb-moons=Experimentation,Vow,Company --mb-stay=100.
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
            Check(natural != null, "test 4: a Cosmetic piece spawned on the moon and resolved");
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

            // ---- moon 2: no pieces when the closet is complete ----
            yield return WaitOrbit();
            yield return WaitLanded(false);
            Out("Moon 2: " + sor.currentLevel.PlanetName);
            yield return new WaitForSecondsRealtime(5f);
            int onMoon = FindObjectsOfType<CosmeticScrap>().Count(c => c != spare);
            Check(onMoon == 0, $"test 14: no Cosmetic pieces spawned ({onMoon}); look for \"Closet is complete\" in the log");
            Plugin.Blacklist.Value = "";

            // ---- the Company: the re-roll machine ----
            yield return WaitOrbit();
            yield return WaitLanded(true);
            Out("Company: " + sor.currentLevel.PlanetName);
            for (float t = 0; t < 15 && RerollMachine.Current == null; t += 1f) yield return new WaitForSecondsRealtime(1f);
            var machine = RerollMachine.Current;
            Check(machine != null, "test 16: the machine stands at the Company");
            if (machine == null) yield break;
            int parts = machine.GetComponentsInChildren<MeshRenderer>().Length;
            Check(parts > 5, $"test 16: the machine uses the Gachapon model ({parts} parts)");
            var col = machine.GetComponentInChildren<BoxCollider>();
            if (col != null)
            {
                var hits = Physics.OverlapBox(col.bounds.center + Vector3.up * 0.1f, col.bounds.extents * 0.9f, machine.transform.rotation, ~0, QueryTriggerInteraction.Ignore)
                    .Where(c => !c.transform.IsChildOf(machine.transform)).Select(c => c.name).Distinct().ToList();
                Check(hits.Count == 0, "test 16: nothing clips into the machine" + (hits.Count > 0 ? " (touches: " + string.Join(", ", hits) + ")" : ""));
            }
            var trigger = (InteractTrigger)AccessTools.Field(typeof(RerollMachine), "trigger").GetValue(machine);

            // stand in front of it and take pictures
            var front = machine.transform.position + machine.transform.forward * 2.2f;
            me.TeleportPlayer(front);
            yield return new WaitForSecondsRealtime(1f);
            yield return Picture(me, machine.transform.position + Vector3.up * 0.8f, "machine-front");
            me.TeleportPlayer(machine.transform.position - machine.transform.right * 3f + machine.transform.forward * 1.5f);
            yield return new WaitForSecondsRealtime(1f);
            yield return Picture(me, machine.transform.position + Vector3.up * 0.8f, "machine-side");
            me.TeleportPlayer(front);
            yield return new WaitForSecondsRealtime(1f);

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

            me.TeleportPlayer(machine.transform.position + machine.transform.forward * 10f);
            yield return new WaitForSecondsRealtime(1f);
            Net.RequestReroll(spare); // what a far-away client's request does on the host
            yield return new WaitForSecondsRealtime(1.5f);
            Check(terminal.groupCredits == 100 && spare.CosmeticId == before, "test 16: too far from the machine: refused, nothing charged");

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
            var baseShown = c.GetComponentsInChildren<Renderer>(true).Where(r => visual == null || !r.transform.IsChildOf(visual)).Count(r => !r.forceRenderingOff);
            Check(baseShown == 0, $"{label}: the present is hidden ({baseShown} present renderers showing)");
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
