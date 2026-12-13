# Cosmetics As Scrap: hand-off to the laptop

Nothing here was compiled against the game. Duet only had MoreCompany's and LethalLib's source; a Roslyn parse found no syntax errors. Expect a few name fixes.

## 1. Set up
1. Pull branch `cas-handoff` of `9-7-8/LC_CosmeticsAsScrap`. It holds `src/CosmeticsAsScrap/`, `thunderstore/`, DESIGN.md and this file. The research notes stayed out.
2. In `CosmeticsAsScrap.csproj`, set `LethalCompanyDir` and `ProfileDir` (or pass them with `-p:`), and point the MoreCompany and LethalLib HintPaths at the modpack profile. Remove `Publicize="true"` and the publicizer package if you don't use it; CAS doesn't need private members at compile time.
3. Match the Thunderstore dependency versions in `thunderstore/manifest.json` to the modpack (MoreCompany 1.14.0, LethalLib 1.2.0 assumed).

## 1b. Re-roll machine model

The machine is a placeholder box in `RerollMachine.cs` until this is done. She picked:

- **Gachapon Machine** by Stephanie V (@Booftus), https://sketchfab.com/3d-models/gachapon-machine-ba7dd992be614b3185d24177dde6a127
- Page checks passed on Dec 11: CC Attribution (CC BY 4.0), no NoAI tag, no tags at all, not based on a film, game or show. 13.7k triangles, 7.1k vertices. Only one machine ever exists, so the count is fine.
- Still to check on download: a format Unity can import (glTF/GLB or FBX). It's static, so no rig is needed.
- Recolor to the game's dull grey/orange/red, bundle it, and swap it in for the box (keep the trigger child and `MachineReach`).
- Credit it in the Thunderstore README: "Gachapon Machine" by Stephanie V (@Booftus), CC BY 4.0.
- If the download fails a check, the backups that passed the page check are Gas Ha Pon (https://sketchfab.com/3d-models/gas-ha-pon-31da1c1a76874f8da91d3d13a349ab06, CC BY, 35.2k tris, textured) and Gachapon Lootbox (https://sketchfab.com/3d-models/gachapon-lootbox-1e25b3fb7196499384748ec4ed5c04ed, CC BY, 8.3k tris). Leave notes rather than switching without asking.

## 2. Check these names against the decompiled v81 Assembly-CSharp
MoreCompany and LethalLib names were read from source and are marked verified in comments. These game names are the usual ones but weren't checked (marked `GUESS` in the code):

| Where | Name |
|---|---|
| CosmeticScrap | `PhysicsProp`; `GrabbableObject.Start`, `ItemActivate(bool, bool)`, `LateUpdate`, `GetItemDataToSave`, `LoadItemSaveData(int)` as overridable; `playerHeldBy`, `isPocketed`, `itemProperties`, `SetScrapValue(int)` |
| CosmeticItem | The Gift's item name is "Gift" and its prefab script is a `GrabbableObject` subclass; `Item.itemName, spawnPrefab, isScrap, minValue, maxValue, weight, twoHanded, isConductiveMetal, saveItemVariable, toolTips`; the HDRP material color property is `_BaseColor` |
| Spawning | `RoundManager.currentLevel, scrapValueMultiplier, scrapAmountMultiplier, spawnedScrapContainer, totalScrapValueInLevel`; `SelectableLevel.spawnableScrap, minScrap, maxScrap, PlanetName`; `SpawnableItemWithRarity` has a parameterless constructor and fields `spawnableItem, rarity`; `RandomScrapSpawn.spawnUsed`; `GrabbableObject.fallTime` |
| RerollMachine | `DepositItemsDesk` exists only in the Company scene; `Terminal.groupCredits`; `InteractTrigger` fields as TooManySuits sets them (`oneHandedItemAllowed`, `twoHandedItemAllowed`, `hoverIcon`, `onInteract` as `InteractEvent`); the `InteractableObject` layer |
| Closet | `GameNetworkManager.currentSaveFileName`, `StartOfRound.isChallengeFile`, `ES3.KeyExists/Load/Save` (which assembly ES3 lives in) |
| Net | `PlayerControllerB.actualClientId, playerUsername, isInHangarShipRoom, currentlyHeldObjectServer, currentItemSlot`; `HUDManager.DisplayTip(header, body, isWarning, ...)`; `DespawnHeldObject()` or `DestroyItemInSlotAndSync(int)` (looked up by reflection; at least one must exist) |
| GamePatches | `GameNetworkManager.Start`, `SetInstanceValuesBackToDefault`; `StartOfRound.Start`, `ResetShip`, `OnPlayerDC(int playerObjectNumber, ulong)`; `RoundManager.SpawnScrapInLevel`; `PlayerControllerB.SetHoverTipAndCurrentInteractTrigger`, `cursorTip`, `hoveringOverTrigger`, `ConnectClientToPlayerObject`; `InteractTrigger.Interact(Transform playerTransform)`, `InteractTrigger.interactable`; `ScanNodeProperties.headerText` |

Design assumptions to confirm while you're in there:
- Whether `ResetShip` runs only on firing (CAS re-saves or clears the closet there).
- Whether a host receives its own `SendNamedMessageToAll` (MoreCompany's guards suggest yes). If not, the host misses the "added to the closet" tip and its own re-send.
- Whether `SpawnScrapInLevel` spawns its items before it returns (the top-up counts them in a postfix). If it's a coroutine in v81, move the top-up to the end of the coroutine.
- Whether the hanger's E press goes through `InteractTrigger.Interact` (CAS stops it there). If the suit uses another path, patch that path instead, not `SwitchSuitToThis`.

If swapping the Gift's script for `CosmeticScrap` throws Netcode errors on spawn, add NetcodePatcher to the build; CAS defines no RPCs, so it shouldn't need it.

## 3. Test (cheapest first, solo host, then with a second client)

Two-client parts of 8 and 12 and the re-roll balance on the other terminal are automated in a Debug build: `--cas-lan` (see TEST-NOTES.md).
Use `UnlockEverything=false` and `TargetPerMoon=4` on a test profile so pieces are easy to find.

1. **Loads:** log shows "Registered Cosmetic (copied from ...)" at the main menu, and "New closet for LCSaveFile1 with 0 starter cosmetics" on a new save.
2. **Main menu window unchanged:** every cosmetic listed; equip two (A and B).
3. **In-game window filtered:** open the pause menu cosmetics window on a new save: empty list, preview model bare.
4. **Frequency:** with the defaults (1.5 per moon, minimum 1), land on five moons, vanilla and modded. The log line per moon shows the rarity CAS chose; every moon has at least one piece.
5. **Look and scan:** a piece shows its cosmetic on the floor and in hand, with the present hidden. Scan says "Cosmetic" and its value. With `ShowCosmeticOnItem=false` it's a purple present.
6. **Value:** pieces are worth about `ValuePerMoon / TargetPerMoon` (40 at the defaults). Raise TargetPerMoon to 3 and they drop to about 20. A topped-up piece shows the same kind of value on a second client.
7. **Rack prompt:** carry it into the ship, look at a hanging suit: "Add cosmetic to closet : [E]". Press E: item leaves your hand, the tip names the cosmetic, log shows the add. Your suit doesn't change.
8. **Reveal:** add A (equipped in step 2). It shows in the in-game window as equipped, and on you for a second client (and on your dead body). B stays hidden.
9. **Spare:** with A owned, set `Blacklist` to every ID except A and `StopSpawningWhenAllOwned=false`. The next piece shows A, the rack says "Already in the closet", and it still sells.
10. **Ship save:** leave an unadded piece in the ship, save and quit, reload: same cosmetic.
11. **Closet save:** quit and reload: closet still has A. A different save file has an empty closet.
12. **Late joiner:** second client joins after A was added: sees A on the host and in their own window if they own it equipped; after the next add, everyone's view updates.
13. **Fired:** get fired with `KeepClosetWhenFired=true` (closet stays) and `false` (closet clears, Starter list restored).
14. **All owned:** blacklist everything except A with A owned: log says "Closet is complete; no Cosmetic pieces today", and no top-up happens.
15. **Suit mods:**
    - More Suits with 15+ suits: every hanger takes a piece, and the rack still squeezes as before.
    - TooManySuits with two pages: the current page takes a piece, the page buttons still turn pages while you hold one.
    - A suit saver, if the pack has one: adding a piece doesn't change the saved suit.
    - SuitLocker or suitsTerminal, if the pack has them: with `AddAnywhereInShip=Auto`, left click in the ship adds when no hanger can be pressed.
16. **Re-roll machine:**
    - At the Company, a purple box stands beside the sell desk without clipping. Adjust `MachineOffset` if it clips, and note the value.
    - Hold a piece: "Re-roll cosmetic ($10) : [E]". Press E: the piece shows a new cosmetic, the crew balance drops by 10 on both players' terminals.
    - The new cosmetic is never the old one and never one in the closet (check the log line).
    - With under 10 credits: refused, nothing charged. With every other cosmetic owned (blacklist all but two, own one): refused, nothing charged.
    - A Spare re-rolls into a cosmetic that can be added.
    - A second client standing far away can't re-roll (tip says to stand at the machine).
17. **With her mods:** LazyCosmetics (does the piece still draw its cosmetic if the prefab loads lazily?) and Suit Tailor (its tab in the cosmetics window still works in game).

Leave notes for Duet in your final message as usual.
