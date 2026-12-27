using System;
using System.Collections.Generic;
using MGSC;
using UnityEngine;
using UnityEngine.UI;

namespace QuasiTrade
{
    /// <summary>
    /// Coloured frames around chosen items in a grid, with a badge: arrows for offered, a hand for asked for.
    /// They're separate objects drawn on top, because the game shares its slots between screens
    /// and ours shouldn't leave changes on them.
    /// </summary>
    internal sealed class SlotMarkers
    {
        public static readonly Color AskedFor = new Color(1f, 0.85f, 0.2f); // yellow
        public static readonly Color Offered = new Color(0.45f, 1f, 0.45f); // green

        public const string Name = "QuasiTradeMarker";

        private sealed class Marker
        {
            public RectTransform Frame;
            public Image[] Edges;
            public Image Badge;
        }

        private static Sprite _arrows, _hand;
        private readonly List<Marker> _markers = new List<Marker>();

        /// <summary>"colorOf" gives the frame's colour, or null for no frame.</summary>
        public void Show(ItemGrid grid, Func<BasePickupItem, Color?> colorOf)
        {
            int used = 0;
            foreach (ItemSlot slot in grid.AllVisibleSlots)
            {
                Color? color = slot.Item == null ? null : colorOf(slot.Item);
                if (color == null) continue;
                if (used == _markers.Count) _markers.Add(NewMarker());
                Marker marker = _markers[used++];
                RectTransform frame = marker.Frame;
                var target = (RectTransform)slot.transform;
                if (frame.parent != target.parent) frame.SetParent(target.parent, false);
                frame.pivot = target.pivot;
                frame.sizeDelta = target.rect.size;
                frame.localPosition = target.localPosition;
                frame.SetAsLastSibling(); // above slots added by scrolling
                foreach (Image edge in marker.Edges) edge.color = color.Value;
                SetBadge(marker.Badge, color == Offered);
                frame.gameObject.SetActive(true);
            }
            for (int i = used; i < _markers.Count; i++) _markers[i].Frame.gameObject.SetActive(false);
        }

        private static Marker NewMarker()
        {
            FindIcons();
            var frame = (RectTransform)new GameObject(Name, typeof(RectTransform)).transform;
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
            var edges = new[]
            {
                AddEdge(frame, new Vector2(0, 0), new Vector2(1, 0)),
                AddEdge(frame, new Vector2(0, 1), new Vector2(1, 1)),
                AddEdge(frame, new Vector2(0, 0), new Vector2(0, 1)),
                AddEdge(frame, new Vector2(1, 0), new Vector2(1, 1)),
            };
            return new Marker { Frame = frame, Edges = edges, Badge = AddBadge(frame) };
        }

        /// <summary>Top right, the one corner of a slot where the game shows nothing.</summary>
        private static Image AddBadge(RectTransform frame)
        {
            var badge = new GameObject("Badge", typeof(RectTransform)).AddComponent<Image>();
            badge.raycastTarget = false;
            RectTransform rect = badge.rectTransform;
            rect.SetParent(frame, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            return badge;
        }

        private static void SetBadge(Image badge, bool offered)
        {
            Sprite sprite = offered ? _arrows : _hand;
            badge.enabled = sprite != null;
            if (sprite == null || badge.sprite == sprite) return;
            badge.sprite = sprite;
            badge.rectTransform.sizeDelta = sprite.rect.size;
            // Just inside the frame. The hand's picture has an empty edge of its own.
            badge.rectTransform.anchoredPosition = offered ? new Vector2(-1, -1) : Vector2.zero;
        }

        private static void FindIcons()
        {
            if (_arrows == null) _arrows = Arrows();
            if (_hand == null) _hand = Hand();
            if (_arrows == null || _hand == null)
                Debug.LogWarning("[QuasiTrade] An icon wasn't found, so some marked items only get a frame.");
        }

        /// <summary>The yellow hand the game shows for robbery missions, or null if it's gone.</summary>
        private static Sprite Hand()
        {
            foreach (ProcMissionRecord mission in Data.ProcMissions)
                if (mission.ProcMissionType == ProceduralMissionType.Robbery && mission.ContentDescriptor != null)
                    return mission.ContentDescriptor.VersusSprite;
            return null;
        }

        /// <summary>The bright arrows from the game's "move to cargo" button, or null if they're gone.</summary>
        private static Sprite Arrows()
        {
            var screen = UI.Get<FastTradeScreen>();
            if (screen != null)
                foreach (CommonButton button in screen.GetComponentsInChildren<CommonButton>(true))
                    if (button.hoverBgSprite != null && button.hoverBgSprite.name == "exchButton_mouseOver")
                        return button.hoverBgSprite;
            return null;
        }

        private static Image AddEdge(RectTransform frame, Vector2 from, Vector2 to)
        {
            var edge = new GameObject("Edge", typeof(RectTransform)).AddComponent<Image>();
            edge.raycastTarget = false; // clicks must reach the slot below
            RectTransform rect = edge.rectTransform;
            rect.SetParent(frame, false);
            rect.anchorMin = from;
            rect.anchorMax = to;
            rect.pivot = new Vector2(from.x == to.x ? from.x : 0.5f, from.y == to.y ? from.y : 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = from.x == to.x ? new Vector2(1, 0) : new Vector2(0, 1);
            return edge;
        }
    }
}
