using System;
using System.Collections.Generic;
using System.Linq;
using MGSC;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Item = MGSC.BasePickupItem;

namespace QuasiTrade
{
    /// <summary>
    /// Where the Trade button leads. Left: ongoing trades and invites. Right: the player's items for
    /// trade, which can be dragged into another order. Those are pictures. The items stay in the cargo.
    /// See TradeScreen for why the UIView group is a made-up number.
    /// </summary>
    [UIView((GameLoopGroup)7421, false, false)]
    public sealed class HubScreen : MonoBehaviour
    {
        private const int Rows = 6;
        private const string OurTurn = "Waiting for you";
        private const float RefreshSeconds = 3f; // for the pictures, which Steam may still be loading

        private readonly List<CommonButton> _rows = new List<CommonButton>();
        private readonly List<TextMeshProUGUI> _statuses = new List<TextMeshProUGUI>();
        private readonly List<RawImage> _pictures = new List<RawImage>();
        private List<ulong> _friends = new List<ulong>();
        private readonly Dictionary<Item, Item> _byPicture = new Dictionary<Item, Item>();
        private ItemPanel _items;
        private ItemStorage _storage;
        private TextMeshProUGUI _message, _tradesTitle;
        private CommonButton _previousButton, _nextButton, _signalButton;
        private int _page;
        private Image _heldIcon;
        private CanvasGroup _group;
        private Item _held; // the real item whose picture is being moved
        private int _heldFrom;
        private string _notice;
        private float _nextRefresh;
        private int _drawnInvites, _drawnTrades, _drawnPickups, _drawnSignals, _drawnItems;

        /// <summary>Opens the hub. Returns a message for the player, or null if it worked.</summary>
        public static string Open()
        {
            try
            {
                Build();
                UI.Chain<HubScreen>().HideAll().Show().Fallback<SpaceHudScreen>();
                return null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "Couldn't open the trade screen: " + e.Message;
            }
        }

        /// <summary>The other screens go back to this one, so it has to exist.</summary>
        public static void Build()
        {
            TradeScreenBuilder.GetOrBuild<HubScreen>((screen, builder) => screen.Arrange(builder));
        }

        private void Arrange(TradeScreenBuilder builder)
        {
            const float left = -124, right = 124, top = 88;
            const float margin = 11, rowHeight = 19, pictureSize = 17;

            _items = builder.CopyPanel(); // before the first panel loses its slots
            TradeScreenBuilder.PlacePanel(_items, right, top, 26 * TradeItems.Rows - 2);
            builder.AddButton("Select items for trading", right, 121, 150, OpenItems);

            builder.MakePlainWindow(left, top, Rows * rowHeight + 2 * margin);
            _tradesTitle = builder.FirstPanel.Title;
            for (int i = 0; i < Rows; i++)
            {
                int row = i;
                float rowTop = top - margin - row * rowHeight;
                _pictures.Add(builder.AddPicture(left - 98.5f, rowTop, pictureSize));
                _rows.Add(builder.AddButton("-", left + 11, rowTop - 2, 192, () => RowClicked(row)));
                _statuses.Add(builder.AddRightText(_rows[i]));
            }
            _previousButton = builder.AddButton("<", left - 88, -56, 30, () => TurnPage(-1));
            builder.AddButton("Trade with a friend", left, -56, 138, OpenFriends);
            _nextButton = builder.AddButton(">", left + 88, -56, 30, () => TurnPage(1));
            _signalButton = builder.AddButton("Trade signals", left, -74, 138, OpenSignals);

            _message = builder.AddText(0, -102, 480, 14);
            _heldIcon = builder.AddIcon();
            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        }

        private void OnEnable()
        {
            _notice = null;
            Invites.SetViewing(true);
            Draw();
        }

        private void OnDisable()
        {
            LetGo();
            _storage = null; // the game takes the slots back when the screen closes, so draw them again next time
            Invites.SetViewing(false);
        }

        private void Update()
        {
            // While the right-click menu is open, clicks are for that.
            bool onTop = !UI.IsAnyShowing(typeof(HubScreen));
            _group.blocksRaycasts = onTop;
            if (!onTop) LetGo();
            else
            {
                if (Input.GetMouseButtonDown(1)) RightClicked();
                MoveHeldItem();
            }

            if (_drawnInvites != Invites.Version) _notice = null; // an answer is newer than what we said before
            if (_drawnInvites != Invites.Version || _drawnItems != TradeItems.Version
                || _drawnPickups != Pickups.Version || _drawnSignals != Signals.Version || _drawnTrades != TradeSession.AnyVersion || Time.unscaledTime >= _nextRefresh) Draw();
        }

        private void Draw()
        {
            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            bool itemsChanged = _storage == null || _drawnItems != TradeItems.Version;
            _drawnInvites = Invites.Version;
            _drawnItems = TradeItems.Version;
            _drawnTrades = TradeSession.AnyVersion;
            _drawnPickups = Pickups.Version;
            _drawnSignals = Signals.Version;

            _friends = Invites.Everyone;
            foreach (TradeSession trade in TradeSession.All)
                if (!_friends.Contains(trade.FriendId)) _friends.Add(trade.FriendId);
            foreach (Pickup pickup in Pickups.Waiting)
                if (!_friends.Contains(pickup.Friend)) _friends.Add(pickup.Friend);
            _friends = _friends.OrderBy(Order).ToList(); // keeps the order of equal ones, so rows don't jump around
            int pages = Math.Max(1, (_friends.Count + Rows - 1) / Rows);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            _friends = _friends.Skip(_page * Rows).Take(Rows).ToList();
            _previousButton.gameObject.SetActive(_page > 0);
            _nextButton.gameObject.SetActive(_page < pages - 1);
            _tradesTitle.text = TradeScreenBuilder.Title("Ongoing trades" + (pages > 1 ? " (" + (_page + 1) + " of " + pages + ")" : ""));
            for (int i = 0; i < Rows; i++)
            {
                bool used = i < _friends.Count;
                _rows[i].gameObject.SetActive(used);
                _pictures[i].texture = !used ? null : PretendFriends.Has(_friends[i]) ? SteamPictures.Mine() : SteamPictures.Of(_friends[i]);
                _pictures[i].enabled = _pictures[i].texture != null;
                if (!used) continue;
                _rows[i].SetRawCaption(Invites.NameOf(_friends[i]));
                TradeScreenBuilder.SetRightText(_rows[i], _statuses[i], StatusOf(_friends[i]));
            }

            _signalButton.SetRawCaption(Signals.Here ? "Signal " + Signals.Info.Frequency + ": " + Signals.Members.Count + " here"
                : Signals.InviteCount > 0 ? "Trade signals: " + Signals.InviteCount + " new" : "Trade signals");
            if (itemsChanged) DrawItems(); // not every time, or tooltips would close
            _items.Title.text = TradeScreenBuilder.Title("Items for trade: " + TradeItems.UsedCells
                + " of " + TradeItems.Columns * TradeItems.Rows);
            _message.text = _notice ?? Invites.Message ?? "";
        }

        private void DrawItems()
        {
            _byPicture.Clear();
            _storage = new ItemStorage(ItemStorageSource.ShipCargo, TradeItems.Columns, TradeItems.Rows);
            foreach (Item item in TradeItems.All)
                if (CargoCopy.TryPlaceCopy(_storage, item, TradeItems.CellOf(item)))
                    _byPicture[_storage.Items[_storage.Items.Count - 1]] = item;
            _items.Grid.Initialize(_storage);
        }

        // ---- Ongoing trades ----

        private static bool IsOpen(ulong friend)
        {
            return TradeSession.With(friend) != null;
        }

        private static int Order(ulong friend)
        {
            if (Pickups.With(friend) != null) return -1;
            if (IsOpen(friend)) return StatusOf(friend) == OurTurn ? 0 : 2;
            switch (Invites.StateOf(friend))
            {
                case InviteState.Ready: return 1;
                case InviteState.Asked: return 1;
                default: return 3;
            }
        }

        private static string StatusOf(ulong friend)
        {
            if (Pickups.With(friend) != null) return "Collect items";
            TradeSession trade = TradeSession.With(friend);
            if (trade != null)
            {
                if (trade.Deal.Done) return "Traded";
                if (TradeNetwork.IsOnMission(friend)) return "On a mission";
                return TradeTurn.IsOurs(trade.Deal.IAccepted, trade.Deal.TheyAccepted, trade.MyOffer.Empty, trade.TheirOffer.Empty)
                    ? OurTurn : "Waiting for them";
            }
            if (TradeNetwork.IsOnMission(friend) && Invites.StateOf(friend) != InviteState.Asked) return "On a mission";
            switch (Invites.StateOf(friend))
            {
                case InviteState.Waiting: return "Invited";
                case InviteState.Asked: return "Wants to trade";
                default: return OurTurn; // both agreed, and we haven't offered anything
            }
        }

        private void RowClicked(int row)
        {
            if (row >= _friends.Count) return;
            ulong friend = _friends[row];
            Pickup pickup = Pickups.With(friend);
            if (pickup != null) Say(TradeScreen.Collect(pickup) ?? "");
            else if (!IsOpen(friend) && Invites.StateOf(friend) == InviteState.Waiting)
                Say(Invites.NameOf(friend) + " hasn't answered yet. Right-click to cancel the invite.");
            else
            {
                string problem = Join(friend);
                if (problem != null) Say(problem);
            }
        }

        /// <summary>
        /// Opens the trade with a friend who invited us or accepted. Returns a message for the player,
        /// or null if it worked.
        /// </summary>
        public static string Join(ulong friend)
        {
            if (!IsOpen(friend))
            {
                if (Invites.StateOf(friend) == InviteState.Asked) Invites.SayYes(friend);
                if (Invites.StateOf(friend) != InviteState.Ready) return "That invite is no longer open.";
            }
            return TradeScreen.Open(friend);
        }

        private void TurnPage(int by)
        {
            _page += by;
            Draw();
        }

        private void OpenSignals()
        {
            string problem = Signals.Here ? SignalScreen.Open() : SignalListScreen.Open();
            if (problem != null) Say(problem);
        }

        private void OpenFriends()
        {
            string problem = FriendScreen.Open();
            if (problem != null) Say(problem);
        }

        private void OpenItems()
        {
            string problem = SelectScreen.Open();
            if (problem != null) Say(problem);
        }

        private void RightClicked()
        {
            if (_held != null)
            {
                LetGo();
                return;
            }
            Item item = ItemIn(TradeScreen.SlotUnderMouse());
            if (item != null)
            {
                TradeMenu.Show(TradeMenu.RemoveFromTrade(item));
                return;
            }
            for (int i = 0; i < Rows && i < _friends.Count; i++)
            {
                if (!RectTransformUtility.RectangleContainsScreenPoint((RectTransform)_rows[i].transform, Input.mousePosition, null)) continue;
                ulong friend = _friends[i];
                Pickup pickup = Pickups.With(friend);
                if (pickup != null)
                {
                    // Only if there's no other way, for example without a mod. Otherwise items would be doubled.
                    if (!Pickups.CanMake(pickup)) TradeMenu.Show(TradeMenu.Command("Keep my items instead", () => Pickups.Cancel(pickup)));
                }
                else if (IsOpen(friend)) TradeMenu.Show(TradeMenu.Command("End trade", () => EndTrade(friend)));
                else TradeMenu.Show(TradeMenu.Command(Invites.StateOf(friend) == InviteState.Waiting ? "Cancel invite" : "Say no",
                    () => Invites.Cancel(friend)));
                return;
            }
        }

        private void EndTrade(ulong friend)
        {
            TradeSession trade = TradeSession.With(friend);
            if (trade == null) return;
            if (trade.Busy)
            {
                Say("Finishing the trade. One moment.");
                return;
            }
            trade.End();
            Invites.Forget(friend);
        }

        // ---- Moving items around ----

        private Item ItemIn(ItemSlot slot)
        {
            Item item = null;
            if (slot != null && slot.Item != null) _byPicture.TryGetValue(slot.Item, out item);
            return item;
        }

        /// <summary>Works like the game's cargo: hold and drag, or click the item and then its new place.</summary>
        private void MoveHeldItem()
        {
            if (_held != null && !TradeItems.Contains(_held)) LetGo(); // traded in the meantime
            bool down = Input.GetMouseButtonDown(0), up = Input.GetMouseButtonUp(0);
            if (down || up)
            {
                ItemSlot slot = TradeScreen.SlotUnderMouse();
                bool here = slot != null && slot.transform.IsChildOf(_items.Grid.transform);
                int cell = here ? slot.CellPos.Y * TradeItems.Columns + slot.CellPos.X : -1;
                if (_held == null)
                {
                    if (down && here) PickUp(slot, cell);
                }
                else if (down || cell != _heldFrom)
                {
                    if (here) TradeItems.Move(_held, cell);
                    LetGo();
                }
            }
            if (_held == null) return;
            Vector2 at;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, Input.mousePosition, null, out at);
            _heldIcon.rectTransform.localPosition = at;
        }

        private void PickUp(ItemSlot slot, int cell)
        {
            _held = ItemIn(slot);
            if (_held == null) return;
            _heldFrom = cell;
            _heldIcon.sprite = slot.Icon.sprite;
            _heldIcon.rectTransform.sizeDelta = slot.Icon.rectTransform.sizeDelta;
            _heldIcon.transform.SetAsLastSibling();
            _heldIcon.gameObject.SetActive(true);
        }

        private void LetGo()
        {
            _held = null;
            if (_heldIcon != null) _heldIcon.gameObject.SetActive(false);
        }

        private void Say(string text)
        {
            _notice = text;
            _message.text = text;
        }
    }
}
