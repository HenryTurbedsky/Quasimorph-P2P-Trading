using System;
using System.Collections.Generic;
using MGSC;
using TMPro;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Where the player sets up a trade signal: its frequency and rules on the left, its labels on the
    /// right. Signals are always public. Choices the player's settings don't allow aren't shown.
    /// See TradeScreen for why the UIView group is a made-up number.
    /// </summary>
    [UIView((GameLoopGroup)7421, false, false)]
    public sealed class SignalMakerScreen : MonoBehaviour
    {
        private const int Rows = 7;

        private readonly List<CommonButton> _rows = new List<CommonButton>();
        private readonly List<TextMeshProUGUI> _statuses = new List<TextMeshProUGUI>();
        private FrequencyField _field;
        private SignalLabels _labels = new SignalLabels();
        private List<string> _all = new List<string>();
        private TextMeshProUGUI _labelsTitle, _summary, _message, _fairText;
        private CommonButton _fairButton, _previousButton, _nextButton, _startButton;
        private bool _fair;
        private string _notice;
        private int _page, _drawnSignals;

        /// <summary>Opens the page. Returns a message for the player, or null if it worked.</summary>
        public static string Open()
        {
            if (!Settings.PublicRooms) return Signals.PublicOff;
            try
            {
                SignalListScreen.Build();
                TradeScreenBuilder.GetOrBuild<SignalMakerScreen>((screen, builder) => screen.Arrange(builder));
                UI.Chain<SignalMakerScreen>().HideAll().Show().Fallback<SignalListScreen>();
                return null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "Couldn't open the new signal page: " + e.Message;
            }
        }

        private void Arrange(TradeScreenBuilder builder)
        {
            const float left = -124, right = 124, top = 88, margin = 11, rowHeight = 19;
            const float height = Rows * rowHeight + 2 * margin;

            _labelsTitle = builder.AddPlainWindow(right, top, height); // before the first panel loses its slots
            builder.MakePlainWindow(left, top, height);
            builder.FirstPanel.Title.text = TradeScreenBuilder.Title("New trade signal");
            _field = new FrequencyField(builder, left, top - margin - 2, "Random", NewFrequency, Draw);
            _fairButton = builder.AddButton("Trades", left, top - margin - rowHeight - 2, 206, SwitchFair);
            _fairText = builder.AddRightText(_fairButton);
            _summary = builder.AddParagraph(left, top - margin - 2 * rowHeight - 5, 202, 5 * rowHeight - 5);
            _startButton = builder.AddButton("Start signal", left, -73, 150, StartClicked);

            for (int i = 0; i < Rows; i++)
            {
                int row = i;
                _rows.Add(builder.AddButton("-", right, top - margin - row * rowHeight - 2, 206, () => RowClicked(row)));
                _statuses.Add(builder.AddRightText(_rows[i]));
            }
            _previousButton = builder.AddButton("<", right - 88, -73, 30, () => TurnPage(-1));
            _nextButton = builder.AddButton(">", right + 88, -73, 30, () => TurnPage(1));
            _message = builder.AddText(0, -98, 480, 14);
        }

        private void OnEnable()
        {
            _all = SignalNames.All();
            _labels = new SignalLabels();
            _page = 0;
            _notice = null;
            _fair = false;
            _field.Frequency.Set(Settings.LastFrequency);
            if (!_field.Frequency.Complete) NewFrequency();
            else Draw();
        }

        private void Update()
        {
            if (UI.IsAnyShowing(typeof(SignalMakerScreen))) return;
            if (Signals.Here)
            {
                _notice = SignalScreen.Open(); // it's on the air
                if (_notice == null) return;
                Signals.Leave();
            }
            if (_field.Type() || _drawnSignals != Signals.Version) Draw();
        }

        /// <summary>The player's own setting makes it fair already, so there's no choice to show.</summary>
        private bool MustBeFair { get { return Settings.FairTradesOnly(RoomAccess.Public); } }

        private void Draw()
        {
            _drawnSignals = Signals.Version;
            _fairButton.gameObject.SetActive(!MustBeFair);
            TradeScreenBuilder.SetRightText(_fairButton, _fairText, _fair ? "fair ones only" : "any");
            _summary.text = Count("Trading", _labels.Trading) + "\n" + Count("Looking for", _labels.LookingFor)
                + "\nAnyone can join and see your items for trade.";
            _startButton.SetRawCaption(Signals.Waiting ? "Starting..." : _field.Frequency.Complete ? "Start signal" : "Type 4 digits first");
            _startButton.SetInteractable(!Signals.Waiting && _field.Frequency.Complete);

            int pages = Math.Max(1, (_all.Count + Rows - 1) / Rows);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            for (int i = 0; i < Rows; i++)
            {
                string label = _page * Rows + i < _all.Count ? _all[_page * Rows + i] : null;
                _rows[i].gameObject.SetActive(label != null);
                if (label == null) continue;
                bool trading = _labels.Trading.Contains(label), looking = _labels.LookingFor.Contains(label);
                _rows[i].SetRawCaption(SignalNames.Of(label) ?? "-");
                _rows[i].SetHighlighted(trading || looking);
                TradeScreenBuilder.SetRightText(_rows[i], _statuses[i], trading ? "trading" : looking ? "looking for" : "");
            }
            _previousButton.gameObject.SetActive(_page > 0);
            _nextButton.gameObject.SetActive(_page < pages - 1);
            _labelsTitle.text = TradeScreenBuilder.Title("Labels (" + (_page + 1) + " of " + pages + ")");
            _message.text = _notice ?? Signals.Message ?? ""; // only problems
        }

        private static string Count(string title, List<string> labels)
        {
            return title + " (" + labels.Count + " of " + SignalInfo.MaxLabels + "): " + SignalNames.List(labels);
        }

        private void NewFrequency()
        {
            _field.Frequency.Set(UnityEngine.Random.Range(0, 10000).ToString("0000"));
            Draw();
        }

        private void SwitchFair()
        {
            _fair = !_fair;
            Draw();
        }

        private void RowClicked(int row)
        {
            int index = _page * Rows + row;
            if (index >= _all.Count) return;
            _notice = null;
            _labels.Click(_all[index]); // does nothing when both are full, and the counts show that
            Draw();
        }

        private void TurnPage(int by)
        {
            _page += by;
            Draw();
        }

        private void StartClicked()
        {
            if (!_field.Frequency.Complete) return;
            _notice = Signals.Start(new SignalInfo
            {
                Frequency = _field.Frequency.Typed,
                Room = new TradeRoom(RoomAccess.Public, _fair || MustBeFair),
                Trading = new List<string>(_labels.Trading), LookingFor = new List<string>(_labels.LookingFor)
            });
            Draw();
        }
    }
}
