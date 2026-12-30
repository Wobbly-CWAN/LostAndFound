# Lost and Found

A Wobbly Life mod for mission items and museum artifacts. Drop one in the sea and it floats instead of being gone.

## Screenshots

<a href="screenshots/01-lost-and-found.jpg"><img src="screenshots/01-lost-and-found.jpg" width="270" alt="Lost and Found: items that fall in water float and find their way home" title="Lost and Found: items that fall in water float and find their way home"></a>
<a href="screenshots/02-mission-items.jpg"><img src="screenshots/02-mission-items.jpg" width="270" alt="Mission items floating in the water" title="Mission items floating in the water"></a>
<a href="screenshots/03-settings.jpg"><img src="screenshots/03-settings.jpg" width="270" alt="The Lost and Found page in the Mods window" title="The Lost and Found page in the Mods window"></a>

## What you need

- Wobbly Life on Steam (game version 1.0, 1.1 or 1.2) or on PC Game Pass (1.2)
- [ModdingToolkit](https://github.com/Wobbly-CWAN/ModdingToolkit) 0.7.0 or later, with BepInEx 5 on Steam and BepInEx 6 on Game Pass. CWAN installs both for you.

Version 0.1.1 passed its in-game test on Steam 1.2.0.0 and Game Pass 1.2.0.0. For Steam 1.1 and 1.0 it was only checked against the game's code without running it (0.1.0 passed in the game there). Game version 0.9.6.5 is untested.

By hand: unzip the release into `BepInEx/plugins`, so you get `BepInEx/plugins/LostAndFound/LostAndFound.dll`. Game Pass takes the `-IL2CPP` zip.

## Which items

Artifacts, and the things missions hand out or ask you to deliver. Job goods such as pizza, furniture, garbage bags and crops are left to the normal game.

## What happens

**Getting an item back:** it stays while someone is within 30 m of it, and it is back where it was found when you go there, or 5 minutes after everyone has left the area.

- **Water.** An item in deep water isn't deleted. It rises and floats.
- **While someone is near.** With a player within 30 m of it, the item stays where it lies, for as long as you like.
- **When you all leave.** The item is kept when its area unloads, and a 5 minute timer starts. If the area loads again in time, the timer is cancelled and the item is still there. If not, it goes back to where it came from. You can set the time from 1 to 30 minutes.
- **Going to look where you found it.** Come within 30 m of an item's original place while nobody is near the item, and it is moved back there.
- **Kill barriers** (caves, the Void). The item isn't destroyed. It is put on solid ground nearby, or sent back to its original place if there is none.

A line in the message feed tells you when an item went back or was put on solid ground.

## Settings

Open the Mods window and pick **Lost and Found**: a switch for the whole mod and the number of minutes.

## Multiplayer

Only the host needs the mod, and only the host's setting counts. The feed messages show on the host's screen. Online play and split screen haven't been tested yet. Disasters has no Game Pass version, so the two mods haven't been tried together there.

## Known limits

- The timer counts game time. On a PC that runs under 30 frames a second, 5 minutes take longer.
- An item that enters a kill barrier from the side at ground level goes back to its original place, not to the nearest ground.
- Items lying around are lost when you leave the world, as in the normal game.
- "Back where it came from" doesn't know whether you lost an item or put it down on purpose. Leave one in a truck, walk more than 30 m away from it, and it is pulled out when a player comes within 30 m of its original place.
- An item floating just out of reach stays there while someone is within 30 m watching it. Walk away, or go to where you found it.
- An item fished out of the sea that never touched dry ground has no place to go back to. The normal game's rules apply when it would go back.
- With the mod switched off, floating items sink and stay where they are. An item that is already in deep water when you switch the mod on may still vanish.

## Build

```
dotnet build -c Release
dotnet run --project LostAndFound.Tests
dotnet build LostAndFound/LostAndFound.csproj -c Release -t:CwanPack
```

No game files needed. The tests need the .NET SDK 10. The last command makes the release zip in `LostAndFound/bin/cwan/`. `LostAndFoundSelfTest/` is an in-game test for ModdingToolkit's self-test runner and isn't part of the release.

## License

[LGPL-3.0](LICENSE).
