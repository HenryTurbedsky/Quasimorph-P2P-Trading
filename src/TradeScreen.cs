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
    /// The cargo side, with its tabs, names, sorting, dragging and hotkeys, is the game's own code
    /// (ScreenWithShipCargo) working on the real cargo, just like the game's own cargo screens.
    ///
    /// An offer only points at items. They stay in the cargo, and the offer panels show pictures
    /// of them. So a real item must never be dropped in a panel (CanDropItemInStorage), and a
    /// picture must never be picked up, or it would be a free copy (ItemGuard).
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

        private readonly List<RaycastResult> _underMouse = new List<RaycastResult>();
        private readonly Dictionary<MagnumCargo, ItemStorage> _openTabs = new Dictionary<MagnumCargo, ItemStorage>();
        private readonly Dictionary<BasePickupItem, BasePickupItem> _offeredByPicture = new Dictionary<BasePickupItem, BasePickupItem>();
        private readonly SlotMarkers _markers = new SlotMarkers();
        private ItemPanel _minePanel, _theirsPanel;
        private TextMeshProUGUI _cargoTitle, _message;
        private CommonButton[] _pretendButtons;
        private CommonButton _acceptButton, _myCargoButton, _friendCargoButton, _friendsButton;
        private CanvasGroup _group;

        private TradeSession _trade;
        private int _drawnVersion, _friendTabsVersion;
        private ItemStorage _myPictures, _theirPictures;
        private BasePickupItem _held;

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
                // Back goes to the ship. Otherwise this and the friend list could lead back to each other forever.
                UI.Chain<TradeScreen>().HideAll().Show().Fallback<SpaceHudScreen>();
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

            _myCargoButton = builder.AddButton("My cargo", left - 61, 139, 114, () => ShowCargo(_trade.MyCargo));
            _friendCargoButton = builder.AddButton("Friend's cargo", left + 61, 139, 114, () => ShowCargo(_trade.FriendCargo));

            _message = builder.AddText(0, -70, 480, 14);
            _acceptButton = builder.AddButton("Accept", right, -106, 150, AcceptClicked);
            builder.AddButton("End trade", right, -124, 150, EndTrade);

            // For practice trades: make the pretend friend do something.
            _pretendButtons = new[]
            {
                builder.AddButton("Friend accepts", left - 61, -106, 114, () => _trade.FriendAccepts()),
                builder.AddButton("Friend changes", left + 61, -106, 114, () => _trade.FriendChanges()),
                builder.AddButton("Friend asks", left - 61, -124, 114, () => _trade.FriendAsks())
            };
            _friendsButton = builder.AddButton("Friends", left + 61, -124, 114, OpenFriends);

            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();

            TradeScreenBuilder.Write(this, "_showResycleTab", false);
            // Mark this tutorial as seen, but only for us, so it neither pops up here nor
            // gets used up in the save.
            var tutorials = new StoryTriggers();
            tutorials.Pass("tutorial.pickup_pact");
            TradeScreenBuilder.Write(this, "_tutorialStoryTriggers", tutorials);
        }

        private void Load(TradeSession trade)
        {
            if (_trade != trade) _openTabs.Clear();
            _trade = trade;
            _held = null;
            foreach (CommonButton button in _pretendButtons) button.gameObject.SetActive(trade.Link == null);
            DrawOffers();
            ShowCargo(trade.MyCargo);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            _trade.SetViewing(true);
        }

        protected override void OnDisable()
        {
            base.OnDisable(); // puts back an item that's being dragged
            _held = null;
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
            // If someone else is waiting, show them.
            if (Invites.ReadyCount == 0 || FriendScreen.Open() != null) UI.Back(true);
        }

        private void OpenFriends()
        {
            string problem = FriendScreen.Open();
            if (problem != null) _trade.Say(problem);
        }

        private bool ShowingFriend { get { return _magnumCargo == _trade.FriendCargo; } }

        /// <summary>Points the game's cargo panel at our cargo or the friend's, on the tab last open there.</summary>
        private void ShowCargo(MagnumCargo cargo)
        {
            // First, while the panel still points at our cargo: this puts back an item being dragged.
            UI.Drag.Disable();
            _friendTabsVersion = _trade.FriendTabsVersion;
            if (cargo == _trade.FriendCargo && !_trade.IAsked.Shared && !_trade.Deal.Done)
                _trade.Say(_trade.Link.Joined
                    ? _trade.FriendName + " doesn't share their cargo. You only see what they offer."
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
                // The game's item menu can also disassemble items and unlock data disks. Ours only splits.
                // Nothing in the friend's cargo can be dragged, and nothing at all without the guard.
                if (ShowingFriend || !ItemGuard.Ready) UI.Drag.Disable();
                else UI.Drag.SetShowContextMenuCallback(ShowSplitMenu);
            }
        }

        /// <summary>Only our own cargo tabs. An item dropped anywhere else goes back where it was.</summary>
        protected override bool CanDropItemInStorage(BasePickupItem item, ItemStorage storage)
        {
            return !ShowingFriend && TradeSession.IsTabOf(_trade.MyCargo, storage) && base.CanDropItemInStorage(item, storage);
        }

        /// <summary>Ctrl+click works here, even though the game wants a mercenary for it.</summary>
        protected override bool AllowClickWithoutMerc { get { return true; } }

        protected override void DragControllerControlClickCallback(ItemSlot slot)
        {
            // With one of the game's settings this runs every frame, so it must not switch back and forth.
            if (IsMine(slot.Item) && _trade.MyOffer.CountOf(slot.Item) < slot.Item.StackCount) _trade.Offer(slot.Item);
        }

        private bool IsMine(BasePickupItem item)
        {
            return item != null && TradeSession.IsTabOf(_trade.MyCargo, item.Storage);
        }

        /// <summary>The game's own split menu, on right click.</summary>
        private void ShowSplitMenu(ItemSlot slot)
        {
            BasePickupItem item = slot.Item;
            if (!IsMine(item) || !item.IsStackable || item.StackCount < 2) return;
            if (TradeSession.IsReserved(item))
            {
                _trade.Say("Take that back before splitting it. Click it under You give.");
                return;
            }
            TradeScreenBuilder.Write(this, "_contextMenuItemSlot", slot); // the game splits the item in this slot
            UI.Get<CommonContextMenu>().AddSplitStacksCommand(item);
            UI.Chain<CommonContextMenu>().Show(true).SetBackgroundOrder(-1).SetBackOnBackgroundClick(true);
        }

        /// <summary>Fills "You give" and "Friend gives" with pictures of the offered items.</summary>
        private void DrawOffers()
        {
            _offeredByPicture.Clear();
            _myPictures = Pictures(_trade.MyOffer);
            _theirPictures = Pictures(_trade.TheirOffer);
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

            // If the game opens something on top, our screen must not react to clicks. The split
            // menu also needs the slots to stay as they are.
            bool onTop = !UI.IsAnyShowing(typeof(TradeScreen));
            _group.blocksRaycasts = onTop;
            if (!onTop) return;

            OfferWhenDropped();
            if (Input.GetMouseButtonDown(0) && !UI.Drag.IsDragging) Click(SlotUnderMouse());
            if (_drawnVersion == _trade.Version) return;
            DrawOffers();
            if (ShowingFriend && _friendTabsVersion != _trade.FriendTabsVersion) ShowCargo(_trade.FriendCargo);
            RefreshView();
        }

        /// <summary>
        /// The game puts an item dropped on "You give" back in the cargo, because it can't go there.
        /// That's what we want: the item stays, and we offer it.
        /// </summary>
        private void OfferWhenDropped()
        {
            BasePickupItem dropped = _held;
            _held = UI.Drag.DraggableItem;
            if (dropped == null || _held != null || !IsMine(dropped)) return;
            bool cancelled = Input.GetMouseButton(1) || Input.GetMouseButtonUp(1);
            if (!cancelled && RectTransformUtility.RectangleContainsScreenPoint(_minePanel.Window, Input.mousePosition, null))
                _trade.Offer(dropped);
        }

        private void Click(ItemSlot slot)
        {
            BasePickupItem item = slot == null ? null : slot.Item;
            BasePickupItem offered;
            if (item == null) return;
            if (item.Storage == _myPictures && _offeredByPicture.TryGetValue(item, out offered)) _trade.TakeBack(offered);
            else if (item.Storage != _activeShipCargo) return;
            else if (ShowingFriend) _trade.AskOrTakeBack(item);
            else if (!ItemGuard.Ready) _trade.Offer(item); // no dragging, so a plain click has to do
        }

        private void LateUpdate()
        {
            // Slots come and go while scrolling, so check every frame.
            _markers.Show(_cargoItemGrid, FrameOf);
            ColorHoveredSlot();
        }

        /// <summary>
        /// While an item is dragged, the game colours the slot under the mouse by whether the item
        /// could be put there. That's never true for our pictures, but a drop on "You give" does
        /// offer the item, so show green there if it would. "Friend gives" is always red.
        /// </summary>
        private void ColorHoveredSlot()
        {
            BasePickupItem dragged = UI.Drag.DraggableItem;
            if (dragged == null) return;
            ItemSlot slot = SlotUnderMouse();
            if (slot == null || (slot.Storage != _myPictures && slot.Storage != _theirPictures)) return;
            bool green = slot.Storage == _myPictures && _trade.CanOffer(dragged);
            object sprite = TradeScreenBuilder.Read(slot, green ? "_greenBgSprite" : "_blockedBgSprite");
            ((Image)TradeScreenBuilder.Read(slot, "_background")).sprite = (Sprite)sprite;
            TradeScreenBuilder.Write(slot, "_currentBg", sprite);
        }

        private Color? FrameOf(BasePickupItem item)
        {
            if ((ShowingFriend ? _trade.IAsked : _trade.TheyAsked).Contains(item)) return SlotMarkers.AskedFor;
            if ((ShowingFriend ? _trade.TheirOffer : _trade.MyOffer).CountOf(item) > 0) return SlotMarkers.Offered;
            return null;
        }

        private ItemSlot SlotUnderMouse()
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
            if (ShowingFriend)
            {
                MagnumCargoTab tab = _trade.FriendCargo.GetTab(_activeShipCargo);
                _cargoTitle.text = TradeScreenBuilder.Title("Friend: " + Localization.Get(tab.DefaultNameTag));
            }
            _minePanel.Grid.Initialize(_myPictures);
            _theirsPanel.Grid.Initialize(_theirPictures);

            TradeDeal deal = _trade.Deal;
            _minePanel.Title.text = Title("You give ", _trade.MyOffer, deal.IAccepted);
            _theirsPanel.Title.text = Title("Friend gives ", _trade.TheirOffer, deal.TheyAccepted);
            _acceptButton.SetRawCaption(deal.Done ? "New trade" : deal.Locked ? "Finishing..." : deal.IAccepted ? "Take back accept" : "Accept");
            int asked = _trade.TheyAsked.Count;
            _myCargoButton.SetRawCaption(asked == 0 ? "My cargo" : "My cargo: " + asked + " asked");
            _myCargoButton.SetHighlighted(!ShowingFriend);
            _friendCargoButton.SetHighlighted(ShowingFriend);
            int ready = Invites.ReadyCount;
            _friendsButton.SetRawCaption(ready == 0 ? "Friends" : "Friends: " + ready + " ready");
            _message.text = _trade.Message;
            _drawnVersion = _trade.Version;
        }

        private string Title(string start, TradeOffer<BasePickupItem> offer, bool accepted)
        {
            string status = _trade.Deal.Done ? "traded" : accepted ? "accepted" : "not accepted";
            return TradeScreenBuilder.Title(start + TradeSession.ValueOf(offer) + ": " + status);
        }
    }
}
