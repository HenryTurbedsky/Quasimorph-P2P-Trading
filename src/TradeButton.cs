using System;
using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>The Trade button on the ship view, just above Spacecraft. A copy of that button.</summary>
    internal sealed class TradeButton : MonoBehaviour
    {
        private CommonButton _button, _shipButton, _mapButton, _storyButton;
        private ButtonHighlighter _alert; // the glowing frame the game uses for news
        private bool _alerting;
        private string _caption = "Trade";

        /// <summary>The game rebuilds the ship view each time the player comes back to the ship.</summary>
        public static void AddTo(SpaceHudScreen hud)
        {
            if (hud == null || hud.GetComponentInChildren<TradeButton>(true) != null) return;
            var ship = (CommonButton)TradeScreenBuilder.Read(hud, "_shipButton");
            CommonButton button = TradeScreenBuilder.CopyButton(ship.gameObject, ship.transform.parent, "Trade", Clicked);

            var trade = button.gameObject.AddComponent<TradeButton>();
            trade._button = button;
            trade._alert = button.GetComponent<ButtonHighlighter>();
            trade._shipButton = ship;
            trade._mapButton = (CommonButton)TradeScreenBuilder.Read(hud, "_starmapButton");
            trade._storyButton = (CommonButton)TradeScreenBuilder.Read(hud, "_endgameButton");
            button.transform.SetSiblingIndex(ship.transform.GetSiblingIndex()); // in case the game lines them up itself
            button.gameObject.SetActive(true);
        }

        private static void Clicked()
        {
            // Go to whichever has the news. If both do, the open trade comes first.
            TradeSession open = TradeSession.Current;
            bool toFriends = open == null || Invites.HasNews && !open.HasNews;
            string problem = toFriends ? FriendScreen.Open() : TradeScreen.Open(open.FriendId);
            if (problem != null) Debug.LogWarning("[QuasiTrade] " + problem);
        }

        private void LateUpdate()
        {
            // The game locks Spacecraft during part of its tutorial. Follow along.
            _button.SetInteractable(_shipButton.IsInteractable);

            TradeSession open = TradeSession.Current;
            int ready = Invites.ReadyCount;
            string caption = open != null ? "Trade: open" : Invites.AskedCount > 0 ? "Trade: invite" : ready > 0 ? "Trade: " + ready + " ready" : "Trade";
            if (_caption != caption)
            {
                _caption = caption;
                _button.SetRawCaption(caption);
            }
            // Every frame while there's news, because the game switches it off when the button is hidden.
            bool news = Invites.HasNews || open != null && open.HasNews;
            if (_alert != null && (news || _alerting)) _alert.Highlight(news);
            _alerting = news;

            // One step up from Spacecraft, the same distance as from System Map to Spacecraft.
            Vector3 step = Middle(_shipButton) - Middle(_mapButton);
            Vector3 target = Middle(_shipButton) + step;
            // Late in the game a story button appears. If it's in our place, go above it.
            if (_storyButton.gameObject.activeInHierarchy
                && Vector3.Distance(Middle(_storyButton), target) < step.magnitude * 0.9f)
                target += step;
            Vector3 move = target - Middle(_button);
            if (move.sqrMagnitude > 0.0001f) transform.position += move;
        }

        private static Vector3 Middle(CommonButton button)
        {
            var rect = (RectTransform)button.transform;
            return rect.TransformPoint(rect.rect.center);
        }
    }
}
