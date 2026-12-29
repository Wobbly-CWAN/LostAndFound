# Changelog

## 0.1.1 (unreleased)

- On PC Game Pass the water part could not hook the game, so the mod did nothing there. It now reads the game's own water mask mark instead of patching that method. Not yet tested in the game on Game Pass.
- An item that was already inside a dry room below sea level when the mod first saw it, or whose dry room was removed around it, is now treated the way the game treats it.
- If the mod can't work on a game version, its settings page and the log now say so.

## 0.1.0 (2026-12-29)

- First version. Needs ModdingToolkit 0.7.0.
- Artifacts and mission items float in deep water instead of vanishing.
- They stay where they are while a player is within 30 m.
- When their area unloads they are kept, and go back to their original place after 5 minutes (1 to 30, in the settings).
- Come within 30 m of an item's original place while nobody is near the item, and it is moved back there.
- A kill barrier no longer destroys them. They are put on solid ground nearby, or sent back.
- The host's game runs it, and only the host needs it.

Game versions: 1.0, 1.1 and 1.2 on Steam.
