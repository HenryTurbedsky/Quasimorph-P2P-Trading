# What we know about the game's code

Read from the 1.1 game files on December 26, 2026. Check again after game updates.
To look for yourself, decompile `Quasimorph_Data\Managed\Assembly-CSharp.dll` with ILSpy. Everything below is in the `MGSC` namespace.

## Loading mods

- `Bootstrap` loads Workshop mods, then folders in `LocalUserPresets`, including their DLLs. So local testing works without publishing.
- Each mod folder needs a `modmanifest.json`. Two mods with the same `UniqueModName` clash and one is dropped.
- If a mod has two hooks of the same type in different methods, the second one is registered twice (`UserModSystem.GrabMethods`). Use one method per hook type.
- The game starts Steam and runs its callbacks itself (`SteamManager`). It doesn't use Steam networking, so our channel has no competition from the game.

## Adding our own screens

- `UI` manages screens. `UI.Chain<T>().HideAll().Show()` opens one, `UI.Back()` or Escape closes it.
- `TypeCache` scans mod DLLs for classes marked `[UIView]` and registers them as screens.
- For a registered screen, `UI.LoadViews` loads the prefab `UI/<group>/<class name>` and throws if it's missing. We have no prefab, so `TradeScreen` uses a made-up group number and adds itself to `UI._instantiatedViews`.
- The game destroys its ship screens on leaving the ship, ours included, so build it again when needed.
- `ItemGrid.Initialize(storage)` draws any `ItemStorage`, with the game's icons, counts and tooltips.
- `ArsenalScreen` and `FastTradeScreen` are the ship cargo screens. Both extend `ScreenWithShipCargo`, which owns the cargo panel.
- `TradeScreen` extends `ScreenWithShipCargo` too, and gets tabs, names, sorting and hotkeys from it. The game fills its `[Inject]` fields only when the ship loads, so we copy them from `ArsenalScreen` and then swap in a copied `MagnumCargo`.
- Some of that shared code reaches real save data even when given a copy: the right-click menu can unlock data disks, tab settings are shared, and `AddCargo` can unlock an achievement. `TradeScreen` turns the first two off.
- `UI.Drag` only moves items after a screen calls `Enable`. Leave it off for copies, or a copy could be dragged into real cargo.

## Items

- An item is a `PickupItem` with a list of components: stack size, condition, uses, ammo, traits, expiry and so on.
- `SaveToJSON.CreateNode(item)` turns a whole item into JSON. The result is wrapped as `Type` and `Content`.
- `LoadFromJSON.LoadJSON(obj, node)` fills an object from JSON. For an item, pass the `Content` part and a new `PickupItem`.
- `ItemInteractionSystem.CreateItem(list, id, count)` makes fresh items and splits them into stacks.
- `Data.Items.GetRecord(id)` returns null for an unknown item.

## Cargo and saving

- `MagnumCargo.ShipCargo` is the list of cargo tabs. Get it with `context.State.Get<MagnumCargo>()`.
- `MagnumCargoSystem.AddCargo(cargo, spaceTime, item)` adds an item and merges stacks.
- `SaveManager.SaveGame()` writes the normal save for the current slot.
- `SpaceStarted` and `SpaceFinished` hooks run on entering and leaving the ship.

## Things to handle before trading real items

- **Unknown items.** Loading an item whose id isn't in the receiver's game throws an exception. Check that both players have every item before the trade.
- **Unsafe types.** The loader creates whatever type name the JSON asks for. Only allow `PickupItem` and the known component types.
- **Different stats.** The receiver's game supplies the base stats, so modded items can change when traded.
- **Expiry dates.** `ExpireComponent` stores in-game dates, and two saves are on different dates. Send the time left instead.
- **Quest items.** Block them, using `ItemInteractionSystem.IsQuestItem`.
- **Weapon ids.** `WeaponComponent` has an `InstanceId`. Find out whether it must be unique in a save.
- **Achievements.** `AddCargo` also counts towards achievement progress. Decide whether traded items should.
- **Duplication.** Save both games right after a trade. Reloading an older save can still duplicate items.

## Useful links

- [Official modding guide](https://steamcommunity.com/sharedfiles/filedetails/?id=3281671312)
- [Mod template by NBKRedSpy](https://github.com/NBKRedSpy/QM_Template) (targets .NET 4.8)
- [Trader++](https://github.com/michal-franc/quasimorph-trader-ux): moves items in and out of cargo. No licence in the repository as of December 2026, so don't copy code from it.
- [Steam Networking Messages](https://partner.steamgames.com/doc/api/ISteamNetworkingMessages)

## Before publishing

- Add a `thumbnail.png` and the `1.1` version tag to the manifest.
- Say on the Workshop page what the mod sends and to whom.
