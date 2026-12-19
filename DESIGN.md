# Cosmetics As Scrap (CAS) — design

Lethal Company v81, BepInEx 5, MoreCompany 1.14.0, LethalLib. Thunderstore author `9_7_8`, GitHub org `9-7-8`. Plugin GUID `9_7_8.CosmeticsAsScrap`.

Revision 3 (Dec 11): a re-roll machine at the Company (section 3b). Revision 2 (Dec 11): her six changes. "Cosmetic" everywhere; about 1.5 per moon with at least one guaranteed, and value set by frequency; the cosmetic's own model with a recolored present as fallback; scan text "Cosmetic"; equal chances in the pool; and the rack works alongside More Suits and the other suit mods.

## The idea (her spec)

Every MoreCompany cosmetic becomes something you find on moons. There is **one** "Cosmetic" scrap item in the loot table. Once the map has generated, each piece decides which cosmetic it is. You carry it back to the ship, look at the suit rack while holding it, and press **E** to add it to the closet. That is permanent and can't be undone. Only cosmetics in the closet show in MoreCompany's in-game cosmetic window. The main-menu window still shows everything, and anything already equipped there appears on you as soon as it is closeted on that save.

Marked **[default]** below: choices her spec left open, with the default I picked. All are config options unless noted.

## 1. The Cosmetic scrap item

**One loot-table entry.** CAS registers a single item, "Cosmetic", with LethalLib (`Items.RegisterScrap(item, 1, LevelTypes.All)`). A modpack with 2,000 cosmetics still adds one row to each moon's scrap table.

**How often [default about 1.5 per moon, at least 1].** Her rule: generally at least one on every moon. A fixed rarity can't do that, because moons have very different scrap tables (vanilla and modded). So the host sets the rarity fresh on each moon, just before scrap spawns:

- Each scrap slot picks an item by weight, so the expected number of pieces is `N × r / (S + r)`, where N is the moon's average scrap count (`(minScrap + maxScrap) / 2 × scrapAmountMultiplier`) and S is the total rarity of everything else on the table. Solving for a target T gives `r = T × S / (N − T)`.
- `TargetPerMoon` **[default 1.5]** is T. At 1.5, a moon with no piece happens about one day in five.
- `MinPerMoon` **[default 1]** closes that gap: if fewer pieces spawned, CAS places the missing ones at unused vanilla scrap spots, worth the same as any other piece. 0 turns it off.
- The table is put back exactly as it was after spawning, even if something errors.
- A moon whose table LethalLib didn't reach gets the entry for that day only.

**Value is set by frequency, never by which cosmetic it is.** `ValuePerMoon` **[default 60 credits]** is what all pieces on a moon are worth together on average, so one piece averages `ValuePerMoon / TargetPerMoon` (40 at the defaults) with `ValueSpread` **[default ±25%]**. Raise TargetPerMoon and each piece gets cheaper; lower it and each gets dearer. The range is converted through the game's scrap multiplier on each moon.

- Weight **[default 4 lb]**, one-handed, conducts no electricity.
- Selling at the Company is allowed **[default]**; that just loses the cosmetic, like selling any scrap.

**Look.** On the ground and in hand, every client draws the **actual cosmetic** it rolled (the hat on the floor, the backpack in your hand), scaled to `ItemVisualSize` **[default 0.4 m]**. The item itself is a runtime copy of the vanilla **Gift** (present) **[default]**, recolored to `PresentColor` **[default purple #7B4FD6]** so it can't pass for a real Gift. That present is what you see:

- before the piece has rolled,
- when the client doesn't have that cosmetic's pack,
- when a cosmetic can't be drawn off a player,
- when `ShowCosmeticOnItem` is off.

The present's collider stays, so pieces are easy to grab. No Unity asset bundle is needed.

**Scan text.** Always "Cosmetic", with the value underneath as usual. Pieces have no unique names. The one place a cosmetic's name appears is the tip when someone adds it ("Sam added a cosmetic to the closet: Tophat"), so people know what to look for in the MoreCompany window. That name is built from the ID (`suit_tailor_hat` → "Suit Tailor Hat"). It's easy to drop if she'd rather.

## 2. How a piece resolves

The host decides, one frame after the piece spawns, so it covers scrap from map generation, CAS's own top-up, other mods and debug spawns. It then tells everyone.

1. **Pool** = every cosmetic in MoreCompany's registry on the host,
   - minus the blacklist **[default empty; `*` wildcards allowed]**,
   - minus cosmetics already in this save's closet,
   - minus cosmetics another spawned piece has already rolled **[default on]**, so one day doesn't give you three Top Hats.
2. **Equal chances.** Every cosmetic left in the pool is equally likely. There are no per-cosmetic weights.
3. If removing the duplicates leaves nothing, a duplicate is allowed before a Spare.
4. **Everything owned** (pool empty):
   - **[default]** pieces stop spawning, and the top-up stops too.
   - If one still appears (another mod spawned it), it becomes a **Spare**: shows an owned cosmetic, sells for its value, can't be added.
5. **Saved in the ship.** Pieces left in the ship keep their cosmetic across reloads using the game's per-item save slot (`Item.saveItemVariable`): the ID is stored as a 32-bit FNV-1a hash and matched back against the registry on load. If no cosmetic matches (its pack was removed), the piece re-rolls.

## 3. Adding to the closet

**Where:** the suit rack. While you hold a piece and look at any hanging suit, the hover text changes from "Change: <suit>" to "Add cosmetic to closet : [E]" (or "Already in the closet"), and E adds it instead of changing suits. **[default: a tap, no hold]**.

**How CAS takes over E.** It stops the hanger's InteractTrigger only while you hold a piece, rather than patching `UnlockableSuit.SwitchSuitToThis`. Mods that save or sync suits by patching SwitchSuitToThis therefore never see a fake suit change.

**Fallback:** `AddAnywhereInShip` **[default Auto]**: using the item (left click) anywhere inside the ship adds it.

- Auto turns this on only when no hanger in the ship can be pressed, which is what happens with mods that hide or replace the rack (SuitLocker, suitsTerminal with its rack hidden).
- On always allows it. Off never does.
- The host checks the same rule.

**What happens:**
1. Your game asks the host, naming the item.
2. The host checks:
   - the item exists, is resolved and is held by you,
   - you are inside the ship,
   - it isn't a Spare and the cosmetic isn't already closeted,
   - it came from the rack, or adding anywhere is allowed.
3. If any check fails, you see why ("Already in the closet", "Bring it inside the ship first") and keep the item.
4. If all pass:
   - The host adds the cosmetic to the closet, writes the save at once, marks that piece as a Spare, and tells everyone.
   - Your game removes the item from your hand. If removal ever fails, the piece stays as a Spare, so it can't be added twice.
5. Everyone sees the tip.

**Permanent:** nothing in CAS removes a closet entry. The host can only clear it by deleting the save, or by turning off `KeepClosetWhenFired` (see 6).

## 3b. The re-roll machine

Her addition: at the Company, put a piece in, pay a small fee, and get a different cosmetic out. With thousands of cosmetics in a pack, this gives players a better shot at the ones they want, and gives people who aren't selling something to do on Gordion.

**Rule.** The new cosmetic is never the one put in and never one already in the closet. Where possible it's also not one another piece in the world already rolled. If nothing qualifies, the machine refuses and charges nothing.

- **Fee [default 10 credits]**, taken from the crew's shared balance. The host checks the balance first; not enough means no re-roll.
- **Any piece can go in**, Spares included, so a duplicate becomes something new.
- **The value stays the same**, because value comes from how often pieces spawn, not from the cosmetic.
- **In place [default]:** the piece in your hand changes into the new cosmetic. Once there's a real machine model, it can drop the new piece out of a chute instead; that needs a networked spawn, so it waits for the model.
- **Where:** beside the Company sell counter, `MachineGap` **[default 1.5 m past the counter's end]**, never in front of it (0.1.6; until 0.1.5 `MachineOffset`). With Company R&D 0.19.11+, players move it with B and Company R&D keeps the spot for everyone. Every player builds the same machine locally when the Company loads, so it needs no network object. The host only accepts a re-roll from someone within `MachineReach` **[default 3 m]**.
- **Look:** "Gachapon Machine" by Stephanie V (@Booftus), CC BY 4.0, recoloured to dull grey, orange and red and resized to 1.6 m (`MachineModel.cs`). If the model fails to load, a box in the present's purple stands in.
- **Prompt:** "Re-roll cosmetic ($10) : [E]" while holding a piece; "Hold a cosmetic to re-roll it" otherwise.
- **Messages:** `CAS_RerollRequest` (client → host), `CAS_Rerolled` (host → all: piece, new cosmetic, new crew balance), `CAS_RerollResult` (host → requester, on refusal). The new balance rides in `CAS_Rerolled` so every player's terminal agrees.

## 4. What the closet changes

**In-game cosmetic window** (the MoreCompany button in the pause menu): lists only closeted cosmetics. Equipping and unequipping closeted ones works as before and changes your normal MoreCompany selection.

**In-game preview model** in that window: shows only your equipped and closeted cosmetics.

**Main-menu window:** unchanged. It lists everything, and you can equip anything there.

**On your character in game:** you wear the cosmetics that are both equipped (in either window) and closeted on this save.

- Equipped but unowned ones are hidden for everyone, including on your dead body and on a Masked copying you.
- The moment one is closeted, it appears on everyone who had it equipped, with no re-equip needed.

How this works with MoreCompany's sync:
- MoreCompany sends each player's full equipped list to the host, and the host relays it unchanged.
- CAS doesn't touch that list or your saved selection. Instead, every machine filters at the one place MoreCompany applies cosmetics to a player (`UpdateCosmeticsForPlayer`), and keeps the unfiltered list.
- When the closet changes:
  - each machine re-applies every player from the unfiltered lists,
  - each player re-sends their own list once. That re-send fixes late joiners, whose first copy of other players came from the host already filtered.

**All players need CAS.** A player without it would see everyone's unowned cosmetics and couldn't add anything. In a Thunderstore modpack that's automatic.

## 5. Sync between host and clients

CAS uses Netcode named messages, as MoreCompany does, so no NetcodePatcher step is needed. All messages start with `CAS_`. Protocol version 3.

| Message | Direction | Payload |
|---|---|---|
| `CAS_Hello` | client → host | protocol version (byte) |
| `CAS_Closet` | host → one client, or all | protocol version, then every closeted ID in one string |
| `CAS_ClosetAdded` | host → all | ID, name of the player who added it |
| `CAS_ItemIdRequest` | client → host | network object ID |
| `CAS_ItemId` | host → one or all | network object ID, cosmetic ID, spare flag, value (−1 unless CAS placed the piece itself) |
| `CAS_AddRequest` | client → host | network object ID, came-from-rack flag |
| `CAS_AddResult` | host → requester | network object ID, result code |
| `CAS_RerollRequest` | client → host | network object ID |
| `CAS_Rerolled` | host → all | network object ID, new cosmetic ID, crew credits after the fee |
| `CAS_RerollResult` | host → requester | network object ID, result code |

- **Joining (late joiners included):**
  - When a client's player object connects, it registers its handlers and sends `CAS_Hello`. The host answers with the whole closet.
  - Each piece asks for its own cosmetic when it appears on that client. If the host hasn't resolved it yet, the host's broadcast arrives when it does.
- **Top-up values:** the game syncs scrap values in one message before CAS's top-up runs, so a topped-up piece's value travels in `CAS_ItemId`.
- **Until the closet arrives,** a client treats the closet as empty: unowned cosmetics stay hidden rather than flashing on and off.
- **Big closets:** anything over 1300 bytes goes `ReliableFragmentedSequenced`, the same fix MoreCompany needed in 1.11.0. Two thousand IDs is roughly 40 KB in one message.
- **Version mismatch:** both sides send a protocol byte; a mismatch is logged as a warning and shown once as a tip, instead of failing silently.

## 6. Saving

- The closet belongs to the **host's save file**: an ES3 key `CAS_Closet` (string array) in `GameNetworkManager.currentSaveFileName`. Each save has its own closet; clients store nothing.
- Written the moment something is added, not at the end of the day, so quitting before the day ends can't lose it.
- **New save:** starts with `StarterCosmetics` **[default empty]**, a list of IDs every new save owns.
- **Fired (game over):** `KeepClosetWhenFired` **[default on]**. She called adding "permanent, irreversible", so the closet survives firing like a hard-won collection. Turn it off for a roguelike run that resets everything.
- **Challenge moon:** the closet lives in memory only and is never written.
- **Removed packs:** IDs that no longer exist stay in the save (so reinstalling the pack brings them back) but are ignored.
- **Host debug:** `UnlockEverything` **[default off]** treats every cosmetic as owned without writing the save, for testing.

## 7. Config

`BepInEx/config/9_7_8.CosmeticsAsScrap.cfg`. Everything except `[Client]` is decided by the host.

| Section | Key | Default | Meaning |
|---|---|---|---|
| Spawning | TargetPerMoon | 1.5 | Average pieces per moon; rarity is worked out per moon |
| Spawning | MinPerMoon | 1 | Top up to this many; 0 is off |
| Spawning | ValuePerMoon | 60 | Average value of all pieces on a moon together |
| Spawning | ValueSpread | 0.25 | ± range around the average piece value |
| Spawning | WeightPounds | 4 | Carry weight |
| Spawning | StopSpawningWhenAllOwned | true | No pieces once everything eligible is closeted |
| Spawning | BaseItem | Gift | Vanilla scrap whose prefab the item copies |
| Rolling | Blacklist | "" | IDs never rolled, `*` wildcards |
| Rolling | AvoidDuplicatesInCirculation | true | Don't roll a cosmetic another live piece already has |
| Closet | KeepClosetWhenFired | true | Keep the closet after a game over |
| Closet | StarterCosmetics | "" | IDs every new save starts with |
| Closet | AddAnywhereInShip | Auto | Left click inside the ship also adds (Auto: only when no hanger can be pressed) |
| Closet | UnlockEverything | false | Debug: everything counts as owned |
| Reroll | EnableReroll | true | Re-roll machine at the Company |
| Reroll | RerollFee | 10 | Credits per re-roll |
| Reroll | MachineGap | 1.5 | Metres past the end of the sell counter, on the players' side (every player should match; 0.1.6, replaces MachineOffset) |
| Reroll | MachineReach | 3 | How close you must stand, in metres |
| Client | ShowCosmeticOnItem | true | Draw the cosmetic as the item |
| Client | ItemVisualSize | 0.4 | Largest side of the drawn cosmetic, in metres |
| Client | PresentColor | #7B4FD6 | Color of the fallback present |

## 8. Edge cases

| Case | What happens |
|---|---|
| Player dies holding a piece | Drops like any scrap; whoever picks it up can add it |
| Ship leaves with a piece on the moon | Lost like other scrap |
| Two players add the same cosmetic at once | Host handles requests in order; the second gets "Already in the closet" and keeps a Spare |
| Host has a pack a client lacks | Client sees the present, can still add it; the cosmetic just never shows for them |
| Client has a pack the host lacks | Never rolls, so never owned; hidden in game |
| Cosmetic disabled in MoreCompany's config | Not in the registry, so never rolled or shown |
| In-game window opened with nothing owned | Empty list (MoreCompany's own empty state) |
| Closet changes while the window is open | Window and preview rebuild |
| Item resolves before the closet loads on the host | Host loads the closet at StartOfRound start, before scrap spawns; a piece that still resolves early may roll something owned and becomes a Spare |
| Tiny moon (scrap count at or below TargetPerMoon) | Rarity is set high so pieces fill much of the table; MinPerMoon still applies |
| Moon with no free scrap spots | Top-up reuses a used spot; with no spots at all it logs and skips |
| LazyCosmetics (ours) | It registers empty stand-ins until a cosmetic is first used. CAS calls its public `LazyCosmetics.Api.EnsureLoaded(id)` (0.2.1+) before drawing a piece, falling back to the internal `Lazy.EnsureLoaded` on 0.1.0/0.2.0 (`CosmeticScrap.cs`, `FindLazyEnsure`) |
| Suit Tailor (hers) | Its tab in the MoreCompany window should be unaffected; test together |
| Re-roll with nothing unowned left | Refused, no fee |
| Two players re-roll at once | Host handles them in order; each pays and checks the balance separately |
| Machine clips a wall in a modded Company | Change MachineGap, or move it with B (Company R&D 0.19.11+) |
| Mixed CAS versions | Warning tip, then best effort |

## 9. Suit mods and the rack

CAS adds, moves, hides and removes **no** suits. It never patches `StartOfRound.PositionSuitsOnRack` or `UnlockableSuit.SwitchSuitToThis`, and never touches the unlockables list. While someone holds a piece, it intercepts E only on hangers the game still lets them press.

| Mod | What it does to the rack (from its source or changelog) | With CAS |
|---|---|---|
| More Suits (x753) | Adds suits to `unlockablesList` in `StartOfRound.Start`; replaces `PositionSuitsOnRack` to squeeze up to 20 onto the rack. No interaction patches. | Its hangers are real `UnlockableSuit`s, so every one works for adding. Nothing overlaps. |
| TooManySuits (Verity, 2.0.4) | Pages real hangers by switching off their renderers, colliders and InteractTrigger; adds its own page buttons as separate InteractTriggers. | Hangers on the current page work. Its page buttons aren't suits, so CAS leaves them alone. Auto mode stays off because the current page is pressable. |
| SuitLocker | Moves suits into a locker. | Works if the suits are still pressable hangers; otherwise Auto switches to add-anywhere. |
| suitsTerminal | Can hide the rack and change suits from the terminal. | Auto switches to add-anywhere if the hangers are switched off. If it only moves them out of reach, set AddAnywhereInShip to On. |
| Mods that save the worn suit (they patch SwitchSuitToThis) | — | Untouched, because CAS stops the press before SwitchSuitToThis runs. |

The laptop's test list includes More Suits, and TooManySuits with two pages.

## 10. Conflicts with what the survey found

- Y4NGZUpgrades also gates MoreCompany cosmetics in game. Running both would hide a cosmetic unless both say it's owned. Not worth handling unless she uses it.
- Y4NGZ and Bitencola reset on firing; CAS keeps by default. That's a deliberate difference, and it's one config line.

## 11. Not in v1

- A terminal command listing the closet (TooManyEmotes #190 shows that custom terminal commands upset translation mods, so leave it out unless asked).
- Rarity tiers per pack.
- A real Unity model for the present (the recolored Gift stands in).
- A real machine model and a chute that drops the new piece (she's finding a model).
