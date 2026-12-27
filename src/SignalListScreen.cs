using System;
using System.Collections.Generic;
using MGSC;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QuasiTrade
{
    /// <summary>
    /// The trade signals the player can join: on the left ones they're invited to and public ones, on
    /// the right what the chosen one is about. Typing four digits looks for that frequency.
    /// See TradeScreen for why the UIView group is a made-up number.
    /// </summary>
    [UIView((GameLoopGroup)7421, false, false)]
    public sealed class SignalListScreen : MonoBehaviour
    {
        private const int Rows = 7;
        private const float RefreshSeconds = 3f; // for the names, which Steam may still be loading
        private const float SearchEverySeconds = 10f;

        private readonly List<CommonButton> _rows = new List<CommonButton>();
        private readonly List<TextMeshProUGUI> _statuses = new List<TextMeshProUGUI>();
        private readonly List<Image> _icons = new List<Image>();
        private FrequencyField _field;
        private List<FoundSignal> _found = new List<FoundSignal>();
        private FoundSignal _chosen;
        private TextMeshProUGUI _title, _detailsTitle, _details, _message;
        private CommonButton _previousButton, _nextButton, _searchButton, _joinButton;
        private Image _makerIcon;
        private RawImage _makerPicture;
        private TextMeshProUGUI _maker;
        private string _notice;
        private int _page, _drawnSignals;
        private float _nextRefresh, _nextSearch;

        /// <summary>Opens the list. Returns a message for the player, or null if it worked.</summary>
        public static string Open()
        {
            try
            {
                HubScreen.Build();
                Build();
                UI.Chain<SignalListScreen>().HideAll().Show().Fallback<HubScreen>();
                return null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "Couldn't open the trade signals: " + e.Message;
            }
        }

        public static void Build()
        {
            TradeScreenBuilder.GetOrBuild<SignalListScreen>((screen, builder) => screen.Arrange(builder));
        }

        private void Arrange(TradeScreenBuilder builder)
        {
            const float left = -124, right = 124, top = 88, margin = 11, rowHeight = 19, iconSize = 17;
            const float height = Rows * rowHeight + 2 * margin;

            _detailsTitle = builder.AddPlainWindow(right, top, height); // before the first panel loses its slots
            builder.MakePlainWindow(left, top, height);
            _title = builder.FirstPanel.Title;
            for (int i = 0; i < Rows; i++)
            {
                int row = i;
                float rowTop = top - margin - row * rowHeight;
                _icons.Add(builder.AddSmallIcon(left - 98.5f, rowTop, iconSize));
                _rows.Add(builder.AddButton("-", left + 11, rowTop - 2, 192, () => RowClicked(row)));
                _statuses.Add(builder.AddRightText(_rows[i]));
            }
            _field = new FrequencyField(builder, left, 121, "Any", ClearFrequency, Search);
            _previousButton = builder.AddButton("<", left - 88, -73, 30, () => TurnPage(-1));
            _searchButton = builder.AddButton("Search again", left, -73, 138, Search);
            _nextButton = builder.AddButton(">", left + 88, -73, 30, () => TurnPage(1));
            builder.AddButton("Start a trade signal", left, -91, 138, StartOne);

            _makerPicture = builder.AddPicture(right - 95, top - margin - 2, iconSize);
            _makerIcon = builder.AddSmallIcon(right - 75, top - margin - 2, iconSize);
            _maker = builder.AddParagraph(right + 17, top - margin - 5, 160, 14);
            _details = builder.AddParagraph(right, top - margin - 26, 206, height - 2 * margin - 26);
            _joinButton = builder.AddButton("Join", right, -73, 150, JoinClicked);
            _message = builder.AddText(0, -112, 480, 14);
        }

        private void OnEnable()
        {
            _page = 0;
            _notice = null;
            _field.Frequency.Set("");
            Invites.SetViewing(true);
            Search();
        }

        private void OnDisable()
        {
            Invites.SetViewing(false);
        }

        private void Update()
        {
            if (UI.IsAnyShowing(typeof(SignalListScreen))) return;
            if (Signals.Here)
            {
                _notice = SignalScreen.Open(); // joining worked
                if (_notice == null) return;
                Signals.Leave();
            }
            if (Time.unscaledTime >= _nextSearch && (_field.Frequency.Complete || _field.Frequency.Typed == ""))
            {
                _nextSearch = Time.unscaledTime + SearchEverySeconds;
                Signals.SearchAgain(_field.Frequency.Complete ? _field.Frequency.Typed : null);
            }
            bool typed = _field.Type();
            if (typed && (_field.Frequency.Complete || _field.Frequency.Typed == "")) Search();
            else if (typed || _drawnSignals != Signals.Version || Time.unscaledTime >= _nextRefresh) Draw();
        }

        private void Draw()
        {
            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            _drawnSignals = Signals.Version;
            _found = Signals.Found;
            _chosen = _chosen == null ? null : _found.Find(found => found.Lobby == _chosen.Lobby);
            if (_chosen == null && _found.Count > 0) _chosen = _found[0];

            int pages = Math.Max(1, (_found.Count + Rows - 1) / Rows);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            for (int i = 0; i < Rows; i++)
            {
                FoundSignal found = _page * Rows + i < _found.Count ? _found[_page * Rows + i] : null;
                _rows[i].gameObject.SetActive(found != null);
                TradeScreenBuilder.SetIcon(_icons[i], found == null ? null : FactionList.IconOf(found.Info.Faction));
                if (found == null) continue;
                _rows[i].SetRawCaption(found.Info.Frequency + "  " + Invites.NameOf(found.Info.BroadcastBy));
                _rows[i].SetHighlighted(found == _chosen);
                TradeScreenBuilder.SetRightText(_rows[i], _statuses[i], found.InvitedBy != 0 ? "invited" : PeopleIn(found));
            }
            _previousButton.gameObject.SetActive(_page > 0);
            _nextButton.gameObject.SetActive(_page < pages - 1);
            _title.text = TradeScreenBuilder.Title("Trade signals" + (pages > 1 ? " (" + (_page + 1) + " of " + pages + ")" : ""));
            _searchButton.SetRawCaption(Signals.Searching ? "Searching..." : "Search again");
            DrawChosen();
            _message.text = _notice ?? Signals.Message ?? Invites.Message ?? "";
        }

        private void DrawChosen()
        {
            bool any = _chosen != null;
            _joinButton.gameObject.SetActive(any);
            _makerPicture.texture = any ? Invites.PictureOf(_chosen.Info.BroadcastBy) : null;
            _makerPicture.enabled = _makerPicture.texture != null;
            TradeScreenBuilder.SetIcon(_makerIcon, any ? FactionList.IconOf(_chosen.Info.Faction) : null);
            _maker.text = any ? "Broadcast by " + Invites.NameOf(_chosen.Info.BroadcastBy) : "";
            _detailsTitle.text = TradeScreenBuilder.Title(any ? "Signal " + _chosen.Info.Frequency : "No signal");
            if (!any)
            {
                _details.text = Signals.Searching ? ""
                    : !Settings.PublicRooms ? "Trade signals are off. Anyone can join one and see your items for trade, so you have to allow them in the mod settings first."
                    : "No signals found." + (Settings.FairInPublic ? " You only see ones for fair trades, because of your settings." : "");
                return;
            }
            SignalInfo info = _chosen.Info;
            _details.text = "Trading: " + SignalNames.List(info.Trading)
                + "\n\nLooking for: " + SignalNames.List(info.LookingFor)
                + "\n\n" + info.Room.TradeRule
                + "\n" + (info.Room.Access == RoomAccess.Public ? "Public" : "Private") + (_chosen.People > 0 ? ", " + PeopleIn(_chosen) + " people" : "")
                + (_chosen.InvitedBy == 0 ? "" : "\n" + Invites.NameOf(_chosen.InvitedBy) + " invited you");
            _joinButton.SetRawCaption(Signals.Waiting ? "Joining..." : "Join");
        }

        private static string PeopleIn(FoundSignal found)
        {
            return found.People + " of " + RoomRules.PlacesIn(found.Info.Room.Access);
        }

        private void Search()
        {
            _notice = null;
            _nextSearch = Time.unscaledTime + SearchEverySeconds;
            Signals.Search(_field.Frequency.Complete ? _field.Frequency.Typed : null);
            Draw();
        }

        private void ClearFrequency()
        {
            _field.Frequency.Set("");
            Search();
        }

        private void RowClicked(int row)
        {
            int index = _page * Rows + row;
            if (index >= _found.Count) return;
            _chosen = _found[index];
            Draw();
        }

        private void TurnPage(int by)
        {
            _page += by;
            Draw();
        }

        private void JoinClicked()
        {
            if (_chosen == null) return;
            _notice = Signals.Join(_chosen);
            Draw();
        }

        private void StartOne()
        {
            _notice = SignalMakerScreen.Open();
            if (_notice != null) Draw();
        }
    }
}
