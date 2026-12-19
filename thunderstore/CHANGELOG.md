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
