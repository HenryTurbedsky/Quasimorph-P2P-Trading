# What we know about the game's code

Read from the 1.1 game files on December 26, 2026. Check again after game updates.
To look for yourself, decompile `Quasimorph_Data\Managed\Assembly-CSharp.dll` with ILSpy. Everything below is in the `MGSC` namespace.

## Loading mods

- `Bootstrap` loads Workshop mods, then folders in `LocalUserPresets`, including their DLLs. So local testing works without publishing.
- Each mod folder needs a `modmanifest.json`. Two mods with the same `UniqueModName` clash and one is dropped.
- If a mod has two hooks of the same type in different methods, the second one is registered twice (`UserModSystem.GrabMethods`). Use one method per hook type.
- The game starts Steam and runs its callbacks itself (`SteamManager`). It doesn't use Steam networking, so our channel has no competition from the game.

## Checking that the game still starts

With `SteamAppId` and `SteamGameId` set to 2059170 as environment variables, `Quasimorph.exe -batchmode -nographics -logFile <file>` starts to the main menu without a window, in about 5 seconds (longer the first time). The log should show "Items for trade are locked" and then "MainMenu". Do this after changing any hooks. It doesn't test graphics. Close only the copy you started, and never do it while the user is playing.

After the list of mods, the log is silent while the game loads its data (`Data.Load`). Our hooks come after that.

## Adding our own screens

- `UI` manages screens. `UI.Chain<T>().HideAll().Show()` opens one, `UI.Back()` or Escape closes it.
- `TypeCache` scans mod DLLs for classes marked `[UIView]` and registers them as screens.
- For a registered screen, `UI.LoadViews` loads the prefab `UI/<group>/<class name>` and throws if it's missing. We have no prefab, so `TradeScreen` uses a made-up group number and adds itself to `UI._instantiatedViews`.
- The game destroys its ship screens on leaving the ship, ours included, so build it again when needed.
- `ItemGrid.Initialize(storage)` draws any `ItemStorage`, with the game's icons, counts and tooltips.
- `ArsenalScreen` and `FastTradeScreen` are the ship cargo screens. Both extend `ScreenWithShipCargo`, which owns the cargo panel.
- `TradeScreen` extends `ScreenWithShipCargo` too, and gets tabs, names, sorting and hotkeys from it. The game fills its `[Inject]` fields only when the ship loads, so we copy them from `ArsenalScreen`. To show the friend's cargo we swap in another `MagnumCargo`.
- Some of that shared code changes the save: the right-click menu can unlock data disks, tab settings are shared, and `AddCargo` can unlock an achievement. `TradeScreen` turns the first two off.
- `UI.Drag` only moves items after a screen calls `Enable`, which `ScreenWithShipCargo.Configure` does. `Disable` puts back a held item and clears all callbacks. `TradeScreen` calls it before switching cargo, and leaves dragging off for the friend's cargo.
- All drags start in `DragController.BeginDrag` and end in `EndDrag`. Dropping an item on another can swap them and leave the other one in the player's hand, without `BeginDrag`.
- `EndDrag` puts an item back where it was if `CanDropItemInStorage` says no.
- The game creates `MagnumCargo` only when a game starts or loads, so item references stay good through missions.
- Harmony 2.4.3 ships with the game as `0Harmony.dll`.
- `ScreenWithShipCargo.DragControllerShowContextMenuCallback` fills the right-click menu, and `ContextMenuOnCmdSelected` ignores commands it doesn't know. Every merge of stacks goes through `ItemInteractionSystem.Merge`.
- Items can be two cells wide (`InventoryWidthSize`). Loading a save makes new item objects.
- Sorting can join a stack to another. The joined item leaves the cargo and its `Storage` becomes null.
- `BasePickupItem.LockCounter` is the game's reload timer: turns left until a weapon is loaded, during missions. Backpacks and vests holding a reloading weapon get locked too. Nothing on the ship counts it down for cargo, and disassembling from the ship menu, recycling and sorting don't check it. It's also saved with the item, so don't use it for offers.

## Items

- `ItemsPrices.GetPrice(id)` is the world price in this save. It starts at the item's base price and is updated every few months of game time, so two saves can disagree. It goes by item id only: damage, loaded ammo and remaining uses don't count.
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

## Missions, cargo and saves

Read in the code of 1.1.625 on 2026-12-26, not tried in the game.

- The cargo stays loaded during missions. `SaveGame()` writes it (`slot_N_session.dat`) in a mission too, together with the current floor.
- Each floor starts with a normal save and an autosave. Only dying loads the autosave: with `DeathPenalty.RestartStage`, after a save point in the mission, or if the mission says so. Then the cargo goes back to how it was when the autosave was made. So items must not change hands during a mission, or the player could lose them. `Pickups` waits until the player is back.
- Back on the ship, `MissionSystem.ProcessFinishedDungeonData` runs, then the game saves. This happens after winning, dying, giving up or leaving a station, but not after a floor restart or permanent death (the save is deleted). If the mission's file is missing, the ship loads without it (`fallbackFromDungeon`).
- Time, expiry and production only run on the ship. Coming back adds the mission's hours at once.
- Some shuttles let the player open the ship cargo during a mission (`EShuttleInteractionInventoryType.ShipCargo`). "Take all" and shift-click there don't ask `CanDropItemInStorage`, so `ItemGuard` hooks them separately.

## Problems found in the game's code

Read in the code of 1.1.625 on 2026-12-26. What we do about it isn't tried in the game yet.

- **Saving while the ship travels**, so we never save the game ourselves. `TravelSystem.ExitOrbit` empties `TravelMetadata.CurrentSpaceObject`, which is saved. The journey itself isn't. A save made then loads with the ship at the start location, or at a random one with `RndStartLocation`. The game doesn't let the player leave to the main menu while travelling. 0.3.0 does save after every trade, so there it can happen if the game closes before the next save.
- **"Transfer to station"** has its own hook. `FastTradeScreen.ExchangePageOnTransferItemsToStation` puts everything the station takes from the open cargo tab in the station's stash, without `CanDropItemInStorage` or any other check we hook. Selling itself only takes from the stash, and the button of the same name on `InventoryScreen` only from the backpack.
- **Items changed in ship projects can't be traded.** They have the id of the normal item plus `_custom` (`BasePickupItem.IsModifiedItem`). Their stats belong to one save. Someone without that project couldn't get the item, and someone with it would get their own version, with other stats.
- **How we know a trade is saved.** `SaveManager.SaveGame` catches its own errors, so we compare the time of `slot_N_session.dat` with when the items were collected. Until the file is newer, the trade stays in `trades-to-collect.txt`, and loading an older save offers it again. A save takes about 0.4 s (measured in the log of a 3.4 MB save).

## Second look at the game's code

Read in the code of 1.1.625 on 2026-12-26, and what we do about it isn't tried in the game yet.

- **Some things use up items by id.** Crafting (`StartMagnumItemProduction`), ship projects (`ExtractItemsForUse`), ship upgrades (`RemoveSpecificItem`) and skull rituals (`SkullRitualSystem.ApplyOutcome`) take items by id from all tabs and the fridge, without checking `Locked` or `CanDropItemInStorage`. In each tab they start with the last item. Reload in the right-click menu takes ammo from the open tab, smallest stack first. So `MaterialGuard` takes locked items out of `ItemStorage.Items` while these methods run and puts them back after. The windows that count materials get the same, so locked items don't count there.
- **`AddCargo` only follows the player's tab filters with `tabFilter`**, and puts food in the fridge if sorting is on for it. The game's own rewards use it, and so does `Pickups.Collect`. The recycling tab can be picked too, so `Collect` sets its `SortTemporarilyBlocked` meanwhile.
- **Sorting can move items to the recycling tab**, because `SortCargoStorage` uses the same filters. `ItemGuard` hooks `FilterCargo` to keep items for trade out of it. Sorting is off for that tab unless the player turns it on.
- **Partly used items can merge into fewer** (3 of 10 and 4 of 10 uses become one with 7). So our count after a trade adds up uses, not items.
- **Merged food gets an average date**, weighted by how many there are. So old food from a trade makes the player's own fresher stack older. The game does this everywhere.
- **Durability depends on the mercenary.** Opening the arsenal and similar screens resets `MaxDurability` of all weapons and armor in the cargo for the chosen mercenary. Wear is kept as a percentage, which is what we send and compare, so trades don't notice.
- **The cargo can't be full.** `AddCargo` makes the tab taller when nothing fits.
- **When the game saves:** before and after missions and station visits, at some points in the story, and on the way to the main menu. Closing the game's window on the ship doesn't save. Then a trade collected since the last save can be collected again.
- **Time stands still while any screen but the ship view is open**, ours too, also while travelling. Orbit events and most story events wait until the player is back on the ship view and not travelling, so they don't interrupt a trade.
- **Pop-ups wait in a line**, 4 seconds each. After a mission ours can show up over the mission report, where there's no Trade button. The button keeps glowing.
- **Story items can't leave a player stuck.** Quest items can't be traded, and the game gives the one story weapon it checks for (`venus_spear_hmg_1`) again if it's gone. Some mission rewards are held back if the player already has the item.
- **Save files** are replaced in one step, and their time is that of the save (checked on the files of a real save).

## How real items are traded

- **Descriptions, not items.** The game's loader creates whatever type the JSON names, so we never load data from another player. `StackCodec` sends the id, count, condition, ammo, uses and so on, and the receiver's `ItemFactory.CreateForInventory` makes a new item. Everything is limited to what that game allows, so stats can't be sent.
- **Nothing lost silently.** Before an item can be offered, we rebuild it and compare what the game would save (`StackCodec.WhyNot`). If more differs than the `MayDiffer` list, it can't be traded and the log shows both.
- **Unknown items** can't be accepted. `GetSimpleRecord` and `IsQuestItem(id)` can throw for an unknown id, so check `GetRecord(id, true)` first.
- **Expiry dates.** The hours left are sent, because saves are on different dates. In the fridge the clock stands still, and `LastFreezeTickTime` is the date to count from.
- **Weapon ids.** `InstanceId` is new for each item made, so traded weapons get a new one.
- **Stack sizes and durability** depend on the difficulty. The receiver's apply, and `TryPutItems` splits stacks that are too big.
- **Used items.** `UsableItemComponent.CurrentUsageValue` is for the whole stack. After taking some of a stack, call `FixValuesAfterReStack`.
- **Achievements.** `AddCargo` only unlocks one, for `quest_golden_skull`.
- **The swap** is agreed in `TradeLink` and carried out in `Pickups`, by each game for its own player. If the connection dies in the middle, one side may trade alone. That's accepted: nobody loses anything.

## Quitting

- `SteamWrapper` has its own `OnApplicationQuit`, so Steam may be gone by the time ours runs. We say goodbye in `Application.wantsToQuit`, which comes earlier.

## Trade signals and Steam lobbies

- A public lobby can be found by anyone. A private one can only be joined with an invite, which Steam delivers itself (`LobbyInvite_t` if the friend is in the game).
- `GetLobbyOwner` and the list of people only work from inside. In search results, who broadcasts a signal is what its maker claims, so it can be faked. Inside, we use what Steam says.
- Only the owner can set the lobby's texts. Each person sets their own: `items` (all their items for trade, up to 8000 letters, in our byte format as base64) and `faction`. Anyone can put anything there, so everything is checked when read.
- A search returns at most 50 lobbies and leaves out full ones. If the owner leaves, Steam picks another.
- Item type names are in the game's texts as `item.class.<ItemClass>`, factions as `faction.<id>.name`. Icons: `FactionRecord.Descriptor.SmallIcon`. Reputation: `Faction.PlayerReputation`.

## Useful links

- [Official modding guide](https://steamcommunity.com/sharedfiles/filedetails/?id=3281671312)
- [Mod template by NBKRedSpy](https://github.com/NBKRedSpy/QM_Template) (targets .NET 4.8)
- [Trader++](https://github.com/michal-franc/quasimorph-trader-ux): moves items in and out of cargo. No licence in the repository as of December 2026, so don't copy code from it.
- [Steam Networking Messages](https://partner.steamgames.com/doc/api/ISteamNetworkingMessages)

## Publishing to the Workshop

A friends-only test item is up. The public one isn't made yet. The game's console uploads mods, using the Official Developer Console Mod. The official guide covers the steps.

What the commands do, from the game's code:

- `mod_createworkshopitem "<folder>"` makes a new item every time it runs, so run it once and keep the id. It uploads the folder and uses `UniqueModName` as the title. It doesn't set tags, a picture, a description or who can see the item.
- `mod_updateworkshopitem <id> "<folder>"` uploads the folder again, with the tags from the manifest and `thumbnail.png`. It leaves the title, description and visibility alone. Those are changed on the item's Steam page.
- Paths with spaces need quotes. Everything in the folder is uploaded, so use one with only the DLL, manifest and thumbnail.
- We haven't confirmed who can see a new item. Check its page right after making it, and set it to friends-only.
- Workshop mods load before local ones. If two have the same `UniqueModName`, the local one is ignored, so stay unsubscribed while developing.

Plan:

1. Done: the `UniqueModName` is `QuasiTrade`. Changing it later resets players' on/off choice, and an old copy under the old name would load as a second mod.
2. Done: the `1.1` tag, and `workshop/thumbnail.png`, a square version of the user's own screenshot of a trade. Add the full screenshot on the item's Steam page.
3. Done: `dotnet build src -c Release -p:Pack=true` makes a clean upload folder, `dist/QuasiTrade`.
4. Done: the page text is in `workshop/description.txt`, in Steam's formatting.
5. Done: a friends-only test item, titled "QuasiTrade [TESTING]" until the mod was renamed. Add `-p:Testing=true` to the pack command for its folder, `dist/QuasiTrade_TESTING`. Its page text is `workshop/description-testing.txt`. Its item id is 3863979487. Update it with `mod_updateworkshopitem`, never by creating it again.
6. Have a friend subscribe and run the F8 test.
7. Once real trades work, launch with a new public item. We couldn't confirm that making an old item public puts it under "new". Both items keep the same `UniqueModName`, so a player subscribed to both only loads one.

Open the console with the ` key at the main menu. Using it with a save loaded can turn off achievements for that save.
