# Quasimorph P2P Trading

QuasiTrade (working title) is a mod for [Quasimorph](https://store.steampowered.com/app/2059170) that will let Steam friends trade items between their single-player games.

**Status:** it can't trade real items yet. The mod runs in the game, and you can try the trade screen with a pretend friend. The Steam connection is written but hasn't been tested between two players.

## Roadmap

- [ ] Connect two games through Steam peer-to-peer (written, needs a test with two players)
- [ ] Gift one stack of ammo from ship cargo
- [ ] Two-sided trade window: both players offer, both accept (works with a pretend friend, not over Steam yet)
- [ ] Browse a friend's cargo and ask for items (works with a pretend friend, not over Steam yet)
- [ ] Weapons, armor and other items with condition, ammo and modifications
- [x] Optional settings through [Mod Configuration Menu](https://github.com/Crynano/Mod-Configuration-Menu)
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

## Try the trade screen

You can do this alone. It shows your real cargo, but offers only mark items, so nothing leaves it. Sorting, dragging and splitting do change your cargo, as they do everywhere in the game.

1. Turn on **TEST mode**. With Mod Configuration Menu, it's under **MODS > QuasiTrade** in the main menu. Without it, start the game once, then set `TestMode` to `true` in `%USERPROFILE%\AppData\LocalLow\Magnum Scriptum LTD\Quasimorph_ModConfigs\QuasiTrade\config.json` and restart the game.
2. Load a save. On the main ship view, click **Trade** above Spacecraft, then **Pretend friend**. **F9** opens the trade screen directly.
3. Drag items to **You give**, or Ctrl+click them. Right-click a stack to split it. The **Friend** buttons play the other player.
4. Press **Back** to keep playing. The trade stays open, and the Trade button lights up when something changes.

## Test the connection

1. Both players install the mod and start the game through Steam.
2. Press **F8** at the main menu. The window should say "Ready".
3. One player clicks "Say hello to..." next to the other's name. **CONNECTED** means it worked.

You need to be Steam friends, and neither of you can be set to Invisible or Offline.

If it fails, look for lines starting with `[QuasiTrade]` in
`%USERPROFILE%\AppData\LocalLow\Magnum Scriptum LTD\Quasimorph\Player.log`.
If the mod doesn't appear at all, check that it's enabled in the game's mod list.

## Remove it

Delete the folder `%USERPROFILE%\AppData\LocalLow\Magnum Scriptum LTD\Quasimorph\LocalUserPresets\QuasiTrade_P2PTest`.
