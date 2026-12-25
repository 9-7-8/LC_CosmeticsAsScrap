## 0.1.9
- Code clean-up; no change in behaviour.

## 0.1.8
- The re-roll (Gachapon) machine at the Company is turned 90 degrees to its own left. A machine you already moved with Company R&D keeps the spot you gave it.

## 0.1.7
Released as a pre-release on 2026-12-19.
- A piece now has its own picture in your inventory slot: the cosmetic it rolled, instead of the wrapped present. Each player's game draws each cosmetic's picture once, off screen, the first time it sees that cosmetic on a piece (the log says "made <cosmetic>'s slot icon"), and keeps it for the session. Nothing extra goes over the network. A piece that shows the present (cosmetic unknown, or `ShowCosmeticOnItem=false`) keeps the present's picture.
- Debug self-test: the "present is hidden" check now looks for what really draws the present (a renderer that still has its mesh), the way the present has been hidden since 0.1.5. It no longer fails because CullFactory or the game switched a renderer flag. A new check looks at the inventory slot picture.

## 0.1.6 (not released; code only, not run in the game yet)
- The re-roll machine at the Company no longer stands in front of the sell counter. It now stands beside the counter, `MachineGap` metres (1.5 by default) past its end, and none of the spots it tries are in front of the counter. The old `MachineOffset` setting is no longer used.
- With Company R&D 0.19.11 or newer, the machine can be moved with B like Company R&D's benches. The host keeps the new spot and every player sees the machine there, on later visits too.

## 0.1.5 (not released; code only, not run in the game yet)
- With CullFactory, pieces show their cosmetic instead of the present. The present was hidden with the same renderer switch CullFactory uses to cull items, so CullFactory turned it back on whenever it showed or refreshed the piece, and the present covered the small cosmetic. The present is now hidden by taking its mesh away on that piece (put back if the cosmetic can't be drawn), and CullFactory is told when a piece's cosmetic is drawn, so it culls the piece by the cosmetic too.
- The log now says when a piece shows the present because its cosmetic isn't known on that game or its model has no size.

## 0.1.4
- Guests: Cosmetic pieces are now normal objects in a guest's game. Before, a guest's copies stayed hidden from anything that searches the world for items (other mods' scanners, sell-all and loot counters, and Cosmetics As Scrap's own catch-up when joining), so those could miss rolled pieces on guests.

## 0.1.3
- Same as 0.1.2 (icon added); released again so the GitHub tag points at the code the zip is built from.

## 0.1.2
- Icon added.

## 0.1.1
- Lazy Cosmetics: pieces now load their cosmetic's model through Lazy Cosmetics' public `Api.EnsureLoaded` (0.2.1 and newer); older Lazy Cosmetics versions still work through their internal call, with a log line asking to update. A Lazy Cosmetics that offers neither is now logged instead of failing silently.

## 0.1.0
- First draft. Untested.
