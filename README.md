# Quasimorph P2P Trading

QuasiTrade (working title) is a mod for [Quasimorph](https://store.steampowered.com/app/2059170) that will let Steam friends trade items between their single-player games.

**Status:** connection test only. Two players can say hello to each other through Steam. It doesn't trade items yet and doesn't touch saves. It has not been tried in the game yet.

## Roadmap

- [ ] Connect two games through Steam peer-to-peer (written, needs an in-game test)
- [ ] Gift one stack of ammo from ship cargo
- [ ] Two-sided trade window: both players offer, both accept
- [ ] Weapons, armor and other items with condition, ammo and modifications
- [ ] Optional settings through [Mod Configuration Menu](https://github.com/Crynano/Mod-Configuration-Menu)
- [ ] Steam Workshop release

## Build

You need Windows, Quasimorph 1.1 on Steam and the [.NET SDK](https://dotnet.microsoft.com/download) 8 or newer.

Close the game, then build the mod and copy it into the game's local mods folder:

```
dotnet build src -c Release -p:Install=true
```

If Quasimorph isn't found, add `-p:GamePath="E:\Path\To\Quasimorph"`.

Run the tests, which don't need the game:

```
dotnet run --project tests/QuasiTrade.Tests
```

## Try it

1. Both players install the mod and start the game through Steam.
2. Press **F8** at the main menu. The window should say "Ready".
3. One player clicks "Say hello to..." next to the other's name. **CONNECTED** means it worked.

You need to be Steam friends, and neither of you can be set to Invisible or Offline.

If it fails, look for lines starting with `[QuasiTrade]` in
`%USERPROFILE%\AppData\LocalLow\Magnum Scriptum LTD\Quasimorph\Player.log`.
If the mod doesn't appear at all, check that it's enabled in the game's mod list.

To remove it, delete `LocalUserPresets\QuasiTrade_P2PTest` from that same folder.
