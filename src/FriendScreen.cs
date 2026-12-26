using System;
using System.Collections.Generic;
using MGSC;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QuasiTrade
{
    /// <summary>
    /// Lists the friends who are in the game, so the player can pick one to trade with.
    /// Inviting a real friend waits for the Steam connection test. TEST mode adds a pretend one.
    /// See TradeScreen for why the UIView group is a made-up number.
    /// </summary>
    [UIView((GameLoopGroup)7421, false, false)]
    public sealed class FriendScreen : MonoBehaviour
    {
        private const int Rows = 7;
        private const float RefreshSeconds = 3f;
        private const float PretendAnswerSeconds = 1.5f;
        private const string PretendName = "Pretend friend";

        private readonly List<CommonButton> _rows = new List<CommonButton>();
        private readonly List<RawImage> _pictures = new List<RawImage>();
        private readonly List<Action> _rowActions = new List<Action>();
        private List<SteamFriend> _friends = new List<SteamFriend>();
        private TextMeshProUGUI _message;
        private string _notice, _steamProblem;
        private int _page;
        private float _nextRefresh;
        private float _pretendAnswersAt; // 0 when we haven't invited the pretend friend

        /// <summary>Opens the list. Returns a message for the player, or null if it worked.</summary>
        public static string Open()
        {
            try
            {
                TradeScreenBuilder.GetOrBuild<FriendScreen>((screen, builder) => screen.Arrange(builder));
                UI.Chain<FriendScreen>().HideAll().Show();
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
            builder.FirstPanel.Title.text = TradeScreenBuilder.Title("Trade with a friend");
            for (int i = 0; i < Rows; i++)
            {
                int row = i;
                float rowTop = top - margin - row * rowHeight;
                _pictures.Add(builder.AddPicture(-98.5f, rowTop, pictureSize));
                _rows.Add(builder.AddButton("-", 11, rowTop - 2, 192, () => RowClicked(row)));
            }
            _message = builder.AddText(92, -73, 420, 14); // lines up with the window's left edge
        }

        private void OnEnable()
        {
            _notice = null;
            _page = 0;
            _pretendAnswersAt = 0;
            Refresh();
        }

        private void Update()
        {
            if (UI.IsAnyShowing(typeof(FriendScreen))) return;
            float now = Time.unscaledTime;
            if (_pretendAnswersAt > 0 && now >= _pretendAnswersAt)
            {
                _pretendAnswersAt = 0;
                _notice = TradeScreen.Open();
                if (_notice == null) return; // the trade screen has replaced this one
                Draw();
            }
            if (now >= _nextRefresh) Refresh();
        }

        private void Refresh()
        {
            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            try
            {
                _friends = SteamFriendList.Playing();
                _steamProblem = null;
            }
            catch (Exception e)
            {
                if (_steamProblem == null) Debug.LogWarning("[QuasiTrade] Couldn't read the friend list: " + e.Message);
                _friends.Clear();
                _steamProblem = "Can't reach Steam. Start the game through Steam to see your friends.";
            }
            Draw();
        }

        private void Draw()
        {
            var names = new List<string>();
            var actions = new List<Action>();
            var pictures = new List<Texture2D>();
            if (Settings.TestMode)
            {
                names.Add(PretendName + (TradeSession.Current == null ? " (TEST)" : " (TEST): trade open"));
                actions.Add(InvitePretendFriend);
                pictures.Add(SteamPictures.Mine());
            }
            foreach (SteamFriend friend in _friends)
            {
                string name = friend.Name;
                names.Add(name);
                actions.Add(() => Say("Can't invite " + name + " yet. Trading over Steam isn't ready."));
                pictures.Add(SteamPictures.Of(friend.Id));
            }

            // If they don't all fit, the last row turns the page.
            int perPage = names.Count > Rows ? Rows - 1 : Rows;
            int pages = Math.Max(1, (names.Count + perPage - 1) / perPage);
            _page %= pages;
            int first = _page * perPage;
            _rowActions.Clear();
            for (int i = 0; i < Rows; i++)
            {
                bool turnsPage = pages > 1 && i == Rows - 1;
                bool used = turnsPage || (i < perPage && first + i < names.Count);
                _rows[i].gameObject.SetActive(used);
                _pictures[i].texture = used && !turnsPage ? pictures[first + i] : null;
                _pictures[i].enabled = _pictures[i].texture != null;
                if (turnsPage)
                {
                    _rows[i].SetRawCaption("More friends (page " + (_page + 1) + " of " + pages + ")");
                    _rowActions.Add(TurnPage);
                }
                else if (used)
                {
                    _rows[i].SetRawCaption(names[first + i]);
                    _rowActions.Add(actions[first + i]);
                }
                else
                {
                    _rowActions.Add(null);
                }
            }

            _message.text = _notice ?? _steamProblem ?? (_friends.Count == 0
                ? "None of your Steam friends are in Quasimorph right now."
                : "Choose who to trade with.");
        }

        private void RowClicked(int row)
        {
            Action action = row < _rowActions.Count ? _rowActions[row] : null;
            if (action != null) action();
        }

        private void TurnPage()
        {
            _page++;
            Draw();
        }

        private void InvitePretendFriend()
        {
            if (TradeSession.Current != null)
            {
                string problem = TradeScreen.Open();
                if (problem != null) Say(problem);
                return;
            }
            if (_pretendAnswersAt > 0)
            {
                _pretendAnswersAt = 0;
                Say("You cancelled the invite.");
                return;
            }
            _pretendAnswersAt = Time.unscaledTime + PretendAnswerSeconds;
            Say("Waiting for " + PretendName + " to accept. Click again to cancel.");
        }

        private void Say(string text)
        {
            _notice = text;
            Draw();
        }
    }
}
