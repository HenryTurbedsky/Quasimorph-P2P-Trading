using System;
using System.Collections.Generic;
using MGSC;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace QuasiTrade
{
    /// <summary>
    /// The trade window. It shows one open trade (TradeSession) and passes on what the player does.
    /// The left panel shows either side's items for trade, with the game's own code for cargo panels
    /// (ScreenWithShipCargo). The rest of our cargo is on more tabs, and theirs too if they show it.
    /// Once the trade is made, only what both gave is left, in the middle, under the other's picture and name.
    ///
    /// Everything on this screen is a picture, except on the tabs with our own cargo. A picture must
    /// never be picked up, or it would be a free copy, and an offered item must stay where it is. So dragging is always off here (and ItemGuard
    /// makes sure of it). Clicks do the work.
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

        private static readonly List<RaycastResult> _underMouse = new List<RaycastResult>();
        private readonly Dictionary<MagnumCargo, ItemStorage> _openTabs = new Dictionary<MagnumCargo, ItemStorage>();
        private readonly Dictionary<BasePickupItem, BasePickupItem> _offeredByPicture = new Dictionary<BasePickupItem, BasePickupItem>();
        private readonly Dictionary<BasePickupItem, BasePickupItem> _mineByPicture = new Dictionary<BasePickupItem, BasePickupItem>();
        private readonly SlotMarkers _markers = new SlotMarkers();
        private ItemPanel _minePanel, _theirsPanel;
        private TextMeshProUGUI _cargoTitle, _message, _madeWith;
        private RawImage _friendPicture;
        private ReadyStar _myStar, _theirStar;
        private CommonButton[] _pretendButtons;
        private CommonButton _acceptButton, _endButton, _myItemsButton, _friendItemsButton, _tradesButton;
        private CanvasGroup _group, _cargoGroup;

        private TradeSession _trade;
        private MagnumCargo _myItems; // pictures of our items for trade, then the tabs of our real cargo
        private int _drawnVersion, _drawnItems, _friendTabsVersion; // the first two only for DrawOffers
        private ItemStorage _myPictures, _theirPictures;

        /// <summary>Opens the trade with this person, or starts one. Returns a message for the player, or null if it worked.</summary>
        public static string Open(ulong friend)
        {
            if (PretendFriends.Has(friend) && !Settings.TestMode)
                return "To trade with a pretend friend, turn on TEST mode in the mod settings.";
            MagnumCargo cargo = TradeKeeper.Cargo;
            if (cargo == null) return "Ship cargo isn't loaded yet.";

            return Show(() => TradeSession.With(friend) ?? TradeSession.Start(cargo, friend));
        }

        /// <summary>The player gets the items of a trade that was made while they were away, and sees what it was.</summary>
        public static string Collect(Pickup pickup)
        {
            MagnumCargo cargo = TradeKeeper.Cargo;
            if (cargo == null) return "Ship cargo isn't loaded yet.";
            return Pickups.Collect(pickup, cargo) ?? Show(() => TradeSession.ResultOf(cargo, pickup));
        }

        private static string Show(Func<TradeSession> trade)
        {
            try
            {
                TradeScreen screen = TradeScreenBuilder.GetOrBuild<TradeScreen>((s, builder) => s.Arrange(builder));
                screen.Load(trade());
                HubScreen.Build();
                UI.Chain<TradeScreen>().HideAll().Show().Fallback<HubScreen>();
                return null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "Couldn't open the trade screen: " + e.Message;
            }
        }

        private const float Left = -124, Right = 124;

        private void Arrange(TradeScreenBuilder builder)
        {
            const float left = Left, right = Right;
            const float top = 88, fiveRows = 128;
            const float twoRows = 52; // exactly two rows, so they don't scroll

            _cargoTitle = builder.FirstPanel.Title;
            _minePanel = builder.CopyPanel();
            _theirsPanel = builder.CopyPanel();
            TradeScreenBuilder.PlacePanel(builder.FirstPanel, left, top, fiveRows);
            TradeScreenBuilder.PlacePanel(_minePanel, right, top, twoRows);
            TradeScreenBuilder.PlacePanel(_theirsPanel, right, -12, twoRows);

            _myItemsButton = builder.AddButton("My items", left - 61, 139, 114, () => ShowItems(_myItems));
            _friendItemsButton = builder.AddButton("Friend's items", left + 61, 139, 114, () => ShowItems(_trade.FriendCargo));

            _message = builder.AddText(0, -89, 480, 14);
            // Right of the boxes, halfway down their slots.
            _myStar = new ReadyStar(builder, right + 132, 62, 22);
            _theirStar = new ReadyStar(builder, right + 132, -38, 22);
            // Only once the trade is made, above the two boxes in the middle.
            _friendPicture = builder.AddPicture(-103, 142, 26);
            _madeWith = builder.AddParagraph(17, 142, 198, 28);
            _acceptButton = builder.AddButton("Accept", right, -106, 150, AcceptClicked);
            _endButton = builder.AddButton("End trade", right, -124, 150, EndTrade);

            // For practice trades: make the pretend friend do something.
            _pretendButtons = new[]
            {
                builder.AddButton("Friend accepts", left - 61, -106, 114, () => _trade.FriendAccepts()),
                builder.AddButton("Friend changes", left + 61, -106, 114, () => _trade.FriendChanges()),
                builder.AddButton("Friend picks", left - 61, -124, 114, () => _trade.FriendAsks())
            };
            _tradesButton = builder.AddButton("All trades", left + 61, -124, 114, () => UI.Back(true));

            _cargoGroup = builder.FirstPanel.Window.GetComponent<CanvasGroup>();
            if (_cargoGroup == null) _cargoGroup = builder.FirstPanel.Window.gameObject.AddComponent<CanvasGroup>();
            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();

            TradeScreenBuilder.Write(this, "_showResycleTab", false);
            TradeScreenBuilder.Write(this, "_showFridgeTab", false);
            TradeScreenBuilder.SkipTutorial(this);
        }

        private void Load(TradeSession trade)
        {
            if (_trade != trade) _openTabs.Clear();
            _trade = trade;
            _myItems = CargoCopy.OneTab(trade.MyCargo);
            for (int i = 0; i < trade.MyCargo.ShipCargo.Count; i++)
                AddRealTab(trade.MyCargo.ShipCargo[i], trade.MyCargo.Tabs[Math.Min(i, trade.MyCargo.Tabs.Count - 1)]);
            AddRealTab(trade.MyCargo.FridgeStorage, trade.MyCargo.FridgeTab);
            DrawOffers();
            ShowItems(_myItems);
        }

        /// <summary>Only to look at and click: dragging is off here, and so is sorting.</summary>
        private void AddRealTab(ItemStorage storage, MagnumCargoTab named)
        {
            _myItems.ShipCargo.Add(storage);
            MagnumCargoTab tab = CargoCopy.FriendTab(named);
            tab.Name = named.Name; // the player can rename them
            _myItems.Tabs.Add(tab);
        }

        /// <summary>Once traded, what both gave moves to the middle and the cargo makes room.</summary>
        private void ShowLayout(bool done)
        {
            // Not switched off, because the game's own code would switch it on again.
            _cargoGroup.alpha = done ? 0 : 1;
            _cargoGroup.blocksRaycasts = _cargoGroup.interactable = !done;
            foreach (RectTransform part in new[] { _minePanel.Window, _theirsPanel.Window,
                (RectTransform)_acceptButton.transform, (RectTransform)_endButton.transform })
                part.anchoredPosition = new Vector2(done ? 0 : Right, part.anchoredPosition.y);
            foreach (CommonButton button in new[] { _myItemsButton, _friendItemsButton, _tradesButton }) button.gameObject.SetActive(!done);
            foreach (CommonButton button in _pretendButtons) button.gameObject.SetActive(!done && _trade.Link == null);
            _endButton.SetRawCaption(done ? "Close trade" : "End trade");
            _madeWith.gameObject.SetActive(done);
            _friendPicture.gameObject.SetActive(done);
            if (!done) return;
            _madeWith.text = (_trade.Swapped ? "Trade made with" : "Practice trade with") + "\n" + _trade.FriendName;
            DrawFriendPicture();
        }

        /// <summary>Steam may still be loading it, so this runs until it's there.</summary>
        private void DrawFriendPicture()
        {
            _friendPicture.texture = Invites.PictureOf(_trade.FriendId);
            _friendPicture.enabled = _friendPicture.texture != null;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            _trade.SetViewing(true);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (_trade != null) _trade.SetViewing(false);
        }

        private void AcceptClicked()
        {
            if (_trade.Deal.Done && !PretendFriends.Has(_trade.FriendId) && Invites.StateOf(_trade.FriendId) != InviteState.Ready)
                _trade.Say(_trade.FriendName + " left. Invite them again to trade more.");
            else if (_trade.Deal.Done) Load(StartNew());
            else _trade.AcceptOrTakeBack();
        }

        private TradeSession StartNew()
        {
            TradeSession trade = TradeSession.With(_trade.FriendId); // they may have started the next one already
            if (trade == null || trade.Deal.Done) trade = TradeSession.Start(_trade.MyCargo, _trade.FriendId);
            trade.SetViewing(true);
            return trade;
        }

        private void EndTrade()
        {
            if (_trade.Busy)
            {
                _trade.Say("Finishing the trade. One moment.");
                return;
            }
            if (!_trade.IsResult)
            {
                _trade.End();
                Invites.Forget(_trade.FriendId);
            }
            UI.Back(true);
        }

        private bool OnRealTab { get { return !ShowingFriend && _activeShipCargo != _myItems.ShipCargo[0]; } }

        private bool ShowingFriend { get { return _magnumCargo == _trade.FriendCargo; } }

        /// <summary>Points the game's cargo panel at our items or the friend's, on the tab last open there.</summary>
        private void ShowItems(MagnumCargo cargo)
        {
            _friendTabsVersion = _trade.FriendTabsVersion;
            if (cargo == _trade.FriendCargo && !_trade.IAsked.Shared && !_trade.Deal.Done)
                _trade.Say(_trade.Link.Joined
                    ? "Waiting for " + _trade.FriendName + "'s items."
                    : _trade.FriendName + " hasn't opened the trade yet.");

            ItemStorage lastTab;
            _openTabs.TryGetValue(cargo, out lastTab);
            var tabs = (ItemTabsView)TradeScreenBuilder.Read(this, "_tabsView");
            tabs.RemoveTabs();
            TradeScreenBuilder.Write(this, "_magnumCargo", cargo);
            try
            {
                Configure(); // the game's: adds the tabs, shows the first and turns on dragging
                if (lastTab != null) tabs.TrySelectTab(lastTab);
            }
            finally
            {
                UI.Drag.Disable(); // these are only pictures
            }
        }

        protected override bool CanDropItemInStorage(BasePickupItem item, ItemStorage storage)
        {
            return false;
        }

        /// <summary>Fills "You give" and "Friend gives" with pictures of the offered items.</summary>
        private void DrawOffers()
        {
            _drawnVersion = TradeSession.AnyVersion;
            _drawnItems = TradeItems.Version;
            _offeredByPicture.Clear();
            _myPictures = Pictures(_trade.MyOffer);
            _theirPictures = Pictures(_trade.TheirOffer);

            _mineByPicture.Clear();
            ItemStorage tab = _myItems.ShipCargo[0];
            tab.RemoveAllItems();
            tab.Resize(TradeItems.Columns, TradeItems.Rows);
            foreach (BasePickupItem item in TradeItems.All) // in the same places as in the hub
                if (CargoCopy.TryPlaceCopy(tab, item, TradeItems.CellOf(item)))
                    _mineByPicture[tab.Items[tab.Items.Count - 1]] = item;
            // What they asked for from the rest of our cargo. Gets extra rows if everything's full.
            foreach (BasePickupItem item in _trade.TheyAsked.Items)
                if (!TradeItems.Contains(item) && CargoCopy.TryPlaceCopy(tab, item, -1))
                    _mineByPicture[tab.Items[tab.Items.Count - 1]] = item;
        }

        private ItemStorage Pictures(TradeOffer<BasePickupItem> offer)
        {
            var pictures = new ItemStorage(ItemStorageSource.ShipCargo, OfferColumns, OfferRows);
            int stackBonus = 0; // some ships allow bigger stacks
            foreach (BasePickupItem item in offer.Items)
                if (item.Storage != null) stackBonus = Math.Max(stackBonus, item.Storage.ConsumablesStackBonus);
            pictures.SetConsumablesStackBonus(stackBonus);
            foreach (BasePickupItem item in offer.Items)
                foreach (BasePickupItem picture in CargoCopy.TryAddCopy(pictures, item, offer.CountOf(item)))
                    _offeredByPicture[picture] = item;
            return pictures;
        }

        protected override void Update()
        {
            base.Update();
            if (!_trade.IsOpen)
            {
                UI.Back(true); // the trade ended, for example because of an error
                return;
            }

            // If the game opens something on top, our screen must not react to clicks.
            bool onTop = !UI.IsAnyShowing(typeof(TradeScreen));
            _group.blocksRaycasts = onTop;
            if (onTop && Input.GetMouseButtonDown(0)) Click(SlotUnderMouse());
            if (_trade.Deal.Done && _friendPicture.texture == null) DrawFriendPicture();
            if (_drawnVersion == TradeSession.AnyVersion && _drawnItems == TradeItems.Version) return;
            DrawOffers();
            if (ShowingFriend && _friendTabsVersion != _trade.FriendTabsVersion) ShowItems(_trade.FriendCargo);
            RefreshView();
        }

        private void Click(ItemSlot slot)
        {
            BasePickupItem item = slot == null ? null : slot.Item;
            BasePickupItem offered;
            if (item == null) return;
            if (item.Storage == _myPictures && _offeredByPicture.TryGetValue(item, out offered)) _trade.TakeBack(offered);
            else if (item.Storage != _activeShipCargo) return;
            else if (ShowingFriend) _trade.AskOrTakeBack(item);
            else if (_mineByPicture.TryGetValue(item, out offered) || OnRealTab && (offered = item) != null)
            {
                if (_trade.MyOffer.CountOf(offered) > 0) _trade.TakeBack(offered);
                else _trade.Offer(offered);
            }
        }

        private void LateUpdate()
        {
            // Slots come and go while scrolling, so check every frame.
            _markers.Show(_cargoItemGrid, FrameOf);
        }

        private Color? FrameOf(BasePickupItem item)
        {
            if (!ShowingFriend && !OnRealTab && !_mineByPicture.TryGetValue(item, out item)) return null;
            if ((ShowingFriend ? _trade.IAsked : _trade.TheyAsked).Contains(item)) return SlotMarkers.AskedFor;
            if ((ShowingFriend ? _trade.TheirOffer : _trade.MyOffer).CountOf(item) > 0) return SlotMarkers.Offered;
            return null;
        }

        public static ItemSlot SlotUnderMouse()
        {
            _underMouse.Clear();
            UI.Raycaster.Raycast(new PointerEventData(UI.EventSystem) { position = Input.mousePosition }, _underMouse);
            return _underMouse.Count == 0 ? null : _underMouse[0].gameObject.GetComponent<ItemSlot>();
        }

        /// <summary>The game calls this too, for example after changing tabs or dragging an item.</summary>
        public override void RefreshView()
        {
            base.RefreshView();
            _openTabs[_magnumCargo] = _activeShipCargo;
            if (OnRealTab) _cargoTitle.text = TradeScreenBuilder.Title("Your cargo: " + NameOfTab(_myItems));
            else if (!ShowingFriend) _cargoTitle.text = TradeScreenBuilder.Title("Your items for trade");
            else if (_activeShipCargo == _trade.FriendCargo.ShipCargo[0]) _cargoTitle.text = TradeScreenBuilder.Title("Friend's items for trade");
            else _cargoTitle.text = TradeScreenBuilder.Title("Friend's cargo: " + NameOfTab(_trade.FriendCargo));
            _minePanel.Grid.Initialize(_myPictures);
            _theirsPanel.Grid.Initialize(_theirPictures);

            TradeDeal deal = _trade.Deal;
            _minePanel.Title.text = TradeScreenBuilder.Title((deal.Done ? "You gave: " : "You give: ") + TradeSession.ValueOf(_trade.MyOffer));
            _theirsPanel.Title.text = TradeScreenBuilder.Title((deal.Done ? "You received: " : "Friend gives: ") + TradeSession.ValueOf(_trade.TheirOffer));
            _myStar.Show(!deal.Done, deal.IAccepted);
            _theirStar.Show(!deal.Done, deal.TheyAccepted);
            ShowLayout(deal.Done);
            _acceptButton.SetRawCaption(deal.Done ? "New trade" : deal.Locked ? "Finishing..." : deal.IAccepted ? "Take back accept" : "Accept");
            int asked = _trade.TheyAsked.Count;
            _myItemsButton.SetRawCaption(asked == 0 ? "My items" : "My items: " + asked + " asked");
            _myItemsButton.SetHighlighted(!ShowingFriend);
            _friendItemsButton.SetHighlighted(ShowingFriend);
            int more = Invites.ReadyCount + TradeSession.All.Count - 1;
            _tradesButton.SetRawCaption(more <= 0 ? "All trades" : "Trades: " + more + " more");
            _message.text = _trade.Message;
        }

        private string NameOfTab(MagnumCargo cargo)
        {
            MagnumCargoTab tab = cargo.GetTab(_activeShipCargo);
            return string.IsNullOrEmpty(tab.Name) ? Localization.Get(tab.DefaultNameTag) : tab.Name;
        }
    }
}
