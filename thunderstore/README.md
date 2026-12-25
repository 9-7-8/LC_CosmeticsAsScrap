# Cosmetics As Scrap

**Earn your cosmetics.** Your MoreCompany cosmetics have to be found before you can wear them in a game. Every hat, mask and plushie becomes loot the crew brings home and adds to a shared closet.

## What you get
- **Cosmetic** is a new scrap item. Each piece is one specific cosmetic, and looks like it on the floor, in your hand and in your inventory slot.
- **One or two on every moon.** There is one entry in the loot table, so huge cosmetic packs don't crowd out other scrap. A piece's value depends on how many spawn, not on which cosmetic it is.
- **Add it to the closet.** Bring a piece back to the ship, look at the suit rack while holding it and press **E**. It stays in the closet for that save.
- **Wear only what you found.** In game, MoreCompany's cosmetics window lists only what is in the closet. The main-menu window still shows everything, and anything you equipped there appears on you once it is in the closet.
- **A re-roll machine at the Company.** Beside the sell counter. Put a piece in, pay a small fee, and it becomes a cosmetic you don't have yet. With Company R&D installed, move it with **B** like its benches.
- Cosmetics that aren't in the closet yet stay hidden from everyone, on dead bodies and on Masked too.

## What it needs
- Lethal Company v81, MoreCompany 1.14.0 and LethalLib.
- **Every player needs this mod.** The host's save holds the closet.

## Works with
Lazy Cosmetics (0.2.1 or newer recommended): pieces load their cosmetic's model when they're first shown. CullFactory. More Suits and TooManySuits work as they are, because this mod adds and moves no suits. If a mod hides or replaces the suit rack (SuitLocker, suitsTerminal), you add a piece by using it anywhere in the ship.

## Settings (host)
In the BepInEx config file: how many pieces per moon and the guaranteed minimum, their total value per moon, a blacklist, starter cosmetics for new saves, whether the closet survives being fired (default: it does), and the re-roll fee.

## Testing
Tested with an automated in-game self-test and with two copies of the game over LAN on one PC. The inventory slot picture, the CullFactory support and the re-roll machine's place beside the counter have not been run in the game yet. Not yet played with a second player. Details are on [GitHub](https://github.com/9-7-8/LC_CosmeticsAsScrap/blob/main/DEVELOPERS.md).

## Credits
Re-roll machine model: "Gachapon Machine" by Stephanie V (@Booftus) on Sketchfab (https://sketchfab.com/3d-models/gachapon-machine-ba7dd992be614b3185d24177dde6a127), licensed CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Recoloured to the game's greys, orange and red; resized.

Code: GPL-3.0.
