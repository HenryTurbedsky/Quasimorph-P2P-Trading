using System;
using System.Collections.Generic;
using MGSC;
using TMPro;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Four boxes for the digits of a trade frequency, with a blinking line where the next one goes,
    /// and a button beside them. The player can type at any time. After the fourth digit, or a click
    /// on a box, typing starts again.
    /// </summary>
    internal sealed class FrequencyField
    {
        private const float BlinkSeconds = 0.5f;

        public readonly SignalFrequency Frequency = new SignalFrequency();

        private readonly List<CommonButton> _boxes = new List<CommonButton>();
        private bool _blink;
        private string _drawn;

        /// <param name="x">The middle of the row, which is 206 wide.</param>
        /// <param name="cleared">The player clicked a box, which empties them all.</param>
        public FrequencyField(TradeScreenBuilder builder, float x, float top, string button, Action buttonClicked, Action cleared)
        {
            TextMeshProUGUI label = builder.AddParagraph(x - 75, top - 2, 56, 14);
            label.text = "Frequency";
            for (int i = 0; i < SignalFrequency.Digits; i++)
            {
                CommonButton box = builder.AddButton("", x - 35 + i * 23, top, 21, () =>
                {
                    Frequency.Set("");
                    cleared();
                });
                box.CaptionLabel.Text.alignment = TextAlignmentOptions.Midline;
                _boxes.Add(box);
            }
            builder.AddButton(button, x + 76, top, 54, buttonClicked);
        }

        /// <summary>Call every frame. True if the player typed something.</summary>
        public bool Type()
        {
            bool typed = false;
            foreach (char key in Input.inputString) typed |= Frequency.Type(key);
            bool blink = Time.unscaledTime % (2 * BlinkSeconds) < BlinkSeconds;
            if (typed || blink != _blink || _drawn != Frequency.Typed) Draw(typed || blink);
            _blink = blink;
            return typed;
        }

        private void Draw(bool line)
        {
            _drawn = Frequency.Typed;
            for (int i = 0; i < _boxes.Count; i++)
            {
                bool next = i == _drawn.Length;
                _boxes[i].SetRawCaption(i < _drawn.Length ? _drawn[i].ToString() : next && line ? "_" : " ");
                _boxes[i].SetHighlighted(next);
            }
        }
    }
}
