# Changelog

## 0.1.1 (2026-12-29)

- Now on PC Game Pass too (game version 1.2).
- Fixed the water zone check: on Game Pass the mod could not hook one of the game's methods, so it did nothing there. It now reads the game's own water mask mark, on Steam too.
- An item that was already inside a dry room below sea level when the mod first saw it, or whose dry room was removed around it, is now treated the way the game treats it.
- If the mod can't work on a game version, its settings page and the log now say so.

Game versions: 1.0, 1.1 and 1.2 on Steam, 1.2 on PC Game Pass. Tested in the game on Steam 1.2.0.0 and Game Pass 1.2.0.0. Steam 1.1.0.0 and 1.0.0.3 were only checked by reference for this version, and 0.9.6.5 is untested.

## 0.1.0 (2026-12-29)

- First version. Needs ModdingToolkit 0.7.0.
- Artifacts and mission items float in deep water instead of vanishing.
- They stay where they are while a player is within 30 m.
- When their area unloads they are kept, and go back to their original place after 5 minutes (1 to 30, in the settings).
- Come within 30 m of an item's original place while nobody is near the item, and it is moved back there.
- A kill barrier no longer destroys them. They are put on solid ground nearby, or sent back.
- The host's game runs it, and only the host needs it.

Game versions: 1.0, 1.1 and 1.2 on Steam.
