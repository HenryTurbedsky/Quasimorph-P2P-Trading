# Quasimorph P2P Trading: notes for Claude

QuasiTrade is a Quasimorph mod for trading items between two single-player games over Steam peer-to-peer.
README.md has the roadmap and build commands. docs/game-notes.md has what we know about the game's code.

## Decisions so far

- Peer-to-peer through Steam only. A third-party server was considered and put aside. It would only be needed for offline trades or a public marketplace.
- Players can invite several friends and keep playing. Invites last 10 minutes. Friends who accept wait in line, because only one trade can be open at a time. Nothing opens by itself: the Trade button lights up.
- Only Steam friends are accepted for now. Trade rooms are planned: a Steam lobby where people see each other, with trades still between two people. Private rooms (invite only) are the default. Public ones need the `PublicRooms` setting, which is off by default.
- Trading will only be allowed on the ship, not during missions.
- "Only fair trades" protects a player's own save: they can't accept if the two sides differ by more than 20% (smaller side against larger), using the prices in their own game. On by default in public rooms, off in private ones. A room can also be locked to fair trades when it's made. The lock binds everyone in it, can't change later, and shows in the public room list, which can filter by it. A new room starts with its maker's own setting. We don't try to detect items made with console commands.
- The other player in a trade can see your cargo and ask for items. The `ShareCargo` setting turns that off. It's on by default.
- MCM (Mod Configuration Menu) is optional, so players don't need it installed. We keep settings in our own file and only link to MCM if it's there.
- Everything with the pretend friend is behind TEST mode, a setting that's off by default.
- Players pick a friend in the game's own UI: a Trade button above Spacecraft on the ship view, then a list of Steam friends in the game. The F8 window is only for testing.
- "QuasiTrade" is a working title for the mod. The repository is Quasimorph-P2P-Trading, and it is public.

## Where things stand

- The mod loads in game version 1.1.625, and the F8 window signs in to Steam and says "Ready".
- A friends-only test item is on the Workshop: id 3863979487, titled TESTING. The public launch will be a separate new item, once real trades work. See "Publishing to the Workshop" in docs/game-notes.md.
- The solo Steam test ran in the game on 2026-12-26. Steam lets this game connect players, its relays can be reached, and a public room can be made and found by a search. A hello to ourselves arrived and was read correctly, but Steam also reported the link failed (code 0), so no reply came back. Probably because both ends are the same player. Not proven.
- On 2026-12-26 a hello from another player (NBK_RedSpy) arrived in Henry's game, and Henry's log says "CONNECTED: nbk_redspy answered in 751 ms". So two players can reach each other through Steam, both ways.
- Real trading is written (0.2.0, protocol 2): invites, shared cargo, offers, requests, the swap and saving. It has passed the tests with a fake network, but has NOT been tried in the game, alone or with a friend. 0.1.1 can't talk to it, so testers need the new version.
- On 2026-12-26 the F8 button "Check which of my items can be traded" ran on Henry's cargo. Everything could be traded except quest items, as intended.
- NBK_RedSpy is thanked in the README and on the Workshop pages, for testing and advice. Keep that.
- The trade screen works in the game with one pretend friend: cargo tabs, offers, accepts, browsing, requests and TEST mode. It shows the real cargo, with the game's own dragging and stack splitting, and offers only point at items.
- An open trade survives closing the screen and going on missions, but not loading a save or quitting. Leaving the screen takes back the player's accept. Offered items are reserved on the game's own screens. The user tried this build and said it works, but didn't report on missions or loading a save separately.
- Inviting several people is built with four pretend friends who answer differently. The user hasn't reported on it yet.
- Next: a two-player trade with new save slots.

## Code map

- `src/Plugin.cs`: entry point, called by the game after configs load
- `src/TestWindow.cs`: temporary F8 window and Steam start-up
- `src/TradeButton.cs`: the Trade button on the ship view, a copy of the Spacecraft button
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
- `src/ItemGuard.cs`: Harmony hooks that stop offered items from being picked up or used, and pictures of items from being dragged
- `src/TradeScreen.cs`: draws the trade and handles input. Extends the game's cargo screen class and works on the real cargo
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

Keep `HelloSession`, `Message`, `InviteList`, `TradeDeal`, `TradeLink`, `TradeWire`, `TradeOffer`, `TradeRequests`, `RoomRules`, `TradeRoom`, `FairTrade`, `PlayerName` and future trade logic free of Unity, Steam and game types, so the tests can run without the game.

## Rules

- Never commit game DLLs or decompiled game code. They belong to Magnum Scriptum, and .gitignore blocks the DLLs.
- Treat every incoming message as hostile: check sizes, types and ids before using anything. Never give another player's data to the game's JSON loader.
- Raise `Message.CurrentProtocol` whenever the byte format changes.
- Target .NET Standard 2.1. .NET Framework 4.8 failed to build against 1.1, because Unity 6's libraries need .NET Standard 2.1.
- Test with a new save slot. The console command `item <itemId> <count>` puts items in ship cargo. It needs the Official Developer Console Mod (Workshop id 3281579458).
