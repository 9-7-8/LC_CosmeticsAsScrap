# Cosmetics As Scrap (CAS) — working folder

Status: 0.1.4 (2026-12-13). Built and run in game: solo Debug self-test (`--cas-selftest`, 45 checks) and the two-client LAN test (`--cas-lan` with Modpack Builder's lan.py at Gordion: tests 8 and 12, re-roll balance on both terminals, hide flags on both sides; host 11/11, client 12/12). See `TEST-NOTES.md`.

0.1.4 fix: `CosmeticScrap.OnNetworkSpawn` clears hideFlags on every spawned piece. The prefab is a LethalLib clone (`PrefabUtils.ClonePrefab`, HideAndDontSave) and a guest's Netcode-made copies kept that flag, so `FindObjectsOfType` skipped them; `Net`'s late-join id request now reads Netcode's spawned list.

- `research/SURVEY.md` — similar mods, how they work, their complaints, and lessons.
- `research/MORECOMPANY-HOOKS.md` — MoreCompany 1.14.0 internals CAS relies on.
- `DESIGN.md` — the design, with every default marked.
- `src/CosmeticsAsScrap/` — BepInEx project (Plugin, CosmeticItem, CosmeticScrap, Spawning, Roller, Closet, Net, Names, Patches/).
- `thunderstore/` — manifest, README, CHANGELOG.
- `BUILD-AND-TEST.md` — what the laptop needs to do. Queued for the laptop to build and test. Re-roll machine model: Gachapon Machine by Stephanie V (@Booftus), CC BY 4.0, to be recolored.
