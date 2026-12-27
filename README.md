# Trade with Players

A mod for [Quasimorph](https://store.steampowered.com/app/2059170) for trading items with other players, between your single-player games.

> **This is an early test version. Trading has hardly been tested between two players, and trade signals not at all.**
> Items really change hands, so use a new save slot, not one you care about. You can also try it alone with a pretend friend.

![The trade screen in Quasimorph: your cargo on the left, and what each side gives on the right](docs/images/trade-screen.png)

*The trade screen in an earlier version. It now shows only the items you chose to trade, instead of your whole cargo.*

## Download

**[Download version 0.3.0](https://github.com/HenryTurbedsky/Quasimorph-P2P-Trading/releases/download/v0.3.0/QuasiTrade-0.3.0.zip)** or see [all versions](https://github.com/HenryTurbedsky/Quasimorph-P2P-Trading/releases).

It used to be called QuasiTrade, so its files and folders still have that name. Version 0.3.0 also still shows it in the game.

**This page describes 0.4.0, which isn't ready to download here yet.** It can't trade with 0.3.0, so you both need the same version. You can also [build it yourself](#build-it-yourself).

You need Quasimorph 1.1 on Steam, on Windows. It isn't public on the Steam Workshop yet.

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

## Choose your items for trade

1. Load a save. On the main ship view, click **Trade** above Spacecraft.
2. Click **Select items for trading**.
3. Click an item to select it, and again to take it out. You can choose up to 40 places' worth, as much as one cargo tab.

Friends you trade with see only these items. They stay in your cargo, but they're locked: they can't be used, equipped, dismantled or split until you take them out. Only your ship's cargo and fridge count, not what your characters carry.

On that page you can also drag items around, and right-click a stack to split it. In your normal cargo, right-click an item and choose **Trade** to do the same.

## Trade with a friend

You both need the same version of the mod and of the game, and to be Steam friends.

1. Both load a save. Use a new save slot.
2. One of you clicks **Trade**, then **Trade with a friend**, then the other's name.
3. The other's Trade button lights up. They click it, then your name under **Ongoing trades**, to say yes and open the trade.
4. When your friend shows as **waiting for you**, click them to open the trade too.
5. Click your items to offer them. Under **Friend's items**, click what you want, and it goes straight into their offer.
6. When both of you press **Accept**, the items swap. New items go where your cargo's tab filters say, and food goes to the fridge.

**Going on a mission?** If you accepted before you left, the trade can still be made. Back on the ship, click **Trade** and open the finished trade to collect your items. You can have several trades open, one with each person.

Changing an offer takes back both accepts. Leaving the screen doesn't. By default you can't accept if the two sides differ by more than 20% in value, so turn off `FairInPrivate` to give gifts. Quest items can't be traded, and neither can items the other game couldn't copy exactly. The mod tells you when that's so.

To check your own items first, load a save, press **F8** and click **Check which of my items can be traded**. It moves nothing.

**Don't close the game while it says "Finishing..."**. That normally takes less than a second. If one game closes right then, one of you could end up with too much or too little. The mod doesn't save the game itself, but remembers a trade until your game has saved it. Every trade is written down in `trades.txt`, next to the [settings file](#settings).

## Meet other players

Trade signals are public places where players see each other's items for trade. Trades are still between two people.

1. Turn on **Allow trade signals** (see [Settings](#settings)) and load a save.
2. Click **Trade**, then **Trade signals**. Join one from the list, type a 4-digit frequency, or start your own.
3. Click a person to see their items. Click the items you'd like, then **Invite to trade**.

Anyone can join a signal, so the frequency isn't a password. Right-click someone to ignore them until you close the game.

## Try it alone

You can do this without a friend. No items change hands, unless you turn on `SwapWithPretendFriends`.

1. Turn on **TEST mode** (see [Settings](#settings)).
2. Load a save and [choose some items for trade](#choose-your-items-for-trade).
3. Click **Trade with a friend**, then a **Pretend friend** to invite them. You can invite several and keep playing. Each one answers differently, and the Trade button lights up when someone accepts.
4. Click a friend who is **ready to trade**. You can have a trade open with each of them.
5. Click an item to offer it, and again to take it back.
6. Open **Friend's items** and click what you want.
7. The three **Friend** buttons play the other player. Press **Accept** when you're happy with the trade.

Press **Back** to keep playing. The trade stays open, and the Trade button lights up when something changes. Invites last 10 minutes. Loading a save or quitting ends them all, and any open trades.

| Mark | Meaning |
|---|---|
| Green frame and arrows | In your cargo: for trade, so it's locked. In a trade: offered. |
| Yellow frame and hand | Asked for |

## Test Steam on your own

Press **F8** and click **Test Steam on my own**. It checks Steam's network, sends a message to yourself, and makes a public room for a few seconds to see if it can be found. It can't show that you can reach a friend.

## Test the connection with a friend

If inviting doesn't work, try this. It only checks that two games can reach each other through Steam. It sends no items.

1. Both of you install the same version of the mod and start the game through Steam. You need to be Steam friends, and neither of you can be set to Invisible or Offline.
2. Both press **F8** at the main menu. Your friend's name should show up within a few seconds.
3. One of you clicks **Say hello to...** next to the other's name. **CONNECTED** means it worked.

This has only been tried once between two players, so [tell us how it went](https://github.com/HenryTurbedsky/Quasimorph-P2P-Trading/issues), even if it worked.

## Settings

With [Mod Configuration Menu](https://github.com/Crynano/Mod-Configuration-Menu), which is optional, they're under **MODS > Trade with Players** in the main menu.

Without it, start the game once with the mod, close it, then edit this file:

```
%USERPROFILE%\AppData\LocalLow\Magnum Scriptum LTD\Quasimorph_ModConfigs\QuasiTrade\config.json
```

| Setting | Default | What it does |
|---|---|---|
| `ShowEntireCargo` | off | Friends you trade with can see your whole cargo, not just your items for trade, and ask for the rest |
| `FairInPrivate` | on | Refuses trades with friends where the two sides differ in value by more than 20% |
| `FairInPublic` | on | The same in trade signals. You also only see and start signals for fair trades |
| `PublicRooms` | off | Allows trade signals. Strangers in them can see your items for trade and invite you |
| `TestMode` | off | Adds the pretend friends |
| `SwapWithPretendFriends` | off | Needs `TestMode`. Trades with pretend friends really swap items, so use a test save. |

## If something goes wrong

- **The mod doesn't load:** check that it's on in the game's mod list, then restart the game.
- **"No answer yet" after an invite:** your friend's game didn't get it, or they have another version of the mod.
- **Your friend isn't in the list:** some people hide which game they play. Click **Show all friends** and invite them anyway. Otherwise check that you're both online in Steam and started the game through Steam.
- **"No answer":** try once more. The first connection can be slow.
- **Anything else:** [open an issue](https://github.com/HenryTurbedsky/Quasimorph-P2P-Trading/issues) with the lines starting with `[QuasiTrade]` from `Player.log`. It's in the `Quasimorph` folder that holds the mod folder. The game replaces that file each time it starts.

## What it sends

The mod uses Steam's own networking and has no server. Your friends get your invites, with your game version. The people you trade with get your items for trade, offers and requests, and only if you turn on `ShowEntireCargo` the rest of your cargo too. People you have an invite, trade or signal with can see when you're on a mission.

Trade signals are public and off by default. If you allow and join one, everyone in it can see your Steam name and picture, your top faction and all your items for trade, and they can invite you to trade. Anyone who searches can see a signal's frequency, labels and who started it. Everyone else is ignored.

The F8 window sends a short hello when you click **Say hello to...**. If you click **Test Steam on my own** there, it also opens a public Steam room for a few seconds to see if it can be found. Nobody can trade or send you anything through it.

## Roadmap

- [x] Trade screen with offers, requests, fair trades and a pretend friend
- [x] Keep playing while a trade is open
- [x] Choose which items are for trade, and lock them
- [x] Connect two games through Steam
- [ ] Trade with friends over Steam, with condition, ammo and uses (worked once between two players)
- [x] Several trades open at once
- [ ] Modified items
- [ ] Trade signals, to meet other players (written, needs a test with two players)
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

## Special thanks

**NBK_RedSpy**, for testing and advice.

This is a fan project, not made or endorsed by Magnum Scriptum.
