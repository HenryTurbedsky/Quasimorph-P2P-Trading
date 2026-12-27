using System;
using System.Collections.Generic;
using MGSC;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QuasiTrade
{
    /// <summary>
    /// Lists the friends who are in the game, so the player can invite some to trade and see who accepted.
    /// Friends who invited the player are here too. Some friends hide which game they play, so there's
    /// a button to show every Steam friend. What happened shows on the friend's row. Only real problems get a pop-up.
    /// Also used to invite friends to a trade signal. Nothing is sent to anyone until the player invites them. TEST mode adds pretend friends.
    /// See TradeScreen for why the UIView group is a made-up number.
    /// </summary>
    [UIView((GameLoopGroup)7421, false, false)]
    public sealed class FriendScreen : MonoBehaviour
    {
        private const int Rows = 7;
        private const float RefreshSeconds = 3f;

        private readonly List<CommonButton> _rows = new List<CommonButton>();
        private readonly List<TextMeshProUGUI> _statuses = new List<TextMeshProUGUI>();
        private readonly List<RawImage> _pictures = new List<RawImage>();
        private readonly List<Action> _rowActions = new List<Action>();
        private List<SteamFriend> _friends = new List<SteamFriend>();
        private TextMeshProUGUI _title;
        private CommonButton _previousButton, _nextButton, _showAllButton;
        private bool _showAll, _forSignal;
        private bool _steamProblem;
        private int _page;
        private float _nextRefresh;
        private int _drawnVersion, _drawnSignals, _drawnTrades;

        /// <summary>Opens the list. Returns a message for the player, or null if it worked.</summary>
        /// <param name="forSignal">Whether to invite them to the player's trade signal instead of a trade.</param>
        public static string Open(bool forSignal = false)
        {
            try
            {
                HubScreen.Build();
                TradeScreenBuilder.GetOrBuild<FriendScreen>((s, builder) => s.Arrange(builder))._forSignal = forSignal;
                var chain = UI.Chain<FriendScreen>().HideAll().Show();
                if (forSignal) chain.Fallback<SignalScreen>();
                else chain.Fallback<HubScreen>();
                return null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "Couldn't open the friend list: " + e.Message;
            }
        }

        private void Arrange(TradeScreenBuilder builder)
        {
            const float top = 88, margin = 11, rowHeight = 19, pictureSize = 17;
            builder.MakePlainWindow(0, top, Rows * rowHeight + 2 * margin);
            _title = builder.FirstPanel.Title;
            for (int i = 0; i < Rows; i++)
            {
                int row = i;
                float rowTop = top - margin - row * rowHeight;
                _pictures.Add(builder.AddPicture(-98.5f, rowTop, pictureSize));
                _rows.Add(builder.AddButton("-", 11, rowTop - 2, 192, () => RowClicked(row)));
                _statuses.Add(builder.AddRightText(_rows[i]));
            }
            _previousButton = builder.AddButton("<", -88, -73, 30, () => TurnPage(-1));
            _showAllButton = builder.AddButton("Show all friends", 0, -73, 138, ShowAllClicked);
            _nextButton = builder.AddButton(">", 88, -73, 30, () => TurnPage(1));
        }

        private void OnEnable()
        {
            _page = 0;
            Invites.SetViewing(true);
            Refresh();
        }

        private void OnDisable()
        {
            Invites.SetViewing(false);
        }

        private void Update()
        {
            if (UI.IsAnyShowing(typeof(FriendScreen))) return;
            if (_forSignal && !Signals.Here)
            {
                UI.Back(true); // the signal ended
                return;
            }
            if (_drawnVersion != Invites.Version || _drawnSignals != Signals.Version || _drawnTrades != TradeSession.AnyVersion) Draw();
            if (Time.unscaledTime >= _nextRefresh) Refresh();
        }

        private void Refresh()
        {
            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            try
            {
                _friends = _showAll ? SteamFriendList.All() : SteamFriendList.Playing();
                _steamProblem = false;
            }
            catch (Exception e)
            {
                _friends.Clear();
                if (!_steamProblem)
                {
                    Debug.LogWarning("[QuasiTrade] Couldn't read the friend list: " + e.Message);
                    TradeSession.PopUp("Can't reach Steam. Start the game through Steam to see your friends.");
                }
                _steamProblem = true;
            }
            Draw();
        }

        private void Draw()
        {
            var names = new List<string>();
            var statuses = new List<string>();
            var actions = new List<Action>();
            var pictures = new List<Func<Texture2D>>(); // only loaded for the page that's showing
            var shown = new HashSet<ulong>();
            if (Settings.TestMode && !_forSignal)
            {
                for (ulong id = PretendFriends.First; id <= PretendFriends.Last; id++)
                {
                    ulong friend = id;
                    names.Add(PretendFriends.NameOf(friend));
                    statuses.Add(StatusOf(friend));
                    actions.Add(() => FriendClicked(friend));
                    pictures.Add(SteamPictures.Mine);
                }
            }
            // First whoever invited us, is ready or isn't in the list. Friends we just invited stay where
            // they are, or a double click would invite whoever took their place.
            var offline = new HashSet<ulong>();
            foreach (SteamFriend friend in _friends) if (!friend.Online) offline.Add(friend.Id);
            List<ulong> ids = Invites.Everyone.FindAll(id => !_forSignal
                && (Invites.StateOf(id) != InviteState.Waiting || !_friends.Exists(friend => friend.Id == id)));
            foreach (SteamFriend friend in _friends) ids.Add(friend.Id);
            foreach (ulong id in ids)
            {
                ulong friend = id;
                if (PretendFriends.Has(friend) || !shown.Add(friend)) continue;
                string status = StatusOf(friend);
                names.Add(Invites.NameOf(friend));
                statuses.Add(status == "" && offline.Contains(friend) ? "offline" : status);
                actions.Add(() => FriendClicked(friend));
                pictures.Add(() => SteamPictures.Of(friend));
            }

            int pages = Math.Max(1, (names.Count + Rows - 1) / Rows);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            int first = _page * Rows;
            _rowActions.Clear();
            for (int i = 0; i < Rows; i++)
            {
                bool used = first + i < names.Count;
                _rows[i].gameObject.SetActive(used);
                _pictures[i].texture = used ? pictures[first + i]() : null;
                _pictures[i].enabled = _pictures[i].texture != null;
                if (used)
                {
                    _rows[i].SetRawCaption(names[first + i]);
                    TradeScreenBuilder.SetRightText(_rows[i], _statuses[i], statuses[first + i]);
                }
                _rowActions.Add(used ? actions[first + i] : null);
            }
            _previousButton.gameObject.SetActive(_page > 0);
            _nextButton.gameObject.SetActive(_page < pages - 1);
            _showAllButton.SetRawCaption(_showAll ? "Show who's playing" : "Show all friends");
            _title.text = TradeScreenBuilder.Title((_forSignal ? "Invite to your signal" : "Trade with a friend")
                + (pages > 1 ? " (" + (_page + 1) + " of " + pages + ")" : ""));

            _drawnVersion = Invites.Version;
            _drawnSignals = Signals.Version;
            _drawnTrades = TradeSession.AnyVersion;
        }

        private void RowClicked(int row)
        {
            Action action = row < _rowActions.Count ? _rowActions[row] : null;
            if (action != null) action();
        }

        private void TurnPage(int by)
        {
            _page += by;
            Draw();
        }

        private void ShowAllClicked()
        {
            _showAll = !_showAll;
            _page = 0;
            Refresh();
        }

        private static bool IsTradingWith(ulong friend)
        {
            return TradeSession.With(friend) != null;
        }

        private string StatusOf(ulong friend)
        {
            if (!_forSignal) return Invites.StatusOf(friend);
            return Signals.Has(friend) ? "here" : Signals.WasInvited(friend) ? "invited" : "";
        }

        private void FriendClicked(ulong friend)
        {
            InviteState state = IsTradingWith(friend) ? InviteState.Ready : Invites.StateOf(friend);
            string problem = null;
            if (_forSignal) problem = Signals.InviteFriend(friend);
            else if (state == InviteState.None)
            {
                problem = Invites.Send(friend);
                if (problem == null) UI.Back(true); // the hub shows the invite
            }
            else if (state == InviteState.Waiting) Invites.Cancel(friend);
            else problem = HubScreen.Join(friend);
            if (problem != null) TradeSession.PopUp(problem);
        }
    }
}
