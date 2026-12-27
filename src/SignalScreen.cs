using System;
using System.Collections.Generic;
using System.Linq;
using MGSC;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QuasiTrade
{
    /// <summary>
    /// The trade signal the player is in. Clicking a person on the left shows all their items for trade
    /// on the right. That's only looking: nothing is sent until the player presses the trade button.
    /// Clicking items marks them, to ask for them when the trade opens. The items are pictures, made
    /// from what the others' games say about them.
    /// See TradeScreen for why the UIView group is a made-up number.
    /// </summary>
    [UIView((GameLoopGroup)7421, false, false)]
    public sealed class SignalScreen : MonoBehaviour
    {
        private const int Rows = 7;
        private const float RefreshSeconds = 3f; // for names and pictures, which Steam may still be loading

        private readonly List<CommonButton> _rows = new List<CommonButton>();
        private readonly List<TextMeshProUGUI> _statuses = new List<TextMeshProUGUI>();
        private readonly List<RawImage> _pictures = new List<RawImage>();
        private readonly List<Image> _icons = new List<Image>();
        private readonly Dictionary<BasePickupItem, StackInfo> _byPicture = new Dictionary<BasePickupItem, StackInfo>();
        private readonly HashSet<StackInfo> _marked = new HashSet<StackInfo>();
        private readonly SlotMarkers _markers = new SlotMarkers();
        private ulong _chosen; // whose items are showing
        private List<SignalMember> _shown = new List<SignalMember>(); // on this page
        private ItemPanel _items;
        private TextMeshProUGUI _title, _about, _message;
        private CommonButton _previousButton, _nextButton, _tradeButton;
        private CanvasGroup _group;
        private string _notice, _drawnItems;
        private int _page, _drawnSignals, _drawnInvites, _drawnTrades;
        private float _nextRefresh;

        /// <summary>Opens the signal the player is in. Returns a message for the player, or null if it worked.</summary>
        public static string Open()
        {
            if (!Signals.Here) return "You aren't in a trade signal.";
            try
            {
                HubScreen.Build();
                TradeScreenBuilder.GetOrBuild<SignalScreen>((screen, builder) => screen.Arrange(builder));
                UI.Chain<SignalScreen>().HideAll().Show().Fallback<HubScreen>();
                return null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "Couldn't open the trade signal: " + e.Message;
            }
        }

        private void Arrange(TradeScreenBuilder builder)
        {
            const float left = -124, right = 124, top = 88, margin = 11, rowHeight = 19, pictureSize = 17;

            _items = builder.CopyPanel(); // before the first panel loses its slots
            TradeScreenBuilder.PlacePanel(_items, right, top, 26 * TradeItems.Rows - 2);
            builder.MakePlainWindow(left, top, Rows * rowHeight + 2 * margin);
            _title = builder.FirstPanel.Title;
            for (int i = 0; i < Rows; i++)
            {
                int row = i;
                float rowTop = top - margin - row * rowHeight;
                _pictures.Add(builder.AddPicture(left - 98.5f, rowTop, pictureSize));
                _icons.Add(builder.AddSmallIcon(left - 79.5f, rowTop, pictureSize));
                _rows.Add(builder.AddButton("-", left + 20.5f, rowTop - 2, 173, () => RowClicked(row)));
                _statuses.Add(builder.AddRightText(_rows[i]));
            }
            _previousButton = builder.AddButton("<", left - 88, -70, 30, () => TurnPage(-1));
            builder.AddButton("Invite friends", left, -70, 138, InviteFriends);
            _nextButton = builder.AddButton(">", left + 88, -70, 30, () => TurnPage(1));
            builder.AddButton("Leave signal", left, -88, 138, LeaveClicked);
            _tradeButton = builder.AddButton("-", right, -70, 214, TradeClicked);
            _about = builder.AddParagraph(right, -92, 214, 66);
            _message = builder.AddParagraph(left, -108, 214, 40);

            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        }

        private void OnEnable()
        {
            _notice = null;
            _drawnItems = null; // the game takes the slots back when the screen closes
            _marked.Clear();
            Invites.SetViewing(true);
            Draw();
        }

        private void OnDisable()
        {
            Invites.SetViewing(false);
        }

        private void Update()
        {
            // While the right-click menu is open, clicks are for that.
            bool onTop = !UI.IsAnyShowing(typeof(SignalScreen));
            _group.blocksRaycasts = onTop;
            if (!Signals.Here)
            {
                if (onTop) UI.Back(true); // we left, or it ended
                return;
            }
            if (onTop && Input.GetMouseButtonDown(0)) ItemClicked(TradeScreen.SlotUnderMouse());
            if (onTop && Input.GetMouseButtonDown(1)) RightClicked();
            if (_drawnInvites != Invites.Version) _notice = null; // an answer is newer than what we said before
            if (_drawnInvites != Invites.Version || _drawnSignals != Signals.Version || _drawnTrades != TradeSession.AnyVersion
                || Time.unscaledTime >= _nextRefresh) Draw();
        }

        private void Draw()
        {
            if (!Signals.Here) return;
            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            _drawnSignals = Signals.Version;
            _drawnInvites = Invites.Version;
            _drawnTrades = TradeSession.AnyVersion;
            SignalInfo info = Signals.Info;

            int pages = Math.Max(1, (Signals.Members.Count + Rows - 1) / Rows);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            // Someone else first, because the player knows their own items. The chosen one may have left.
            SignalMember chosen = Signals.Members.FirstOrDefault(member => member.Id == _chosen)
                ?? Signals.Members.FirstOrDefault(member => !IsUs(member.Id)) ?? Signals.Members.FirstOrDefault();
            if (chosen == null) return; // only just joined
            if (!IsUs(chosen.Id) || Signals.Members.Count > 1) _chosen = chosen.Id;
            _shown = Signals.Members.Skip(_page * Rows).Take(Rows).ToList();
            for (int i = 0; i < Rows; i++)
            {
                SignalMember member = i < _shown.Count ? _shown[i] : null;
                _rows[i].gameObject.SetActive(member != null);
                _pictures[i].texture = member == null ? null : Invites.PictureOf(member.Id);
                _pictures[i].enabled = _pictures[i].texture != null;
                TradeScreenBuilder.SetIcon(_icons[i], member == null ? null : FactionList.IconOf(member.Faction));
                if (member == null) continue;
                _rows[i].SetRawCaption(Invites.NameOf(member.Id));
                _rows[i].SetHighlighted(member.Id == chosen.Id);
                TradeScreenBuilder.SetRightText(_rows[i], _statuses[i], StatusOf(member.Id));
            }
            _previousButton.gameObject.SetActive(_page > 0);
            _nextButton.gameObject.SetActive(_page < pages - 1);
            _title.text = TradeScreenBuilder.Title("Signal " + info.Frequency + ": " + Signals.Members.Count + " of "
                + RoomRules.PlacesIn(info.Room.Access) + " people");
            _about.text = info.Room.TradeRule + ". " + (info.Room.Access == RoomAccess.Public ? "Public" : "Private") + ", broadcast by "
                + Invites.NameOf(info.BroadcastBy) + ".\nTrading: " + SignalNames.List(info.Trading)
                + "\nLooking for: " + SignalNames.List(info.LookingFor);
            _message.text = _notice ?? Invites.Message ?? "";

            // Not every time, or tooltips would close.
            string items = chosen.Id + " " + chosen.ItemsText;
            if (items != _drawnItems) DrawItems(chosen);
            _drawnItems = items;
            _items.Title.text = TradeScreenBuilder.Title(IsUs(chosen.Id) ? "Your items for trade" : Invites.NameOf(chosen.Id) + "'s items for trade");
            _tradeButton.gameObject.SetActive(!IsUs(chosen.Id));
            _tradeButton.SetRawCaption(TradeCaption(chosen.Id));
        }

        private void DrawItems(SignalMember member)
        {
            _byPicture.Clear();
            _marked.Clear();
            var storage = new ItemStorage(ItemStorageSource.ShipCargo, TradeItems.Columns, TradeItems.Rows);
            foreach (StackInfo stack in member.Items)
            {
                BasePickupItem item = StackCodec.Build(stack, stack.Count);
                if (item != null && CargoCopy.TryPlaceCopy(storage, item, -1)) // null if our game doesn't have it
                    _byPicture[storage.Items[storage.Items.Count - 1]] = stack;
            }
            _items.Grid.Initialize(storage);
        }

        private void LateUpdate()
        {
            // Slots come and go while scrolling, so check every frame.
            _markers.Show(_items.Grid, item =>
            {
                StackInfo stack;
                return _byPicture.TryGetValue(item, out stack) && _marked.Contains(stack) ? SlotMarkers.AskedFor : (Color?)null;
            });
        }

        private string TradeCaption(ulong person)
        {
            string asks = _marked.Count == 0 ? "" : _marked.Count == 1 ? ", ask for 1 item" : ", ask for " + _marked.Count + " items";
            if (TradeNetwork.IsIgnored(person)) return "You ignore them";
            if (TradeSession.With(person) != null) return "Open trade" + asks;
            switch (Invites.StateOf(person))
            {
                case InviteState.Waiting: return "Cancel invite";
                case InviteState.Asked: return "Accept their invite" + asks;
                case InviteState.Ready: return "Open trade" + asks;
                default: return "Invite to trade" + asks;
            }
        }

        private static bool IsUs(ulong person)
        {
            return person == TradeNetwork.Me;
        }

        private string StatusOf(ulong person)
        {
            if (IsUs(person)) return "you";
            if (TradeNetwork.IsIgnored(person)) return "ignored";
            string status = Invites.StatusOf(person);
            if (status == "" && _shown.Exists(member => member.Id == person && member.OnMission)) return "on a mission";
            // Anyone can take a friend's name, so say who really is one.
            return status != "" ? status : !PretendFriends.Has(person) && SteamFriendList.IsFriend(person) ? "friend" : "";
        }

        private void RowClicked(int row)
        {
            if (row >= _shown.Count) return;
            _chosen = _shown[row].Id;
            _notice = null;
            Draw();
        }

        private void ItemClicked(ItemSlot slot)
        {
            if (IsUs(_chosen)) return; // nothing to ask ourselves for
            StackInfo stack;
            if (slot == null || slot.Item == null || !Signals.Has(_chosen) || !_byPicture.TryGetValue(slot.Item, out stack)) return;
            if (Invites.StateOf(_chosen) == InviteState.Waiting)
            {
                Say("You can pick items when the trade opens.");
                return;
            }
            if (!_marked.Remove(stack))
            {
                if (_marked.Count >= TradeRequests<BasePickupItem>.Limit) return;
                _marked.Add(stack);
            }
            Draw();
        }

        /// <summary>Invites them, opens the trade if they're ready, or cancels the invite. The marked items are asked for once it opens.</summary>
        private void TradeClicked()
        {
            ulong person = _chosen;
            if (!Signals.Has(person)) return;
            if (TradeNetwork.IsIgnored(person))
            {
                Say("You ignore " + Invites.NameOf(person) + ". Right-click them to stop that.");
                return;
            }
            string problem = null;
            TradeSession trade = TradeSession.With(person);
            if (trade == null && Invites.StateOf(person) == InviteState.Waiting)
            {
                Invites.Cancel(person);
                Draw();
                return;
            }
            bool invite = trade == null && Invites.StateOf(person) == InviteState.None;
            if (invite) problem = Invites.Send(person);
            int marked = _marked.Count;
            if (problem == null && marked > 0 && (trade == null || !trade.Deal.Done)) Invites.Want(person, _marked.ToList());
            if (problem == null && !invite) problem = HubScreen.Join(person);
            else if (problem == null) problem = "Invited " + Invites.NameOf(person) + (marked == 0 ? "." : ". You'll ask for what you marked when the trade opens.");
            if (problem != null)
            {
                Draw();
                Say(problem);
                return;
            }
            trade = TradeSession.With(person);
            if (trade != null) trade.PickWanted(); // or as soon as their items arrive
        }

        private void RightClicked()
        {
            for (int i = 0; i < _shown.Count; i++)
            {
                if (!RectTransformUtility.RectangleContainsScreenPoint((RectTransform)_rows[i].transform, Input.mousePosition, null)) continue;
                ulong person = _shown[i].Id;
                if (IsUs(person)) return;
                var commands = new List<KeyValuePair<string, Action>>();
                if (Invites.StateOf(person) == InviteState.Waiting) commands.Add(TradeMenu.Command("Cancel invite", () => Invites.Cancel(person)));
                if (!PretendFriends.Has(person))
                {
                    if (!SteamFriendList.IsFriend(person)) commands.Add(TradeMenu.Command("Add friend on Steam", () => OpenSteam(person, true)));
                    commands.Add(TradeMenu.Command("Steam profile", () => OpenSteam(person, false)));
                }
                if (TradeNetwork.IsIgnored(person)) commands.Add(TradeMenu.Command("Stop ignoring", () => TradeNetwork.StopIgnoring(person)));
                else commands.Add(TradeMenu.Command("Ignore", () =>
                {
                    string problem = TradeNetwork.Ignore(person);
                    if (problem != null) Say(problem);
                }));
                TradeMenu.Show(commands.ToArray());
                return;
            }
        }

        private void OpenSteam(ulong person, bool addFriend)
        {
            if (!SteamFriendList.OpenOverlay(person, addFriend)) Say("This needs the Steam overlay. Turn it on in Steam's settings.");
        }

        private void TurnPage(int by)
        {
            _page += by;
            Draw();
        }

        private void InviteFriends()
        {
            string problem = Signals.IsPretend ? "This is a pretend signal, so nobody else can join." : FriendScreen.Open(true);
            if (problem != null) Say(problem);
        }

        private void LeaveClicked()
        {
            Signals.Leave();
        }

        private void Say(string text)
        {
            _notice = text;
            _message.text = text;
        }
    }
}
