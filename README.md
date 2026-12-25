# Cosmetics As Scrap

A Lethal Company (v81) mod for MoreCompany: your cosmetics have to be found before you can wear them in a game. Cosmetics become scrap you bring back to the ship and add to a closet that the whole crew shares.

## What you get
- **Cosmetic** is a new scrap item. Each piece is one specific cosmetic, and looks like it on the floor, in your hand and in your inventory slot.
- **One or two on every moon.** There is one entry in the loot table, so huge cosmetic packs don't crowd out other scrap. A piece's value depends on how many spawn, not on which cosmetic it is.
- **Add it to the closet.** Bring a piece back to the ship, look at the suit rack while holding it and press **E**. It stays in the closet for that save.
- **Wear only what you found.** In game, MoreCompany's cosmetics window lists only what is in the closet. The main-menu window still shows everything, and anything you equipped there appears on you once it is in the closet.
- **A re-roll machine at the Company.** Beside the sell counter. Put a piece in, pay a small fee, and it becomes a cosmetic you don't have yet.
- Cosmetics that aren't in the closet yet stay hidden from everyone, on dead bodies and on Masked too.

## What it needs
- Lethal Company v81 with BepInEx, MoreCompany 1.14.0 and LethalLib.
- **Every player needs this mod.** The host's save holds the closet.

Works with:
- **Lazy Cosmetics** (0.2.1 or newer recommended): a piece loads its cosmetic's model when it is first shown.
- **Company R&D** (0.19.11 or newer): move the re-roll machine with **B**, like its benches.
- **CullFactory**: pieces keep looking like their cosmetic.
- **More Suits** and **TooManySuits**: they work as they are, because this mod adds and moves no suits.
- Mods that hide or replace the suit rack (SuitLocker, suitsTerminal): you add a piece by using it anywhere in the ship.

## Settings
In the BepInEx config file. The host's settings count for spawning and the closet. The ones that matter:
- `TargetPerMoon` (1.5) and `MinPerMoon` (1): how many pieces a moon has.
- `ValuePerMoon` (60): the total value of all pieces on one moon.
- `Blacklist`: cosmetics that never appear.
- `StarterCosmetics`: cosmetics every new save starts with.
- `KeepClosetWhenFired` (on): the closet survives being fired.
- `EnableReroll` (on) and `RerollFee` (10): the re-roll machine and its price.

The full list is in [DESIGN.md](DESIGN.md), section 7.

## Install
Download the zip from [Releases](https://github.com/9-7-8/LC_CosmeticsAsScrap/releases) and import it into your mod manager, or unzip it into your profile folder.

## Known limits
- Made for MoreCompany 1.14.0. Another version of MoreCompany may not work.
- A cosmetic that can't be drawn as an item looks like a purple present.

## Testing
Tested with an automated in-game self-test and with two copies of the game over LAN on one PC. The inventory slot picture, the CullFactory support and the re-roll machine's place beside the counter have not been run in the game yet. Not yet played with a second player.

## Licence and credits
GPL-3.0, see LICENSE.

Re-roll machine model: "Gachapon Machine" by Stephanie V (@Booftus) on Sketchfab (https://sketchfab.com/3d-models/gachapon-machine-ba7dd992be614b3185d24177dde6a127), licensed CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Recoloured to the game's greys, orange and red; resized. See [CREDITS.md](CREDITS.md).

Developers: how it works and the patched game methods are in [DEVELOPERS.md](DEVELOPERS.md).
