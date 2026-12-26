# QuasiTrade

A mod for [Quasimorph](https://store.steampowered.com/app/2059170) that will let Steam friends trade items between their single-player games. The name is a working title.

> **This is an early test version. You can't trade with real players yet.**
> You can try the whole trade screen with a pretend friend, and help test the Steam connection between two games.

![The trade screen in Quasimorph: your cargo on the left, and what each side gives on the right](docs/images/trade-screen.png)

*The trade screen in the game, trying a trade with the pretend friend. Items with a green frame and arrows are the ones on offer.*

## Download

**[Download QuasiTrade 0.1.1](https://github.com/HenryTurbedsky/Quasimorph-P2P-Trading/releases/download/v0.1.1/QuasiTrade-0.1.1.zip)** or see [all versions](https://github.com/HenryTurbedsky/Quasimorph-P2P-Trading/releases).

You need Quasimorph 1.1 on Steam, on Windows. It isn't on the Steam Workshop yet.

## Install

1. Download the zip and unzip it.
2. Put the `QuasiTrade` folder in Quasimorph's mod folder:
   ```
   %USERPROFILE%\AppData\LocalLow\Magnum Scriptum LTD\Quasimorph\LocalUserPresets
   ```
3. Start the game and press **F8** at the main menu. If a window opens and says "Ready", it's working.

**Can't find the mod folder?** Windows hides it. Copy the line above into the address bar of any File Explorer window. If Windows says it doesn't exist, leave off `\LocalUserPresets`, then make a folder with that name there.

**To update**, close the game and replace the folder with the new one. If you had version 0.1.0, delete its `QuasiTrade_P2PTest` folder, or the mod will run twice.

**To remove it**, close the game and delete the folder. Your settings are kept separately, in the file shown under [Settings](#settings).

## Try the trade screen

You can do this alone. No items change hands, but it shows your real cargo, and sorting, dragging and splitting there really do rearrange it. Use a new save slot to be safe.

1. Turn on **TEST mode** (see [Settings](#settings)).
2. Load a save. On the main ship view, click **Trade** above Spacecraft, then **Pretend friend**.
3. Drag items to **You give**, or Ctrl+click them. Right-click a stack to split it. Click an item under **You give** to take it back.
4. Open **Friend's cargo** and click items to ask for them.
5. The three **Friend** buttons play the other player. Press **Accept** when you're happy with the trade.

Press **Back** to keep playing. The trade stays open, and the Trade button lights up when something changes. It ends if you load a save or quit.

| Mark | Meaning |
|---|---|
| Green frame and arrows | Offered. You can't use it elsewhere until you take it back. |
| Yellow frame and hand | Asked for |

## Test the connection with a friend

This only checks that two games can reach each other through Steam. It sends no items.

1. Both of you install the same version of the mod and start the game through Steam. You need to be Steam friends, and neither of you can be set to Invisible or Offline.
2. Both press **F8** at the main menu. Your friend's name should show up within a few seconds.
3. One of you clicks **Say hello to...** next to the other's name. **CONNECTED** means it worked.

This hasn't been tried between two players yet, so [tell us how it went](https://github.com/HenryTurbedsky/Quasimorph-P2P-Trading/issues), even if it worked.

## Settings

With [Mod Configuration Menu](https://github.com/Crynano/Mod-Configuration-Menu), which is optional, they're under **MODS > QuasiTrade** in the main menu.

Without it, start the game once with the mod, close it, then edit this file:

```
%USERPROFILE%\AppData\LocalLow\Magnum Scriptum LTD\Quasimorph_ModConfigs\QuasiTrade\config.json
```

| Setting | Default | What it does |
|---|---|---|
| `TestMode` | off | Adds the pretend friend |
| `ShareCargo` | on | The player you trade with can see your cargo and ask for items |
| `FairInPrivate` | off | Refuses trades where the two sides differ in value by more than 20%. Also covers the pretend friend |
| `FairInPublic` | on | The same for public rooms, which aren't built yet |
| `PublicRooms` | off | Allows public rooms, which aren't built yet |

## If something goes wrong

- **The mod doesn't load:** check that it's on in the game's mod list, then restart the game.
- **Your friend isn't in the list:** check that you're both online in Steam and started the game through Steam.
- **"No answer":** try once more. The first connection can be slow.
- **Anything else:** [open an issue](https://github.com/HenryTurbedsky/Quasimorph-P2P-Trading/issues) with the lines starting with `[QuasiTrade]` from `Player.log`. It's in the `Quasimorph` folder that holds the mod folder. The game replaces that file each time it starts.

## What it sends

The mod uses Steam's own networking and has no server. For now it only sends a short hello, with your game version, to a friend when you click **Say hello to...**, and answers hellos from your Steam friends. It ignores everyone else.

## Roadmap

- [x] Trade screen with offers, requests, fair trades and a pretend friend
- [x] Keep playing while a trade is open
- [ ] Connect two games through Steam (written, needs a test with two players)
- [ ] Give a friend one stack of ammo
- [ ] Trade with friends over Steam
- [ ] Weapons, armor and other items with condition, ammo and modifications
- [ ] Trade rooms, private by default
- [ ] Steam Workshop release

## Build it yourself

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

What we know about the game's code is in [docs/game-notes.md](docs/game-notes.md).

This is a fan project, not made or endorsed by Magnum Scriptum.
