using System;
using System.Collections.Generic;
using MGSC;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace QuasiTrade
{
    /// <summary>
    /// The trade window, for now with a pretend friend. The cargo side, with its tabs, names,
    /// sorting and hotkeys, is the game's own code (ScreenWithShipCargo), so game updates to it
    /// mostly reach us for free. We give that code a copy of the cargo instead of the real one.
    ///
    /// Some of the game's cargo features reach past the cargo into the save, so they stay off:
    /// dragging, the right-click menu (disassemble, unlock data disks), recycling and tab settings.
    ///
    /// The game registers mod classes marked UIView as screens, which gives us Escape, focus
    /// and so on. It would also try to load a prefab for the group named here, and we don't
    /// have one, so the group is a number the game never loads. We build the screen ourselves.
    /// </summary>
    [UIView((GameLoopGroup)7421, false, false)]
    public sealed class TradeScreen : ScreenWithShipCargo
    {
        private const int OfferColumns = 8;
        private const int OfferRows = 2;
        private const int MaxFriendStacks = 3;

        private readonly List<RaycastResult> _underMouse = new List<RaycastResult>();
        private readonly Dictionary<StackAmount, CommonButton> _amountButtons = new Dictionary<StackAmount, CommonButton>();
        private ItemPanel _minePanel, _theirsPanel;
        private TextMeshProUGUI _cargoTitle;
        private CommonButton _acceptButton, _myCargoButton, _friendCargoButton, _shareButton;
        private TextMeshProUGUI _message;
        private CanvasGroup _group;

        private readonly Dictionary<MagnumCargo, ItemStorage> _openTabs = new Dictionary<MagnumCargo, ItemStorage>();
        private readonly SlotMarkers _markers = new SlotMarkers();
        private MagnumCargo _cargoCopy, _friendCargo;
        private TradeRequests<BasePickupItem> _iAsked, _theyAsked;
        private ItemStorage _mine, _theirs;
        private TradeDeal _deal;
        private StackAmount _amount = StackAmount.All;
        private int _nextFriendItem;

        /// <summary>Opens or closes the screen. Returns a message for the player, or null if it worked.</summary>
        public static string Toggle()
        {
            if (SingletonMonoBehaviour<UI>.Instance == null) return "The game isn't ready yet.";
            if (UI.IsShowing<TradeScreen>())
            {
                UI.Back();
                return null;
            }

            // There's only the pretend friend to trade with until trading over Steam is built.
            if (!Settings.TestMode)
                return "Trading isn't ready yet. To try it with a pretend friend, turn on TEST mode in the mod settings.";

            // Only from the plain ship view, so no other screen is part-way through moving items.
            if (!UI.IsShowing<SpaceHudScreen>() || UI.IsAnyShowing(typeof(SpaceHudScreen)))
                return "Go to the main ship view first, with no other screen open.";
            if (UI.Resolve<MagnumCargo>() == null) return "Ship cargo isn't loaded yet.";

            try
            {
                TradeScreen screen = GetOrBuild();
                screen.StartOver();
                UI.Chain<TradeScreen>().HideAll().Show();
                return null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "Couldn't open the trade screen: " + e.Message;
            }
        }

        private static TradeScreen GetOrBuild()
        {
            // The game empties this list and destroys our screen whenever the player leaves the ship.
            var views = (Dictionary<Type, object>)TradeScreenBuilder.Read(
                SingletonMonoBehaviour<UI>.Instance, "_instantiatedViews");
            object existing;
            if (views.TryGetValue(typeof(TradeScreen), out existing) && existing as TradeScreen != null)
                return (TradeScreen)existing;

            if (!TypeCache.UiViews.ContainsKey(typeof(TradeScreen)))
                throw new InvalidOperationException("the game didn't register our screen");

            var source = UI.Get<ArsenalScreen>();
            if (source == null) throw new InvalidOperationException("the game's cargo screen is missing");
            LayoutLog.WriteOnce(source, UI.Get<FastTradeScreen>());

            TradeScreen built = TradeScreenBuilder.Build(source, (screen, builder) => screen.Arrange(builder));
            views[typeof(TradeScreen)] = built;
            return built;
        }

        private void Arrange(TradeScreenBuilder builder)
        {
            const float left = -124, right = 124;
            const float top = 88, fiveRows = 128;
            const float twoRows = 52; // exactly two rows, so they don't scroll

            _cargoTitle = builder.FirstPanel.Title;
            _minePanel = builder.CopyPanel();
            _theirsPanel = builder.CopyPanel();
            TradeScreenBuilder.PlacePanel(builder.FirstPanel, left, top, fiveRows);
            TradeScreenBuilder.PlacePanel(_minePanel, right, top, twoRows);
            TradeScreenBuilder.PlacePanel(_theirsPanel, right, -12, twoRows);

            _myCargoButton = builder.AddButton("My cargo", left - 61, 139, 114, () => ShowCargo(_cargoCopy));
            _friendCargoButton = builder.AddButton("Friend's cargo", left + 61, 139, 114, () => ShowCargo(_friendCargo));

            AddAmount(builder, StackAmount.All, "All", left - 80);
            AddAmount(builder, StackAmount.Half, "Half", left);
            AddAmount(builder, StackAmount.One, "One", left + 80);
            _message = builder.AddText(0, -88, 480, 14);
            _acceptButton = builder.AddButton("Accept", right, -106, 150, AcceptClicked);
            _shareButton = builder.AddButton("Share my cargo: off", right, -124, 150, ShareClicked);

            // Stand-ins for the other player until real trading works.
            builder.AddButton("Friend accepts", left - 61, -106, 114, FriendAccepts);
            builder.AddButton("Friend changes", left + 61, -106, 114, FriendChanges);
            builder.AddButton("Friend asks", left - 61, -124, 114, FriendAsks);

            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        }

        private void AddAmount(TradeScreenBuilder builder, StackAmount amount, string text, float x)
        {
            _amountButtons[amount] = builder.AddButton(text, x, -68, 74, () =>
            {
                _amount = amount;
                RefreshView();
            });
        }

        private void StartOver()
        {
            _cargoCopy = CargoCopy.Of(UI.Resolve<MagnumCargo>());
            _friendCargo = CargoCopy.PretendFriend(_cargoCopy);
            TradeScreenBuilder.Write(this, "_showResycleTab", false);
            // Mark this tutorial as seen, but only for us, so it neither pops up here nor
            // gets used up in the save.
            var tutorials = new StoryTriggers();
            tutorials.Pass("tutorial.pickup_pact");
            TradeScreenBuilder.Write(this, "_tutorialStoryTriggers", tutorials);

            _mine = NewOffer();
            _theirs = NewOffer();
            _deal = new TradeDeal();
            _iAsked = new TradeRequests<BasePickupItem>();
            _iAsked.Share(true); // the pretend friend always shares
            _theyAsked = new TradeRequests<BasePickupItem>();
            _openTabs.Clear();
            _nextFriendItem = 0;
            Say("Practice only. Click an item to offer it.");

            ShowCargo(_cargoCopy);
        }

        private bool ShowingFriend { get { return _magnumCargo == _friendCargo; } }

        /// <summary>Points the game's cargo panel at our copy or the friend's, on the tab last open there.</summary>
        private void ShowCargo(MagnumCargo cargo)
        {
            ItemStorage lastTab;
            _openTabs.TryGetValue(cargo, out lastTab);
            var tabs = (ItemTabsView)TradeScreenBuilder.Read(this, "_tabsView");
            tabs.RemoveTabs();
            TradeScreenBuilder.Write(this, "_magnumCargo", cargo);
            try
            {
                Configure(); // the game's: adds the tabs and shows the first
                if (lastTab != null) tabs.TrySelectTab(lastTab);
            }
            finally
            {
                UI.Drag.Disable(); // Configure turns on dragging and the right-click menu
            }
        }

        private static ItemStorage NewOffer()
        {
            return new ItemStorage(ItemStorageSource.ShipCargo, OfferColumns, OfferRows);
        }

        protected override void Update()
        {
            base.Update();
            if (_magnumCargo != _cargoCopy && !ShowingFriend)
            {
                // Should never happen. Close rather than risk touching the real cargo.
                Debug.LogError("[QuasiTrade] The trade screen lost its cargo copy, so it closed.");
                UI.Back(true);
                return;
            }

            // If the game opens something on top, our screen must not react to clicks.
            bool onTop = !UI.IsAnyShowing(typeof(TradeScreen));
            _group.blocksRaycasts = onTop;
            if (!onTop || !Input.GetMouseButtonDown(0)) return;

            ItemSlot slot = SlotUnderMouse();
            if (slot == null || slot.Item == null) return;
            try
            {
                if (slot.Item.Storage == _mine) Move(slot.Item, MyOpenTab());
                else if (slot.Item.Storage != _activeShipCargo) return;
                else if (ShowingFriend) AskOrTakeBack(slot.Item);
                else Move(slot.Item, _mine);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Say("That item couldn't be moved: " + e.Message);
            }
        }

        private void LateUpdate()
        {
            // Slots come and go while scrolling, so check every frame.
            _markers.Show(_cargoItemGrid, (ShowingFriend ? _iAsked : _theyAsked).Contains);
        }

        /// <summary>Where returned and received items go. The fridge has limited room, so not there.</summary>
        private ItemStorage MyOpenTab()
        {
            ItemStorage tab;
            return _openTabs.TryGetValue(_cargoCopy, out tab) && tab != _cargoCopy.FridgeStorage
                ? tab
                : _cargoCopy.ShipCargo[0];
        }

        private void AskOrTakeBack(BasePickupItem item)
        {
            if (_deal.Done) return;
            if (_iAsked.Remove(item)) Say("You no longer ask for " + NameOf(item) + ".");
            else if (_iAsked.Ask(item)) Say("You asked for " + NameOf(item) + ". Your friend decides.");
            else Say("You can only ask for " + TradeRequests<BasePickupItem>.Limit + " stacks at a time.");
        }

        private ItemSlot SlotUnderMouse()
        {
            _underMouse.Clear();
            UI.Raycaster.Raycast(new PointerEventData(UI.EventSystem) { position = Input.mousePosition }, _underMouse);
            return _underMouse.Count == 0 ? null : _underMouse[0].gameObject.GetComponent<ItemSlot>();
        }

        private void Move(BasePickupItem item, ItemStorage target)
        {
            if (_deal.Done) return;
            if (ItemInteractionSystem.IsQuestItem(item))
            {
                Say("Quest items can't be traded.");
                return;
            }
            if (item.Locked)
            {
                Say("That item is locked.");
                return;
            }

            bool hadAccept = _deal.IAccepted || _deal.TheyAccepted;
            bool wasAsked = _theyAsked.Remove(item);
            string name = NameOf(item); // moving can merge the item into another stack
            CargoCopy.Move(item, TradeDeal.CountToMove(item.StackCount, _amount), target, UI.Resolve<SpaceTime>());
            _deal.ChangeMine(_mine.Empty);
            string change = wasAsked ? "You offered " + name + ", as asked." : "You changed your offer.";
            Say(hadAccept ? change + " Both must accept again." : change);
            RefreshView();
        }

        private void AcceptClicked()
        {
            if (_deal.Done)
            {
                StartOver();
                return;
            }
            if (_deal.TakeBackMine()) Say("You took back your accept.");
            else if (_deal.AcceptMine()) Say("You accepted. Waiting for your friend.");
            else Say("There's nothing to trade yet.");
            FinishIfDone();
            RefreshView();
        }

        private void FriendAccepts()
        {
            if (_deal.Done) return;
            if (_deal.AcceptTheirs(_deal.MyRevision, _deal.TheirRevision)) Say("Your friend accepted. Check the items.");
            else Say("There's nothing to trade yet.");
            FinishIfDone();
            RefreshView();
        }

        private void ShareClicked()
        {
            if (_deal.Done) return;
            _theyAsked.Share(!_theyAsked.Shared);
            Say(_theyAsked.Shared
                ? "Your friend can now see your cargo and ask for items."
                : "Your friend can no longer see your cargo.");
            RefreshView();
        }

        private void FriendAsks()
        {
            if (_deal.Done) return;
            if (!_theyAsked.Shared)
            {
                Say("Your friend can't see your cargo. Share it first.");
                return;
            }
            List<BasePickupItem> choices = Tradable(_cargoCopy);
            choices.RemoveAll(_theyAsked.Contains);
            if (choices.Count == 0 || _theyAsked.Full)
            {
                Say("Your friend has nothing more to ask for.");
                return;
            }
            BasePickupItem item = choices[UnityEngine.Random.Range(0, choices.Count)];
            _theyAsked.Ask(item);
            string tab = item.Storage == _cargoCopy.FridgeStorage
                ? "the fridge"
                : "tab " + (_cargoCopy.ShipCargo.IndexOf(item.Storage) + 1);
            Say("Your friend asks for " + NameOf(item) + " in " + tab + ".");
            RefreshView();
        }

        /// <summary>
        /// The pretend friend offers what we asked for first, then its other items. Once it has
        /// offered a few and we want nothing more, it takes everything back.
        /// </summary>
        private void FriendChanges()
        {
            if (_deal.Done) return;
            SpaceTime time = UI.Resolve<SpaceTime>();
            List<BasePickupItem> choices = Tradable(_friendCargo);
            string change;
            if (_iAsked.Count > 0)
            {
                BasePickupItem item = _iAsked.Items[0];
                _iAsked.Remove(item);
                change = "Your friend offered " + NameOf(item) + ", as you asked.";
                CargoCopy.Move(item, item.StackCount, _theirs, time);
            }
            else if (choices.Count > 0 && _theirs.Items.Count < MaxFriendStacks)
            {
                BasePickupItem item = choices[_nextFriendItem++ % choices.Count];
                change = "Your friend offered " + NameOf(item) + ".";
                CargoCopy.Move(item, item.StackCount, _theirs, time);
            }
            else if (!_theirs.Empty)
            {
                MoveAll(_theirs, _friendCargo.ShipCargo[0]);
                _theirs = NewOffer();
                change = "Your friend took back their offer.";
            }
            else
            {
                Say("The pretend friend needs items in your cargo to copy.");
                return;
            }
            bool hadAccept = _deal.IAccepted || _deal.TheyAccepted;
            _deal.ChangeTheirs(_theirs.Empty);
            Say(hadAccept ? change + " Both must accept again." : change);
            RefreshView();
        }

        private static List<BasePickupItem> Tradable(MagnumCargo cargo)
        {
            var result = new List<BasePickupItem>();
            foreach (ItemStorage tab in cargo.ShipCargo) result.AddRange(tab.Items);
            result.AddRange(cargo.FridgeStorage.Items);
            result.RemoveAll(item => item.Locked || ItemInteractionSystem.IsQuestItem(item));
            return result;
        }

        private static void MoveAll(ItemStorage from, ItemStorage to)
        {
            SpaceTime time = UI.Resolve<SpaceTime>();
            foreach (BasePickupItem item in new List<BasePickupItem>(from.Items))
                CargoCopy.Move(item, item.StackCount, to, time);
        }

        private static string NameOf(BasePickupItem item)
        {
            return Localization.Get("item." + item.Id + ".name");
        }

        /// <summary>Sorting can merge a stack our friend asked for into another. Point to that one instead.</summary>
        private void FollowMergedStacks()
        {
            foreach (BasePickupItem item in new List<BasePickupItem>(_theyAsked.Items))
                if (_cargoCopy.GetTab(item.Storage) == null)
                    _theyAsked.Replace(item, Tradable(_cargoCopy).Find(other => other.Id == item.Id));
        }

        private void FinishIfDone()
        {
            if (!_deal.Done) return;
            MoveAll(_theirs, MyOpenTab());
            MoveAll(_mine, _friendCargo.ShipCargo[0]);
            _iAsked.Share(false); // forgets the requests
            _theyAsked.Share(false);
            _mine = NewOffer();
            _theirs = NewOffer();
            Say("Practice trade complete. Your real cargo hasn't changed.");
        }

        /// <summary>The game calls this too, for example after changing tabs or sorting.</summary>
        public override void RefreshView()
        {
            base.RefreshView();
            _openTabs[_magnumCargo] = _activeShipCargo;
            FollowMergedStacks();
            if (ShowingFriend)
            {
                MagnumCargoTab tab = _friendCargo.GetTab(_activeShipCargo);
                _cargoTitle.text = Title("Friend: " + Localization.Get(tab.DefaultNameTag));
            }
            _minePanel.Grid.Initialize(_mine);
            _theirsPanel.Grid.Initialize(_theirs);

            _minePanel.Title.text = Title("You give: " + Status(_deal.IAccepted));
            _theirsPanel.Title.text = Title("Friend gives: " + Status(_deal.TheyAccepted));
            _acceptButton.SetRawCaption(_deal.Done ? "Start over" : _deal.IAccepted ? "Take back accept" : "Accept");
            _shareButton.SetRawCaption("Share my cargo: " + (_theyAsked.Shared ? "on" : "off"));
            _myCargoButton.SetRawCaption(_theyAsked.Count == 0 ? "My cargo" : "My cargo: " + _theyAsked.Count + " asked");
            _myCargoButton.SetHighlighted(!ShowingFriend);
            _friendCargoButton.SetHighlighted(ShowingFriend);
            foreach (var pair in _amountButtons) pair.Value.SetHighlighted(pair.Key == _amount);
        }

        private string Status(bool accepted)
        {
            return _deal.Done ? "traded" : accepted ? "accepted" : "not accepted";
        }

        private void Say(string text)
        {
            _message.text = text;
        }

        /// <summary>The game's titles have a cream first letter.</summary>
        private static string Title(string text)
        {
            return "<color=#FFFEC1>" + text[0] + "</color>" + text.Substring(1);
        }
    }
}
