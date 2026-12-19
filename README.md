# Cosmetics As Scrap (CAS) — working folder

Status: 0.1.5 (2026-12-18, code only). 0.1.4 (2026-12-13) built and run in game: solo Debug self-test (`--cas-selftest`, 45 checks) and the two-client LAN test (`--cas-lan` with Modpack Builder's lan.py at Gordion: tests 8 and 12, re-roll balance on both terminals, hide flags on both sides; host 11/11, client 12/12). See `TEST-NOTES.md`.

0.1.5 (2026-12-18, code only, not run in the game yet): `CosmeticScrap.SetBaseHidden` hides the present by clearing its `MeshFilter.sharedMesh` (or `SkinnedMeshRenderer.sharedMesh`) on that piece, kept and put back for the fallback, instead of `renderer.forceRenderingOff`. CullFactory 2.1.0 (`GrabbableObjectContents.SetVisible`) sets `forceRenderingOff = !visible` on every renderer of an item each time it refreshes it (start, falling, grab, show/hide) or shows it, so the present came back over the cosmetic. After drawing (or giving up) the piece calls CullFactory's `DynamicObjectsAPI.RefreshGrabbableObjectPosition` by reflection so it lists the cosmetic's renderers and bounds; nothing without CullFactory. `BuildVisual` now logs a warning when the cosmetic isn't registered or its model has no size.

0.1.4 fix: `CosmeticScrap.OnNetworkSpawn` clears hideFlags on every spawned piece. The prefab is a LethalLib clone (`PrefabUtils.ClonePrefab`, HideAndDontSave) and a guest's Netcode-made copies kept that flag, so `FindObjectsOfType` skipped them; `Net`'s late-join id request now reads Netcode's spawned list.

- `research/SURVEY.md` — similar mods, how they work, their complaints, and lessons.
- `research/MORECOMPANY-HOOKS.md` — MoreCompany 1.14.0 internals CAS relies on.
- `DESIGN.md` — the design, with every default marked.
- `src/CosmeticsAsScrap/` — BepInEx project (Plugin, CosmeticItem, CosmeticScrap, Spawning, Roller, Closet, Net, Names, Patches/).
- `thunderstore/` — manifest, README, CHANGELOG.
- `BUILD-AND-TEST.md` — what the laptop needs to do. Queued for the laptop to build and test. Re-roll machine model: Gachapon Machine by Stephanie V (@Booftus), CC BY 4.0, to be recolored.
