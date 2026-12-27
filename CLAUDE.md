# Quasimorph P2P Trading: notes for Claude

QuasiTrade is a Quasimorph mod for trading items between two single-player games over Steam peer-to-peer.
README.md has the roadmap and build commands. docs/game-notes.md has what we know about the game's code.

## Decisions so far

- Peer-to-peer through Steam only. A third-party server was considered and put aside. It would only be needed for offline trades or a public marketplace.
- Players can invite several friends and keep playing. Invites last 10 minutes. Friends who accept wait in line, because only one trade can be open at a time. Nothing opens by itself: the Trade button lights up.
- Only Steam friends are accepted for now. Trade rooms are planned: a Steam lobby where people see each other, with trades still between two people. Private rooms (invite only) are the default. Public ones need the `PublicRooms` setting, which is off by default.
- Trading will only be allowed on the ship, not during missions.
- "Only fair trades" protects a player's own save: they can't accept if the two sides differ by more than 20% (smaller side against larger), using the prices in their own game. On by default in public rooms, off in private ones. A room can also be locked to fair trades when it's made. The lock binds everyone in it, can't change later, and shows in the public room list, which can filter by it. A new room starts with its maker's own setting. We don't try to detect items made with console commands.
- Players put up to 40 cells of items (8x5, like a cargo tab) up for trade, on the "Select items for trading" page (a click selects) or with right-click, Trade in the normal cargo. On that page items can be moved but not used, and there's no trash can. Only cargo and fridge items count, never a character's or a container's. Friends see only those. The items are locked in the cargo, and the player can change their order. `ShowEntireCargo`, off by default, shows friends the rest too.
- Clicking a friend's item for trade puts it straight in their offer. From the rest of their cargo it's only a request. Any change to an offer takes back both accepts.
- Taking an item out of the items for trade also takes it out of an open offer.
- Ongoing trades say Invited, Wants to trade, Waiting for you or Waiting for them. It's our turn if they accepted, if we offer nothing, or if both offered and nobody accepted.
- Agreed but not built: several trades open at once, even with the same items (the first to finish wins, and the item leaves the other trades). Showing if the other player is on a run. Their picture, name and top faction's icon on the trade screen.
- Agreed for rooms ("trade signals", not built): a 4-digit trade frequency (not a password), labels from the game's item types and factions, "looking for" up to 3, everyone's first 3 items for trade, "Broadcast by" with a faction icon, a button for Steam's own friend request window. No chat, because of moderation. With fair trades only on, don't even show the option, and only show fair signals. Orbits and ship upgrades may come later.
- MCM (Mod Configuration Menu) is optional, so players don't need it installed. We keep settings in our own file and only link to MCM if it's there.
- Everything with the pretend friend is behind TEST mode, a setting that's off by default. `SwapWithPretendFriends` ("Trade items with fake players", also off) makes those trades really swap items and save, through the same code as a real trade, and then counts the cargo. It doesn't test Steam, the messages or the other player's side.
- Players pick a friend in the game's own UI: a Trade button above Spacecraft on the ship view, then a list of Steam friends in the game. The F8 window is only for testing.
- "QuasiTrade" is a working title for the mod. The repository is Quasimorph-P2P-Trading, and it is public.

## Where things stand

- The mod loads in game version 1.1.625, and the F8 window signs in to Steam and says "Ready".
- A friends-only test item is on the Workshop: id 3863979487, titled TESTING. The public launch will be a separate new item, once real trades work. See "Publishing to the Workshop" in docs/game-notes.md.
- The solo Steam test ran in the game on 2026-12-26. Steam lets this game connect players, its relays can be reached, and a public room can be made and found by a search. A hello to ourselves arrived and was read correctly, but Steam also reported the link failed (code 0), so no reply came back. Probably because both ends are the same player. Not proven.
- On 2026-12-26 a hello from another player (NBK_RedSpy) arrived in Henry's game, and Henry's log says "CONNECTED: nbk_redspy answered in 751 ms". So two players can reach each other through Steam, both ways.
- Real trading is written (0.2.0, protocol 2): invites, shared cargo, offers, requests, the swap and saving. It has passed the tests with a fake network, but has NOT been tried with a friend. Alone, the swap itself worked (see below). 0.1.1 can't talk to it, so testers need the new version.
- On 2026-12-26 the F8 button "Check which of my items can be traded" ran on Henry's cargo. Everything could be traded except quest items, as intended.
- NBK_RedSpy is thanked in the README and on the Workshop pages, for testing and advice. Keep that.
- Up to 0.2.0, the trade screen worked in the game with one pretend friend, on the real cargo with dragging. 0.3.0 replaced that with clicking pictures of items for trade.
- An open trade survives closing the screen and going on missions, but not loading a save or quitting. Leaving the screen takes back the player's accept. Offered items are reserved on the game's own screens. The user tried this build and said it works, but didn't report on missions or loading a save separately.
- On 2026-12-26 a test trade with a pretend friend really swapped 5 items for others in the game, and the cargo was counted exactly right afterwards. So removing, making and saving items works on one side.
- The user wants no message line or hints under the friend list. What happened goes at the right of the friend's row.
- Inviting several people is built with four pretend friends who answer differently. The user hasn't reported on it yet.
- 0.2.1 adds "Show all friends", because Steam hides the game of friends with private game details. Inviting such a friend hasn't been tried. We don't quietly ask all friends whether they're playing, because that would tell on people who hide it.
- 0.3.0 went out on 2026-12-26: on GitHub as a pre-release, and on the TESTING Workshop item (the user ran the update).
- 0.3.0 adds the hub, items for trade, right-click Trade and the locks. The user has used the hub, selecting items and a pretend trade in the game. Not tried with a second player. README and Workshop texts describe it. The README's screenshot is still an old one.
- Next: a two-player trade with new save slots.

## Code map

- `src/Plugin.cs`: entry point, called by the game after configs load
- `src/TestWindow.cs`: temporary F8 window and Steam start-up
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
- `src/TradeSession.cs`: the open trade and the pretend friend. Lives apart from the screen, so the player can play on. Must never move an item
- `src/RemoteTrade.cs`: the part of TradeSession for real friends. `Swap` is the only place where items change hands
- `src/TradeLink.cs`: keeps both games' trades the same, and makes sure both swap or neither does. Tested, no game types
- `src/TradeWire.cs`: turns offers, requests and cargo into bytes and checks what arrives. Tested, no game types
- `src/TradeNetwork.cs`: passes messages between Steam, the invites and the open trade
- `src/StackCodec.cs`: describes an item for the other game, makes a new one from a description, and checks nothing gets lost
- `src/TradeRecords.cs`: writes every real trade to `trades.txt`, also to answer what happened to a trade
- `src/TradeKeeper.cs`: runs the open trade every frame, and frames offered items on the game's cargo screens
- `src/ItemGuard.cs`: Harmony hooks that lock items for trade, keep their stacks from merging, stop pictures from being dragged, and add to the right-click menu
- `src/TradeScreen.cs`: draws the trade and handles clicks. Extends the game's cargo screen class, but only shows pictures
- `src/TradeOffer.cs`: which stacks a player offers and how many, following changes in the cargo. Tested, no game types
- `src/TradeScreenBuilder.cs`: builds our screens, panels, buttons and text from copies of the game's cargo screen
- `src/FairTrade.cs`: is a trade about even in value? Tested, no game types
- `src/RoomRules.cs`: who can join a trade room and how many fit. Rooms aren't built yet. Tested, no game types
- `src/TradeRoom.cs`: a room's fixed rules, for the room list and its trades. Rooms aren't built yet. Tested, no game types
- `src/TradeDeal.cs`: who accepted which offers. Tested, no game types
- `src/Settings.cs`: our settings file, `Quasimorph_ModConfigs/QuasiTrade/config.json`
- `src/ModConfigMenuLink.cs`: adds the settings to MCM if it's installed, without referencing it
- `src/TradeRequests.cs`: which stacks a player asked for, and only while cargo is shared. Tested, no game types
- `src/SlotMarkers.cs`: yellow frames and the game's hand icon on requested items, green frames and its arrow icon on offered ones
- `src/CargoCopy.cs`: makes pictures of offered items and the pretend friend's cargo. Only ever places new copies
- `src/SteamCheck.cs`: the "Test Steam on my own" button in the F8 window. Checks Steam's network, a message to ourselves, and making and finding a public room
- `src/SteamTransport.cs`: the only file that sends or receives through Steam
- `src/HelloSession.cs`: who said what to whom, timeouts, replies
- `src/Message.cs`: the byte format, with a tag and protocol number
- `src/IPeerTransport.cs`: lets the tests replace Steam with a fake network

Keep `HelloSession`, `Message`, `InviteList`, `TradeDeal`, `TradeLink`, `TradeWire`, `TradeOffer`, `TradeRequests`, `TradeSelection`, `TradeTurn`, `RoomRules`, `TradeRoom`, `FairTrade`, `PlayerName` and future trade logic free of Unity, Steam and game types, so the tests can run without the game.

## Rules

- Never commit game DLLs or decompiled game code. They belong to Magnum Scriptum, and .gitignore blocks the DLLs.
- Treat every incoming message as hostile: check sizes, types and ids before using anything. Never give another player's data to the game's JSON loader.
- Raise `Message.CurrentProtocol` whenever the byte format changes.
- Target .NET Standard 2.1. .NET Framework 4.8 failed to build against 1.1, because Unity 6's libraries need .NET Standard 2.1.
- Test with a new save slot. The console command `item <itemId> <count>` puts items in ship cargo. It needs the Official Developer Console Mod (Workshop id 3281579458).
