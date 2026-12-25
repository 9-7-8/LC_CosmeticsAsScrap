# Cosmetics As Scrap (CAS) — working folder

Status: 0.1.9 (2026-12-25, code clean-up only, no change in behaviour; builds, not run in the game). 0.1.8 (2026-12-20): the re-roll machine turned 90 degrees. 0.1.7 (2026-12-19, code only). 0.1.6 (2026-12-19, code only). 0.1.5 (2026-12-18, code only). 0.1.4 (2026-12-13) built and run in game: solo Debug self-test (`--cas-selftest`, 45 checks) and the two-client LAN test (`--cas-lan` with Modpack Builder's lan.py at Gordion: tests 8 and 12, re-roll balance on both terminals, hide flags on both sides; host 11/11, client 12/12). See `TEST-NOTES.md`.

0.1.7 (2026-12-19, code only, not run in the game yet): the inventory slot picture (`SlotIcon`). MoreCompany cosmetics have no icon, so each client draws each cosmetic once from the piece's own copy of it: an off-screen orthographic camera (HDRP frame settings: no post-processing, exposure, volumes, custom passes, fog or shadows), the copy's materials swapped for HDRP/Unlit with the same color and texture, drawn on black and on white for alpha, into a 128 px sprite cached per cosmetic id. The piece puts it in the local holder's HUD slot in `LateUpdate` (the game writes `itemProperties.itemIcon` there on every pick-up and slot switch). The shared Item isn't cloned per piece: `SaveItemsInShip` matches `itemProperties` against `allItemsList` by reference, so a per-piece Item would drop the piece from the ship save. Self-test: the present check counts present renderers that still have a mesh (what 0.1.5 takes away), not `forceRenderingOff`, which CullFactory flips; a new check reads the slot sprite.

0.1.6 (2026-12-19, code only, not run in the game yet): the re-roll machine's spot (`RerollMachine.FindSpot`). Until 0.1.5 `MachineOffset` (2.5, 0, 0) was taken in the counter trigger's own axes; on v81 Gordion that trigger's +x points into the building, so the default spot was always blocked (the 2026-12-12 self-test logged it, before Company R&D's stations were involved; those stand about 16 m away by the ship door) and the first fallback, (-2.5, 0, 0), was right in front of the counter. Now `Counter` reads the trigger's box (long side, half depth) and takes as the players' face the one towards the ship (`elevatorTransform`); the machine goes beside the counter, `MachineGap` (new key, default 1.5 m) past either end, 0.7 to 2.5 m out from the counter's face, on the players' floor (within 0.4 m of the floor in front of the counter) with room for it; every spot tried is outside `InFrontOfCounter` (the counter's length plus 1 m each side, out to 4 m). `MachineOffset` is no longer bound. With Company R&D 0.19.11+ (soft dependency `nine78.companyrnd`, `CompanyRnDMove`), the machine is passed to `CompanyRnD.Api.AddMovable("CosmeticsAsScrap.RerollMachine", root, "Re-roll machine")` by reflection, so B moves it and Company R&D's host saves and syncs the spot. Self-test: test 16 checks the machine isn't in front of the counter.

0.1.5 (2026-12-18, code only, not run in the game yet): `CosmeticScrap.SetBaseHidden` hides the present by clearing its `MeshFilter.sharedMesh` (or `SkinnedMeshRenderer.sharedMesh`) on that piece, kept and put back for the fallback, instead of `renderer.forceRenderingOff`. CullFactory 2.1.0 (`GrabbableObjectContents.SetVisible`) sets `forceRenderingOff = !visible` on every renderer of an item each time it refreshes it (start, falling, grab, show/hide) or shows it, so the present came back over the cosmetic. After drawing (or giving up) the piece calls CullFactory's `DynamicObjectsAPI.RefreshGrabbableObjectPosition` by reflection so it lists the cosmetic's renderers and bounds; nothing without CullFactory. `BuildVisual` now logs a warning when the cosmetic isn't registered or its model has no size.

0.1.4 fix: `CosmeticScrap.OnNetworkSpawn` clears hideFlags on every spawned piece. The prefab is a LethalLib clone (`PrefabUtils.ClonePrefab`, HideAndDontSave) and a guest's Netcode-made copies kept that flag, so `FindObjectsOfType` skipped them; `Net`'s late-join id request now reads Netcode's spawned list.

- `research/SURVEY.md` — similar mods, how they work, their complaints, and lessons.
- `research/MORECOMPANY-HOOKS.md` — MoreCompany 1.14.0 internals CAS relies on.
- `DESIGN.md` — the design, with every default marked.
- `src/CosmeticsAsScrap/` — BepInEx project (Plugin, CosmeticItem, CosmeticScrap, Spawning, Roller, Closet, Net, Names, Patches/).
- `thunderstore/` — manifest, README, CHANGELOG.
- `BUILD-AND-TEST.md` — what the laptop needs to do. Queued for the laptop to build and test. Re-roll machine model: Gachapon Machine by Stephanie V (@Booftus), CC BY 4.0, to be recolored.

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
