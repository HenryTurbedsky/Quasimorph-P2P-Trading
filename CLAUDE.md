# Quasimorph P2P Trading: notes for Claude

QuasiTrade is a Quasimorph mod for trading items between two single-player games over Steam peer-to-peer.
README.md has the roadmap and build commands. docs/game-notes.md has what we know about the game's code.

## Decisions so far

- Peer-to-peer through Steam only. A third-party server was considered and put aside. It would only be needed for offline trades or a public marketplace.
- Only Steam friends are accepted.
- Trading will only be allowed on the ship, not during missions.
- MCM (Mod Configuration Menu) support comes later and stays optional, so players don't need it installed.
- "QuasiTrade" is a working title for the mod. The repository is Quasimorph-P2P-Trading, and it is public.

## Where things stand

- The connection test builds against the real 1.1 game files, and the message logic passes its tests.
- It has NOT run inside the game or over real Steam. That test comes first. Don't build on the connection until someone has seen CONNECTED.
- Next: gift one stack of ammo from ship cargo.

## Code map

- `src/Plugin.cs`: entry point, called by the game after configs load
- `src/TestWindow.cs`: temporary F8 window, Steam start-up and friend list
- `src/SteamTransport.cs`: the only file that sends or receives through Steam
- `src/HelloSession.cs`: who said what to whom, timeouts, replies
- `src/Message.cs`: the byte format, with a tag and protocol number
- `src/IPeerTransport.cs`: lets the tests replace Steam with a fake network

Keep `HelloSession`, `Message` and future trade logic free of Unity, Steam and game types, so the tests can run without the game.

## Rules

- Never commit game DLLs or decompiled game code. They belong to Magnum Scriptum, and .gitignore blocks the DLLs.
- Treat every incoming message as hostile: check sizes, types and ids before using anything.
- Raise `Message.CurrentProtocol` whenever the byte format changes.
- Target .NET Standard 2.1. .NET Framework 4.8 failed to build against 1.1, because Unity 6's libraries need .NET Standard 2.1.
- Test with a new save slot. The console command `item <itemId> <count>` puts items in ship cargo. It needs the Official Developer Console Mod (Workshop id 3281579458).
