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
    /// The trade window. It shows the open trade (TradeSession) and passes on what the player does.
    /// The left panel shows either side's items for trade, with the game's own code for cargo panels
    /// (ScreenWithShipCargo). If a friend shows their entire cargo, the rest is on more tabs.
    ///
    /// Everything on this screen is a picture. The real items stay in the cargo, and a picture must
    /// never be picked up, or it would be a free copy. So dragging is always off here (and ItemGuard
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
        private TextMeshProUGUI _cargoTitle, _message;
        private CommonButton[] _pretendButtons;
        private CommonButton _acceptButton, _myItemsButton, _friendItemsButton, _tradesButton;
        private CanvasGroup _group;

        private TradeSession _trade;
        private MagnumCargo _myItems; // pictures of our items for trade
        private int _drawnVersion, _drawnItems, _friendTabsVersion;
        private ItemStorage _myPictures, _theirPictures;

        /// <summary>Opens the current trade, or starts one with this friend. Returns a message for the player, or null if it worked.</summary>
        public static string Open(ulong friend)
        {
            if (PretendFriends.Has(friend) && !Settings.TestMode)
                return "To trade with a pretend friend, turn on TEST mode in the mod settings.";
            var cargo = UI.Resolve<MagnumCargo>();
            if (cargo == null) return "Ship cargo isn't loaded yet.";

            try
            {
                TradeScreen screen = TradeScreenBuilder.GetOrBuild<TradeScreen>((s, builder) => s.Arrange(builder));
                screen.Load(TradeSession.Current ?? TradeSession.Start(cargo, friend));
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

            _myItemsButton = builder.AddButton("My items", left - 61, 139, 114, () => ShowItems(_myItems));
            _friendItemsButton = builder.AddButton("Friend's items", left + 61, 139, 114, () => ShowItems(_trade.FriendCargo));

            _message = builder.AddText(0, -89, 480, 14);
            _acceptButton = builder.AddButton("Accept", right, -106, 150, AcceptClicked);
            builder.AddButton("End trade", right, -124, 150, EndTrade);

            // For practice trades: make the pretend friend do something.
            _pretendButtons = new[]
            {
                builder.AddButton("Friend accepts", left - 61, -106, 114, () => _trade.FriendAccepts()),
                builder.AddButton("Friend changes", left + 61, -106, 114, () => _trade.FriendChanges()),
                builder.AddButton("Friend picks", left - 61, -124, 114, () => _trade.FriendAsks())
            };
            _tradesButton = builder.AddButton("All trades", left + 61, -124, 114, () => UI.Back(true));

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
            foreach (CommonButton button in _pretendButtons) button.gameObject.SetActive(trade.Link == null);
            DrawOffers();
            ShowItems(_myItems);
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
            TradeSession trade = TradeSession.Start(_trade.MyCargo, _trade.FriendId);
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
            TradeSession.End();
            Invites.Forget(_trade.FriendId);
            UI.Back(true);
        }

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
            if (TradeSession.Current != _trade)
            {
                UI.Back(true); // the trade ended, for example because of an error
                return;
            }

            // If the game opens something on top, our screen must not react to clicks.
            bool onTop = !UI.IsAnyShowing(typeof(TradeScreen));
            _group.blocksRaycasts = onTop;
            if (!onTop) return;

            if (Input.GetMouseButtonDown(0)) Click(SlotUnderMouse());
            if (_drawnVersion == _trade.Version && _drawnItems == TradeItems.Version) return;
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
            else if (_mineByPicture.TryGetValue(item, out offered))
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
            if (!ShowingFriend && !_mineByPicture.TryGetValue(item, out item)) return null;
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
            if (!ShowingFriend) _cargoTitle.text = TradeScreenBuilder.Title("Your items for trade");
            else if (_activeShipCargo == _trade.FriendCargo.ShipCargo[0]) _cargoTitle.text = TradeScreenBuilder.Title("Friend's items for trade");
            else _cargoTitle.text = TradeScreenBuilder.Title("Friend's cargo: "
                + Localization.Get(_trade.FriendCargo.GetTab(_activeShipCargo).DefaultNameTag));
            _minePanel.Grid.Initialize(_myPictures);
            _theirsPanel.Grid.Initialize(_theirPictures);

            TradeDeal deal = _trade.Deal;
            _minePanel.Title.text = Title("You give ", _trade.MyOffer, deal.IAccepted);
            _theirsPanel.Title.text = Title("Friend gives ", _trade.TheirOffer, deal.TheyAccepted);
            _acceptButton.SetRawCaption(deal.Done ? "New trade" : deal.Locked ? "Finishing..." : deal.IAccepted ? "Take back accept" : "Accept");
            int asked = _trade.TheyAsked.Count;
            _myItemsButton.SetRawCaption(asked == 0 ? "My items" : "My items: " + asked + " asked");
            _myItemsButton.SetHighlighted(!ShowingFriend);
            _friendItemsButton.SetHighlighted(ShowingFriend);
            int ready = Invites.ReadyCount;
            _tradesButton.SetRawCaption(ready == 0 ? "All trades" : "Trades: " + ready + " more");
            _message.text = _trade.Message;
            _drawnVersion = _trade.Version;
            _drawnItems = TradeItems.Version;
        }

        private string Title(string start, TradeOffer<BasePickupItem> offer, bool accepted)
        {
            string status = _trade.Deal.Done ? "traded" : accepted ? "accepted" : "not accepted";
            return TradeScreenBuilder.Title(start + TradeSession.ValueOf(offer) + ": " + status);
        }
    }
}
