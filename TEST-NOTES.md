# Laptop build and test notes (2026-12-11)

Branch `cas-handoff`. Everything below was built and run on v81 on the laptop. Solo host only: no second client has joined yet.

## Build
- `CosmeticsAsScrap.csproj` now builds against the game's own DLLs plus MoreCompany and LethalLib from a mod-manager profile
  (`-p:GameManaged=... -p:Profile=...`); no NuGet Unity packages. The publicizer stays (only for Assembly-CSharp).
- Only two compile fixes were needed: `NetworkPrefabs` clashed with Unity.Netcode's (now `LethalLib.Modules.NetworkPrefabs`),
  and `SpawnableItemWithRarity` has only the `(Item, int)` constructor in v81. Every other game name marked GUESS exists in v81.
- Every Harmony target was checked against the decompiled v81 Assembly-CSharp; all exist with the expected parameters.
- `DespawnHeldObject()` exists in v81 (the add path uses it). `DestroyItemInSlotAndSync(int)` also exists.
- `Tests/SelfTest.cs` is Debug-only test code (the csproj drops `Tests/` from Release). Run with `--cas-selftest` and the Modpack
  Builder smoke runner: `--mb-moons=Experimentation,Gordion --mb-stay=60`.

## Design assumptions, checked
- `ResetShip` runs only from the firing sequence (`StartOfRound`, after `ResetSavedGameValues`). CAS's re-save there is right.
- `SpawnScrapInLevel` is a plain method; the pieces exist when it returns (the network value sync is a coroutine after it). The
  postfix top-up is right.
- The hanger's E press goes through `InteractTrigger.Interact(Transform)` (PlayerControllerB calls it for both press and hold).
- A host does get its own add result (the host path calls `HandleResult` directly).

## Bugs found and fixed
1. **Lazy Cosmetics:** it registers an empty stand-in until MoreCompany's `ApplyCosmetic` asks for a cosmetic, so a piece copied
   nothing and showed the present. CAS now calls Lazy Cosmetics' `LazyCosmetics.Lazy.EnsureLoaded(string)` (by reflection, the
   same call its own ApplyCosmetic hook makes) before drawing. Without Lazy Cosmetics it does nothing. If a model still can't be
   drawn, CAS now logs a warning instead of silently showing the present.
   *For Lazy Cosmetics:* a public `EnsureLoaded` would be cleaner than reflection on an internal method.
2. **Cosmetic IDs with commas and spaces:** real IDs in the pack include `SpookyFingas,BongoCat` and ` hgg.naruto.mask.tobi`
   (leading space). The comma lists (Blacklist, StarterCosmetics) couldn't name them. Lists now read a run of parts that spell a
   registered ID as that one ID, and IDs are compared with outer spaces ignored.
3. **Re-roll machine placement:** in v81 the `DepositItemsDesk` component's own transform is in mid-air, about 55 m from the
   counter, with no floor under it; the machine stood over the void (a player walking to it falls). CAS now anchors to the desk's
   `triggerCollider` (the counter), and tries `MachineOffset` first, then spots on each side at 1.8 to 3.5 m, taking the first
   with a floor under it and room for the machine. On vanilla Gordion the default offset is blocked; it stands at (-2.5, 0, 0),
   3 m from the counter.

## Re-roll machine model (section 1b)
- "Gachapon Machine" by Stephanie V (@Booftus), CC BY 4.0. Download: FBX 602 kB, no textures, no rig; 18 meshes, 13.6k triangles.
- Bundle: meshes only, built by a Unity 2022.3.62 editor script (kept out of the repo, local). Each material slot gets one of four
  colours (grey, dark grey, dull orange, dull red) from its original colour; CAS paints them with copies of the present's HDRP
  material at runtime, so no shader goes in the bundle. Scaled to 1.6 m. One box collider. The bundle is embedded in the DLL.
- Credit added to the Thunderstore README, CREDITS.md and DESIGN.md.
- The pictures from the test are close-ups in the Company's dark room; the colours need a look in game.

## Tests (BUILD-AND-TEST.md section 3)
Full pack (Extermination Company Modpack copy, 346 mods): tests 1 and 4 passed on five moons (Experimentation, Assurance, Vow,
Gorgonzola, Dreck), at least one piece each, value about 40, no CAS errors. Longer runs on the full pack stalled the laptop for lack
of memory, so the self-test ran on a light profile: Core essentials, Blame Finder, CAS, Lazy Cosmetics, Suit Tailor,
SuitSaver, More Suits, TooManySuits, TrinMore Suits and six cosmetic packs (37 mods). Final run: 45 checks, all passed.

| Test | Result |
|---|---|
| 1 Loads | Pass (registered; new closet with 0 starters) |
| 2 Main menu window | Not run (needs hands) |
| 3 In-game window filtered | Partly: the filter's own check (unowned = not owned in a lobby) passes; the window itself not looked at |
| 4 Frequency | Pass (5 moons, 2 modded; top-up works) |
| 5 Look and scan | Pass (cosmetic drawn, present hidden, scan "Cosmetic"; on floor, in hand and after a re-roll). `ShowCosmeticOnItem=false` not run |
| 6 Value | Pass at defaults (30 to 49). TargetPerMoon=3 not run |
| 7 Rack prompt | Pass (prompt text, item leaves the hand, closet +1, suit unchanged) |
| 8 Reveal | Closet side passes; the cosmetic showing on players needs a second client |
| 9 Spare | Pass (rolls the owned one, "Already in the closet", refused, still worth money) |
| 10 Ship save | The save number round trip passes; a real save-quit-reload not run |
| 11 Closet save | Pass (in the save file; another save file has none) |
| 12 Late joiner | Not run (needs a second client) |
| 13 Fired | Pass for the code the ResetShip postfix runs (keep / clear); a real firing not run |
| 14 All owned | Pass (closet complete; the spawn code places none) |
| 15 Suit mods | More Suits + TooManySuits + SuitSaver installed: the hanger press works and the suit didn't change. Paging and 15+ hangers not looked at |
| 16 Re-roll machine | Pass: stands on the floor, nothing clips, prompt, $10 charged (100 -> 90 -> 80), never the old one or an owned one, refused under 10 credits, refused when nothing is left, refused from 32 m |
| 17 Her mods | Lazy Cosmetics: pass (fixed). Suit Tailor loaded without errors; its tab not looked at |

## 0.1.1 re-test (2026-12-12)
Debug build, solo, light profile (Core essentials, Blame Finder, Lazy Cosmetics 0.2.1, two cosmetic packs: TooManyHats and
Atomic's Cosmetics), `--cas-selftest --mb-moons=Experimentation,Gordion --mb-stay=60`: **45 passed, 0 failed**, no errors from
Cosmetics As Scrap or Lazy Cosmetics. The log says "Lazy Cosmetics 0.2.1 found (its public Api)", and Lazy Cosmetics loaded
each piece's cosmetic on first show (74-180 ms), then let go of the 6 only looked at. Lines: `test-logs/2026-12-12-0.1.1/`.

## Not yet known
- Anything with a second client (8, 12, the re-roll balance on the other terminal, the "added to the closet" tip for others).
  Automated since 2026-12-13 (Debug only, not run yet): `Tests/LanTest.cs`, flag `--cas-lan`, on both copies of Modpack Builder's
  LAN harness: `python -I tools/smoketest/lan.py run MP-<profile> <out> --cas-lan --mb-moon=Gordion --mb-lan-nodie`. Host: wears
  A and B, racks A before the client joins, B after; at the Company re-rolls one piece and leaves one for the client. Client: at
  join sees A on the host and nothing unowned; after B's add sees B; sees the host's re-roll on its terminal, then re-rolls its own.
  Lines `CASL FACT/PASS/FAIL/SKIP` in each LogOutput.log (and BepInEx/cas-lan.txt), last `CASL RESULT PASSED|FAILED: ...`.
  Needs 4+ plain cosmetics (a cosmetic pack). Not covered: the cosmetic on the host's dead body (the LAN host doesn't die),
  the in-game window and the tip text (by eye).
- The inventory slot icon shows a present, not the cosmetic.
- Company R&D offers a piece as research material ("Research this!"); harmless, but worth a decision.
- The HUD showed 0 lb while holding a piece after the test's scripted grab; the weight formula is right (1 + 4/105). Check by hand.

## Guests: pieces kept the prefab's HideAndDontSave (fixed on main 2026-12-13, not released yet)
The LAN run showed a guest's spawned pieces with HideFlags.HideAndDontSave (the LethalLib clone's flag, kept by Netcode's
instantiation), so FindObjectsOfType (other mods, and our late-join id request) skipped them. `CosmeticScrap.OnNetworkSpawn` now
clears the flags on every spawned copy; `Net` asks ids from Netcode's spawned list. `--cas-lan` checks hide flags on both sides.
