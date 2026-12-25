# Cosmetics As Scrap: developer notes

The player page is [README.md](README.md). Changes by version are in [thunderstore/CHANGELOG.md](thunderstore/CHANGELOG.md).

## Where things are
- [DESIGN.md](DESIGN.md): the design, with every default marked, and the full settings list (section 7).
- [BUILD-AND-TEST.md](BUILD-AND-TEST.md): the hand-off notes for building and testing.
- [TEST-NOTES.md](TEST-NOTES.md): what was built and run in the game, and what was found.
- `src/CosmeticsAsScrap/`: the BepInEx project (Plugin, CosmeticItem, CosmeticScrap, Spawning, Roller, Closet, Net, Names, RerollMachine, MachineModel, SlotIcon, CompanyRnDMove, `Patches/`).
- `thunderstore/`: manifest, README, CHANGELOG.
- `tools/package_release.py`: makes the release zip and checks it.

## Notes on the code
- **Spawned pieces:** `CosmeticScrap.OnNetworkSpawn` clears hideFlags on every spawned piece. The prefab is a LethalLib clone (`PrefabUtils.ClonePrefab`, HideAndDontSave) and a guest's Netcode-made copies would keep that flag, so `FindObjectsOfType` would skip them. `Net`'s late-join id request reads Netcode's spawned list.
- **Hiding the present:** `CosmeticScrap.SetBaseHidden` hides the base item's model by clearing its `MeshFilter.sharedMesh` (or `SkinnedMeshRenderer.sharedMesh`) on that piece, kept and put back for the fallback. It doesn't use `renderer.forceRenderingOff`: CullFactory 2.1.0 (`GrabbableObjectContents.SetVisible`) sets `forceRenderingOff = !visible` on every renderer of an item each time it refreshes or shows it, which would bring the present back over the cosmetic. After drawing (or giving up) the piece calls CullFactory's `DynamicObjectsAPI.RefreshGrabbableObjectPosition` by reflection so it lists the cosmetic's renderers and bounds; nothing without CullFactory. `BuildVisual` logs a warning when the cosmetic isn't registered or its model has no size.
- **The re-roll machine's spot (`RerollMachine.FindSpot`):** `Counter` reads the sell counter trigger's box (long side, half depth) and takes as the players' face the one towards the ship (`elevatorTransform`). The machine goes beside the counter, `MachineGap` (default 1.5 m) past either end, 0.7 to 2.5 m out from the counter's face, on the players' floor (within 0.4 m of the floor in front of the counter) with room for it; every spot tried is outside `InFrontOfCounter` (the counter's length plus 1 m each side, out to 4 m). With Company R&D 0.19.11+ (soft dependency `nine78.companyrnd`, `CompanyRnDMove`), the machine is passed to `CompanyRnD.Api.AddMovable("CosmeticsAsScrap.RerollMachine", root, "Re-roll machine")` by reflection, so B moves it and Company R&D's host saves and syncs the spot.
- **The inventory slot picture (`SlotIcon`):** MoreCompany cosmetics have no icon, so each client draws each cosmetic once from the piece's own copy of it: an off-screen orthographic camera (HDRP frame settings: no post-processing, exposure, volumes, custom passes, fog or shadows), the copy's materials swapped for HDRP/Unlit with the same color and texture, drawn on black and on white for alpha, into a 128 px sprite cached per cosmetic id. The piece puts it in the local holder's HUD slot in `LateUpdate` (the game writes `itemProperties.itemIcon` there on every pick-up and slot switch). The shared Item isn't cloned per piece: `SaveItemsInShip` matches `itemProperties` against `allItemsList` by reference, so a per-piece Item would drop the piece from the ship save.

## Patched methods

All Harmony patches are in `src/CosmeticsAsScrap/Patches/`. Only one can skip the original.

| Type::Method | Patch | Why |
|---|---|---|
| `GameNetworkManager::Start` | postfix | The main menu: builds and registers the Cosmetic item before any lobby starts |
| `PlayerControllerB::ConnectClientToPlayerObject` | postfix | Registers the `CAS_` named messages (the hook MoreCompany uses for its own) |
| `GameNetworkManager::SetInstanceValuesBackToDefault` | postfix | Unregisters them and forgets the closet when the lobby ends |
| `StartOfRound::Start` | postfix | The host reads the closet from the save file |
| `StartOfRound::ResetShip` | postfix | Fired: the host re-saves or clears the closet (`KeepClosetWhenFired`) and sends it to everyone |
| `RoundManager::SpawnScrapInLevel` | prefix, postfix, finalizer | Sets the item's rarity and value for this moon; tops up to `MinPerMoon`; puts the moon's scrap table back even if spawning threw |
| `PlayerControllerB::SetHoverTipAndCurrentInteractTrigger` | postfix | While holding a piece, a suit hanger's prompt reads "Add cosmetic to closet" |
| `InteractTrigger::Interact` | prefix, skips the original only for the local player holding a piece at a suit hanger | E on a hanger adds the piece and changes no suit |
| `StartOfRound::OnPlayerDC` | postfix | Forgets the cosmetics list of the player who left |
| `MoreCompany.CosmeticSyncPatch::UpdateCosmeticsForPlayer` (MoreCompany 1.14.0) | prefix | In a lobby, a player's cosmetics are cut down to those in the closet (players, bodies, Masked) |
| `MoreCompany.Cosmetics.CosmeticRegistry::PopulateCosmetics` | prefix, finalizer | The in-game cosmetics window lists only closeted cosmetics; the full registry is put back afterwards |
| `MoreCompany.Cosmetics.CosmeticRegistry::UpdateCosmeticsOnDisplayGuy` | prefix, finalizer | The in-game preview model wears only closeted cosmetics; the player's own selection is put back afterwards |

`CosmeticScrap` (the item's script) overrides `PhysicsProp`'s `OnNetworkSpawn`, `Start`, `LateUpdate`, `ItemActivate`, `GetItemDataToSave` and `LoadItemSaveData`. Soft dependencies found by GUID, no patches: Lazy Cosmetics (`Api.EnsureLoaded`), CullFactory (`DynamicObjectsAPI.RefreshGrabbableObjectPosition`), Company R&D (`Api.AddMovable`).

## Testing
Debug builds carry a self-test (`Tests/`, never in a Release build): `--cas-selftest` solo, and `--cas-lan` for two copies over LAN with Modpack Builder's `lan.py`. Version 0.1.4 was run in the game on 2026-12-13: the solo self-test (45 checks) and the two-client LAN test at Gordion (tests 8 and 12, re-roll balance on both terminals, hide flags on both sides; host 11 of 11, client 12 of 12). The mesh-clearing hide and CullFactory call, the machine's spot and Company R&D move, and the slot picture build but haven't been run in the game yet. The self-test's present check counts present renderers that still have a mesh; test 16 checks the machine isn't in front of the counter; one check reads the slot sprite. Details: [TEST-NOTES.md](TEST-NOTES.md).
