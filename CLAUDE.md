# Quasimorph P2P Trading: notes for Claude

Trade with Players is a Quasimorph mod for trading items between two single-player games over Steam peer-to-peer.
README.md has the roadmap and build commands. docs/game-notes.md has what we know about the game's code.

## Decisions so far

- **What matters most (the user, 2026-12-26): each player's own experience, not the game's economy.** Nobody should lose something they traded for, get stuck, or wait for the other. Items shouldn't be doubled in normal play, but never guard against that for crashes, lost connections and the like. If one player's game glitches and they simply keep their own items, that's fine.
- Both players must have accepted the same offers, but they don't have to swap at the same time. Someone who accepted and then went on a mission gets their items when they open the finished trade in the hub, back on the ship. The other player has theirs right away.
- Peer-to-peer through Steam only. A third-party server was considered and put aside. It would only be needed for offline trades or a public marketplace.
- Players can invite several friends and keep playing. Invites last 10 minutes. No screen opens by itself: the Trade button lights up. When one player opens the trade, the other's side starts in the background, so both see each other's items right away. Inviting someone goes back to the hub.
- Only Steam friends can contact the player, plus the people in the trade signal they're in, and people they had an invite or trade with since the game started. Strangers have message and invite limits, never see the entire cargo, and can be ignored until the game closes. Trade rooms are called trade signals in the game: a Steam lobby where people see each other, with trades still between two people. Signals that players start are always public (the user's decision, 2026-12-26), and need the `PublicRooms` setting, which is on by default since 2026-12-26 (the user's decision). Existing settings files keep what they had. Trades between friends outside a signal count as private.
- Offering, accepting and collecting only happen on the ship. A trade the player already accepted can be made while they're on a mission. Accepting during a mission isn't built.
- "Only fair trades" protects a player's own save: they can't accept if the two sides differ by more than 20% (smaller side against larger), using the prices in their own game. A difference under 30 is fine too, unless one side is worth 0. Don't mention that second part to players. On by default everywhere, also between friends (the user's decision, 2026-12-26), so gifts need the setting turned off. The switch when starting a signal starts on fair only too. A room can also be locked to fair trades when it's made. The lock binds everyone in it, can't change later, and shows in the public room list, which can filter by it. We don't try to detect items made with console commands.
- Players put up to 40 cells of items (8x5, like a cargo tab) up for trade, on the "Select items for trading" page (a click selects) or with right-click, Trade in the normal cargo. On that page items can be moved but not used, and there's no trash can. Only cargo and fridge items count, never a character's or a container's. Friends see only those. On the trade screen the player also sees the rest of their own cargo, on more tabs, and a click there puts an item up for trade and in the offer. The items are locked in the cargo, and the player can change their order. `ShowEntireCargo`, off by default, shows friends the rest too.
- Clicking a friend's item for trade puts it straight in their offer. From the rest of their cargo it's only a request. Any change to an offer takes back both accepts.
- After a trade, only what both gave is left on screen, in the middle, with the other's picture and name and "Trade made with" above it, and New trade and Close trade under it. No message line there after a real trade, only for problems and tests.
- Being on a mission shows as "On a mission" to people the player has an invite, trade or signal with.
- A trade closes by itself when the other player quits or goes to the main menu (their game says goodbye), or after 30 seconds without hearing from them. While trades, invites or a signal are open, our game keeps running when minimised, or it would look gone to the others.
- Taking an item out of the items for trade also takes it out of an open offer.
- Ongoing trades say Invited, Wants to trade, Waiting for you or Waiting for them. It's our turn if they accepted, if we offer nothing, or if both offered and nobody accepted.
- Several trades can be open at once, one with each person, even with the same items. The first to finish wins, and the item leaves the other offers. `ItemClaims` makes sure two trades never swap the same item.
- Agreed but not built: their picture, name and top faction's icon on the trade screen.
- Trade signals: a 4-digit trade frequency (not a password), labels from the game's item types and factions, "looking for" up to 3, all of everyone's items for trade (the user found 3 too few), and clicking a person only shows them: a separate button starts the trade, and clicking items first marks what to ask for, "Broadcast by" with a faction icon, a button for Steam's own friend request window. No chat, because of moderation. With fair trades only on, don't even show the option, and only show fair signals. A friend's private invite does show, even if it isn't for fair trades only. Orbits and ship upgrades may come later.
- MCM (Mod Configuration Menu) is optional, so players don't need it installed. We keep settings in our own file and only link to MCM if it's there.
- Everything with the pretend friend is behind TEST mode, a setting that's off by default. `SwapWithPretendFriends` ("Trade items with fake players", also off) makes those trades really swap items, through the same code as a real trade, and then counts the cargo. It doesn't test Steam, the messages or the other player's side.
- Players pick a friend in the game's own UI: a Trade button above Spacecraft on the ship view, then a list of Steam friends in the game.
- The mod is called "Trade with Players" (the user's decision, 2026-12-26). It was QuasiTrade before, and the code, files, settings folder and `UniqueModName` keep that name on purpose, so nobody loses settings or runs the mod twice. The repository is Quasimorph-P2P-Trading, and it is public.

## Where things stand

- The mod loads in game version 1.1.625.
- On 2026-12-26 the F8 window, the hello test and the Steam self-test were removed for the public release (the user's decision). `SteamStart` took over connecting to Steam. The user tried that build in the game, and its log shows a test trade that was counted exactly right. Results below that mention them are from before.
- The mod went public on 2026-12-26: Workshop id 3864182089, version 0.4.0 without the F8 window. Update it with `mod_updateworkshopitem 3864182089` and `dist/QuasiTrade`. The user wrote the final page text. `workshop/description.txt` is a copy, so keep them the same. The page must not link to our GitHub, says the mod is in development, asks for bugs in the comments, thanks NBK_RedSpy, and doesn't explain settings or what has been tested. TEST mode and `SwapWithPretendFriends` stay off by default.
- A friends-only test item is on the Workshop: id 3863979487, titled TESTING. It's replaced by the public item. See "Publishing to the Workshop" in docs/game-notes.md.
- The solo Steam test ran in the game on 2026-12-26. Steam lets this game connect players, its relays can be reached, and a public room can be made and found by a search. A hello to ourselves arrived and was read correctly, but Steam also reported the link failed (code 0), so no reply came back. Probably because both ends are the same player. Not proven.
- On 2026-12-26 a hello from another player (NBK_RedSpy) arrived in Henry's game, and Henry's log says "CONNECTED: nbk_redspy answered in 751 ms". So two players can reach each other through Steam, both ways.
- Real trading is written (0.2.0, protocol 2): invites, shared cargo, offers, requests, the swap and saving. It has passed the tests with a fake network. Alone, the swap itself worked (see below), and on 2026-12-26 the first real trade worked: Henry gave nbk_redspy 5 stacks and got 1 (it's in Henry's `trades.txt`). Whether nbk_redspy's side was right too wasn't reported. 0.1.1 can't talk to it, so testers need the new version.
- On 2026-12-26 the F8 button "Check which of my items can be traded" ran on Henry's cargo. Everything could be traded except quest items, as intended.
- NBK_RedSpy is thanked in the README and on the Workshop pages, for testing and advice. Keep that.
- Up to 0.2.0, the trade screen worked in the game with one pretend friend, on the real cargo with dragging. 0.3.0 replaced that with clicking pictures of items for trade.
- An open trade survives closing the screen and going on missions, but not the main menu, loading a save or quitting. Leaving the screen keeps the player's accept (the user's decision): only a change or their own click takes it back. So a trade can be made while they're on another screen or on a mission. Offered items are reserved on the game's own screens. The user tried this build and said it works, but didn't report on missions or loading a save separately.
- On 2026-12-26 a test trade with a pretend friend really swapped 5 items for others in the game, and the cargo was counted exactly right afterwards. So removing, making and saving items works on one side.
- The user wants no message line or hints under the friend list, and no instructions at the bottom of the signal screens. Only real problems and news go there. What happened goes at the right of the friend's row.
- Inviting several people is built with four pretend friends who answer differently. The user hasn't reported on it yet.
- 0.2.1 adds "Show all friends", because Steam hides the game of friends with private game details. Inviting such a friend hasn't been tried. We don't quietly ask all friends whether they're playing, because that would tell on people who hide it.
- 0.3.0 went out on 2026-12-26: on GitHub as a pre-release, and on the TESTING Workshop item (the user ran the update).
- 0.3.0 adds the hub, items for trade, right-click Trade and the locks. The user has used the hub, selecting items and a pretend trade in the game. Not tried with a second player. README and Workshop texts describe it. The README's screenshot is still an old one.
- While testing 0.3.0, the user saw a trade stay open after the other player closed their game. Fixed in 0.4.0, and tested with the fake network only.
- The user also reported many things not refreshing in 0.3.0. 0.4.0 fixes what was found in the code (stale offers and item pictures, screens frozen under a menu, a minimised game that doesn't answer). Not confirmed in the game.
- 0.4.0 went to the TESTING Workshop item on 2026-12-26 (the user ran the update). It has no GitHub download yet. New in it: several trades at once, and trade signals. The user has looked at an earlier build of it: the signal, maker, trade and result screens alone in TEST mode, with a real test swap that was counted exactly right. Built after that, so not seen in the game: the accept that stays when leaving the trade screen, the finished trade's picture and name, the new box titles and the ready stars. No signal has been tried between two players. It uses protocol 3, so it can't trade with 0.3.0: both players need 0.4.0.
- On 2026-12-26 the README and Workshop texts were updated for 0.4.0, including what people in a trade signal can see. The README now sends players to the Workshop. 0.4.0 has no GitHub download.
- TEST mode adds two pretend signals, 0001 (any trades, hidden while FairInPublic is on) and 0002 (fair only).
- Built on 2026-12-26 and only tested with the fake network, installed the same day but NOT seen in the game yet: collecting trades after a mission (`Pickups`), no more saving right after a trade, items changed in ship projects can't be traded, and the locks for "transfer to station", "take all" and shift-click in missions. Food getting a day older no longer takes back the accepts.
- To try collecting alone: TEST mode with `SwapWithPretendFriends`, accept a trade where the pretend friend offers something, leave the trade screen and start a mission. The pretend friend accepts within about 20 seconds.
- Also built and installed on 2026-12-26, but NOT seen in the game yet: items for trade don't count as materials for crafting, ship projects, upgrades, rituals and Reload, traded items follow the tab filters and food goes to the fridge, and sorting keeps items for trade out of the recycling tab. See "Second look at the game's code" in docs/game-notes.md.
- On 2026-12-26 the user's game froze twice at the start with this build, right after the list of mods in the log, before our hooks. The same build then started fine 5 out of 5 times without a window. Later that day it also loaded normally for the user, with nothing changed. Cause not found. If it freezes again, leave it open and look at the process.
- On 2026-12-26 four test trades with pretend friends, all on the ship, swapped in the game with that build. One was logged as "went wrong", but that was a false alarm: materials have "uses" too, which the game ignores (only `IsUsable` items count). Fixed in the code along with uses going negative when giving part of a stack, tested outside the game. Installed the same day with fair trades on by default and no marking of your own items in a signal. The user tried that build and said it works. The game's log shows no trade or mission in that session, so collecting after a mission is still untried.
- Next: look at 0.4.0 in the game, and trade with two players again.

## Code map

- `src/Plugin.cs`: entry point, called by the game after configs load
- `src/SteamStart.cs`: connects trades and signals to Steam, and collects messages every frame
- `src/TradeButton.cs`: the Trade button on the ship view, a copy of the Spacecraft button
- `src/HubScreen.cs`: where the Trade button leads. Ongoing trades on the left, items for trade on the right
- `src/SelectScreen.cs`: the page to select items for trading. The only one of our screens that shows the real cargo and allows dragging
- `src/TradeItems.cs`: the items for trade in this save, their locks, and our file that remembers them. Must never move an item
- `src/TradeSelection.cs`: which items are for trade and their places in the grid. Tested, no game types
- `src/TradeTurn.cs`: whose turn it is in a trade. Tested, no game types
- `src/TradeMenu.cs`: our commands in the game's right-click menu
- `src/FriendScreen.cs`: the list of friends to invite, plus the pretend friends in TEST mode
- `src/InviteList.cs`: who was invited, who invited us and who accepted, with time limits. Tested, no game types
- `src/Invites.cs`: open invites to and from friends, their news and pop-ups
- `src/PretendFriends.cs`: the pretend friends' names and how each answers an invite
- `src/SteamFriendList.cs`: which Steam friends are in the game
- `src/SteamPictures.cs`: Steam profile pictures for the friend list
- `src/PlayerName.cs`: makes Steam names safe to show. Tested, no game types
- `src/TradeSession.cs`: the open trades and the pretend friend. They live apart from the screen, so the player can play on. Must never move an item
- `src/RemoteTrade.cs`: the part of TradeSession for real friends, up to the moment the trade is made
- `src/TradeLink.cs`: keeps both games' trades the same, and makes sure both accepted the same offers. Tested, no game types
- `src/Pickups.cs`: trades that were made, until the player has the items and the game saved them. `Collect` is the only place where items change hands
- `src/PickupBook.cs`: the rules and the file for that. Tested, no game types
- `src/TradeWire.cs`: turns offers, requests and cargo into bytes and checks what arrives. Tested, no game types
- `src/TradeNetwork.cs`: passes messages between Steam, the invites and the open trades, and decides who may contact the player
- `src/StackCodec.cs`: describes an item for the other game, makes a new one from a description, and checks nothing gets lost
- `src/TradeRecords.cs`: writes every trade to `trades.txt`, for players to read
- `src/TradeKeeper.cs`: runs the open trades and the signal every frame, and frames offered items on the game's cargo screens
- `src/ItemGuard.cs`: Harmony hooks that lock items for trade, keep their stacks from merging, stop pictures from being dragged, and add to the right-click menu
- `src/MaterialGuard.cs`: Harmony hooks that hide items for trade from crafting, ship projects, upgrades, rituals and Reload
- `src/HiddenItems.cs`: takes items out of lists for a moment and puts them back. Tested, no game types
- `src/TradeScreen.cs`: draws the trade and handles clicks. Extends the game's cargo screen class, but only shows pictures
- `src/ReadyStar.cs`: the star beside each offer. Filled when that player accepted, an outline when not
- `src/TradeOffer.cs`: which stacks a player offers and how many, following changes in the cargo. Tested, no game types
- `src/TradeScreenBuilder.cs`: builds our screens, panels, buttons and text from copies of the game's cargo screen
- `src/FairTrade.cs`: is a trade about even in value? Tested, no game types
- `src/ItemClaims.cs`: lets only one open trade swap an item. Tested, no game types
- `src/Signals.cs`: the trade signal the player is in, signals they're invited to, searching, and the pretend ones
- `src/SignalInfo.cs`: a signal's frequency, rules and labels as texts on the lobby, and checks them. Also typing a frequency and picking labels. Tested, no game types
- `src/SignalNames.cs`: names of labels, and faction icons, from the game
- `src/SignalListScreen.cs`, `src/SignalMakerScreen.cs`, `src/SignalScreen.cs`: find a signal, start one, and the one the player is in
- `src/FrequencyField.cs`: the four digit boxes to type a frequency
- `src/SteamLobbies.cs`: the only file that uses Steam lobbies for signals
- `src/StrangerLimits.cs`: message and invite limits for people who aren't friends, and who is ignored. Tested, no game types
- `src/RoomRules.cs`: who can join a trade signal and how many fit. Tested, no game types
- `src/TradeRoom.cs`: a room's fixed rules, for the list of signals and its trades. Tested, no game types
- `src/TradeDeal.cs`: who accepted which offers. Tested, no game types
- `src/Settings.cs`: our settings file, `Quasimorph_ModConfigs/QuasiTrade/config.json`
- `src/ModConfigMenuLink.cs`: adds the settings to MCM if it's installed, without referencing it
- `src/TradeRequests.cs`: which stacks a player asked for, and only while cargo is shared. Tested, no game types
- `src/SlotMarkers.cs`: yellow frames and the game's hand icon on requested items, green frames and its arrow icon on offered ones
- `src/CargoCopy.cs`: makes pictures of offered items and the pretend friend's cargo. Only ever places new copies
- `src/SteamTransport.cs`: the only file that sends or receives messages through Steam
- `src/Message.cs`: the byte format, with a tag and protocol number
- `src/IPeerTransport.cs`: what `TradeNetwork` needs from a connection. `SteamTransport` is the only one

Keep `Message`, `InviteList`, `TradeDeal`, `TradeLink`, `PickupBook`, `HiddenItems`, `TradeWire`, `TradeOffer`, `TradeRequests`, `TradeSelection`, `TradeTurn`, `RoomRules`, `TradeRoom`, `FairTrade`, `PlayerName`, `ItemClaims`, `SignalInfo`, `StrangerLimits` and future trade logic free of Unity, Steam and game types, so the tests can run without the game.

## Rules

- Never commit game DLLs or decompiled game code. They belong to Magnum Scriptum, and .gitignore blocks the DLLs.
- Treat every incoming message as hostile: check sizes, types and ids before using anything. Never give another player's data to the game's JSON loader.
- Raise `Message.CurrentProtocol` whenever the byte format changes.
- Target .NET Standard 2.1. .NET Framework 4.8 failed to build against 1.1, because Unity 6's libraries need .NET Standard 2.1.
- Test with a new save slot. The console command `item <itemId> <count>` puts items in ship cargo. It needs the Official Developer Console Mod (Workshop id 3281579458).
