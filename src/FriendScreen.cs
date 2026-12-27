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
    /// Friends who invited the player are here too. TEST mode adds pretend friends.
    /// See TradeScreen for why the UIView group is a made-up number.
    /// </summary>
    [UIView((GameLoopGroup)7421, false, false)]
    public sealed class FriendScreen : MonoBehaviour
    {
        private const int Rows = 7;
        private const float RefreshSeconds = 3f;

        private readonly List<CommonButton> _rows = new List<CommonButton>();
        private readonly List<RawImage> _pictures = new List<RawImage>();
        private readonly List<Action> _rowActions = new List<Action>();
        private List<SteamFriend> _friends = new List<SteamFriend>();
        private TextMeshProUGUI _message;
        private string _notice, _steamProblem;
        private int _page;
        private float _nextRefresh;
        private int _drawnVersion;

        /// <summary>Opens the list. Returns a message for the player, or null if it worked.</summary>
        public static string Open()
        {
            try
            {
                TradeScreenBuilder.GetOrBuild<FriendScreen>((screen, builder) => screen.Arrange(builder));
                UI.Chain<FriendScreen>().HideAll().Show().Fallback<SpaceHudScreen>(); // see TradeScreen.Open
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
            if (_drawnVersion != Invites.Version)
            {
                _notice = null; // an answer is newer than what we said before
                Draw();
            }
            if (Time.unscaledTime >= _nextRefresh) Refresh();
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
            var shown = new HashSet<ulong>();
            if (Settings.TestMode)
            {
                for (ulong id = PretendFriends.First; id <= PretendFriends.Last; id++)
                {
                    ulong friend = id;
                    names.Add(PretendFriends.NameOf(friend) + StatusOf(friend));
                    actions.Add(() => FriendClicked(friend));
                    pictures.Add(SteamPictures.Mine());
                }
            }
            // First whoever has an invite, even if Steam doesn't show them in the game right now.
            var ids = new List<ulong>(Invites.Everyone);
            foreach (SteamFriend friend in _friends) ids.Add(friend.Id);
            foreach (ulong id in ids)
            {
                ulong friend = id;
                if (PretendFriends.Has(friend) || !shown.Add(friend)) continue;
                names.Add(Invites.NameOf(friend) + StatusOf(friend));
                actions.Add(() => FriendClicked(friend));
                pictures.Add(SteamPictures.Of(friend));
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

            _message.text = _notice ?? Invites.Message ?? _steamProblem ?? (names.Count == 0
                ? "None of your Steam friends are in Quasimorph right now."
                : "Click friends to invite them. You can invite several, then keep playing.");
            _drawnVersion = Invites.Version;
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

        private static bool IsTradingWith(ulong friend)
        {
            return TradeSession.Current != null && TradeSession.Current.FriendId == friend;
        }

        private static string StatusOf(ulong friend)
        {
            if (IsTradingWith(friend)) return ": trade open";
            switch (Invites.StateOf(friend))
            {
                case InviteState.Waiting:
                    return Invites.SeemsUnreachable(friend) ? ": no answer yet" : ": invited, " + Invites.MinutesLeft(friend) + " min";
                case InviteState.Asked: return ": wants to trade";
                case InviteState.Ready: return TradeNetwork.IsWaitingForUs(friend) ? ": waiting for you" : ": ready to trade";
                default: return "";
            }
        }

        private void FriendClicked(ulong friend)
        {
            string name = Invites.NameOf(friend);
            if (!IsTradingWith(friend))
            {
                switch (Invites.StateOf(friend))
                {
                    case InviteState.None:
                        Say(Invites.Send(friend) ?? "You invited " + name + ". You can close this and keep playing.");
                        return;
                    case InviteState.Asked:
                        if (!Invites.SayYes(friend)) return; // too late
                        break;
                    case InviteState.Waiting:
                        Invites.Cancel(friend);
                        Say("You cancelled the invite to " + name + ".");
                        return;
                }
                if (TradeSession.Current != null)
                {
                    Say("End your trade with " + TradeSession.Current.FriendName + " first. " + name + " will wait.");
                    return;
                }
            }
            string problem = TradeScreen.Open(friend);
            if (problem != null) Say(problem);
        }

        private void Say(string text)
        {
            _notice = text;
            Draw();
        }
    }
}
