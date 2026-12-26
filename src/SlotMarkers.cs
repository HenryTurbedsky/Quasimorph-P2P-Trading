using System;
using System.Collections.Generic;
using MGSC;
using UnityEngine;
using UnityEngine.UI;

namespace QuasiTrade
{
    /// <summary>
    /// Yellow frames around chosen items in a grid. They're separate objects drawn on top,
    /// because the game shares its slots between screens and ours shouldn't leave changes on them.
    /// </summary>
    internal sealed class SlotMarkers
    {
        private static readonly Color FrameColor = new Color(1f, 0.85f, 0.2f);
        private readonly List<RectTransform> _frames = new List<RectTransform>();

        public void Show(ItemGrid grid, Func<BasePickupItem, bool> isMarked)
        {
            int used = 0;
            foreach (ItemSlot slot in grid.AllVisibleSlots)
            {
                if (slot.Item == null || !isMarked(slot.Item)) continue;
                if (used == _frames.Count) _frames.Add(NewFrame());
                RectTransform frame = _frames[used++];
                var target = (RectTransform)slot.transform;
                if (frame.parent != target.parent) frame.SetParent(target.parent, false);
                frame.pivot = target.pivot;
                frame.sizeDelta = target.rect.size;
                frame.localPosition = target.localPosition;
                frame.SetAsLastSibling(); // above slots added by scrolling
                frame.gameObject.SetActive(true);
            }
            for (int i = used; i < _frames.Count; i++) _frames[i].gameObject.SetActive(false);
        }

        private static RectTransform NewFrame()
        {
            var frame = (RectTransform)new GameObject("QuasiTradeMarker", typeof(RectTransform)).transform;
            frame.anchorMin = frame.anchorMax = new Vector2(0.5f, 0.5f);
            AddEdge(frame, new Vector2(0, 0), new Vector2(1, 0));
            AddEdge(frame, new Vector2(0, 1), new Vector2(1, 1));
            AddEdge(frame, new Vector2(0, 0), new Vector2(0, 1));
            AddEdge(frame, new Vector2(1, 0), new Vector2(1, 1));
            return frame;
        }

        private static void AddEdge(RectTransform frame, Vector2 from, Vector2 to)
        {
            var edge = new GameObject("Edge", typeof(RectTransform)).AddComponent<Image>();
            edge.color = FrameColor;
            edge.raycastTarget = false; // clicks must reach the slot below
            RectTransform rect = edge.rectTransform;
            rect.SetParent(frame, false);
            rect.anchorMin = from;
            rect.anchorMax = to;
            rect.pivot = new Vector2(from.x == to.x ? from.x : 0.5f, from.y == to.y ? from.y : 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = from.x == to.x ? new Vector2(1, 0) : new Vector2(0, 1);
        }
    }
}
