using System;
using System.Collections.Generic;
using System.Reflection;
using MGSC;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace QuasiTrade
{
    /// <summary>An item grid with a title, copied from the game's cargo panel.</summary>
    internal sealed class ItemPanel
    {
        public RectTransform Window;
        public ItemGrid Grid;
        public TextMeshProUGUI Title;
    }

    /// <summary>
    /// Builds our screen from copies of the game's own cargo screen, so it looks native.
    /// Sizes are in the game's UI units. The screen is 640 wide, and (0, 0) is its centre.
    /// </summary>
    internal sealed class TradeScreenBuilder
    {
        private const float GridMargin = 22; // space above and below the slots, together

        private readonly Transform _root;
        private readonly ItemPanel _firstPanel;
        private readonly GameObject _buttonTemplate;

        private TradeScreenBuilder(Transform root, ItemPanel firstPanel, GameObject buttonTemplate)
        {
            _root = root;
            _firstPanel = firstPanel;
            _buttonTemplate = buttonTemplate;
        }

        /// <summary>
        /// Copies the cargo screen and strips it down to one panel and the Back button. Then
        /// "arrange" adds the rest. Everything stays switched off until the game shows it.
        /// </summary>
        public static TradeScreen Build(ArsenalScreen source, Action<TradeScreen, TradeScreenBuilder> arrange)
        {
            // Copy into a switched-off parent, so none of the copied scripts start running yet.
            var holder = new GameObject("QuasiTradeHolder", typeof(RectTransform));
            holder.SetActive(false);
            holder.transform.SetParent(UI.ScreenRoot, false);
            try
            {
                GameObject root = Object.Instantiate(source.gameObject, holder.transform, false);
                root.name = nameof(TradeScreen);
                root.SetActive(false);

                var original = root.GetComponent<ArsenalScreen>();
                Transform window = Part(original, "_cargoWindow");
                Transform grid = Part(original, "_cargoItemGrid");
                Transform caption = Part(original, "_cargoCaption");
                Transform back = Part(original, "_backButton");
                Transform recycle = Part(original, "_recycleButton");
                var sort = (RectTransform)Part(original, "_sortArsenalButton");
                var manage = (RectTransform)Part(original, "_manageTabButton");
                Transform[] unwanted =
                {
                    recycle,
                    manage, // edits the real tab settings
                    Part(original, "_recycleInProgressBlock"),
                    Part(original, "_recycleInProgressText")
                };
                List<KeyValuePair<FieldInfo, object>> cargoFields = CargoScreenFields(original, source);
                if (!grid.IsChildOf(window) || !caption.IsChildOf(window))
                    throw new InvalidOperationException("the game's cargo panel is laid out differently. Did the game update?");
                Object.DestroyImmediate(original); // TradeScreen takes its place

                var keep = new[] { window, grid, caption, back };
                HideAllExcept(root.transform, keep);
                foreach (Transform part in unwanted)
                    if (!ContainsAny(part, keep)) part.gameObject.SetActive(false);
                foreach (CargoRemovalSlot bin in root.GetComponentsInChildren<CargoRemovalSlot>(true))
                    bin.gameObject.SetActive(false);
                foreach (ItemSlot leftover in grid.GetComponentsInChildren<ItemSlot>(true))
                    Object.DestroyImmediate(leftover.gameObject);
                var translation = caption.GetComponent<LocalizableLabel>();
                if (translation != null) Object.DestroyImmediate(translation); // would overwrite our text

                // Close the gap in the title bar where the tab settings button was.
                float gap = sort.anchoredPosition.x - manage.anchoredPosition.x;
                sort.anchoredPosition = manage.anchoredPosition;
                var bar = (RectTransform)caption.parent;
                bar.anchoredPosition += new Vector2(gap / 2, 0);
                bar.sizeDelta += new Vector2(gap, 0);

                back.GetComponent<CommonButton>().OnClick += (button, clicks) => UI.Back(true);

                var screen = root.AddComponent<TradeScreen>();
                foreach (var field in cargoFields) field.Key.SetValue(screen, field.Value);
                arrange(screen, new TradeScreenBuilder(root.transform, PanelFrom(window, caption), recycle.gameObject));
                root.transform.SetParent(UI.ScreenRoot, false);
                return screen;
            }
            finally
            {
                Object.Destroy(holder);
            }
        }

        /// <summary>The panel that came with the screen. Copy it before moving it.</summary>
        public ItemPanel FirstPanel { get { return _firstPanel; } }

        /// <summary>Another item panel, without the cargo's tabs and Sort button.</summary>
        public ItemPanel CopyPanel()
        {
            string titlePath = PathFrom(_firstPanel.Window, _firstPanel.Title.transform);
            Transform copy = Object.Instantiate(_firstPanel.Window.gameObject, _root, false).transform;
            Transform title = copy.Find(titlePath);
            foreach (ItemTabsView tabs in copy.GetComponentsInChildren<ItemTabsView>(true))
                Object.DestroyImmediate(tabs.gameObject);

            var bar = (RectTransform)title.parent;
            foreach (CommonButton button in bar.GetComponentsInChildren<CommonButton>(true))
                button.gameObject.SetActive(false);
            bar.anchoredPosition = new Vector2(0, bar.anchoredPosition.y);
            bar.sizeDelta = new Vector2(0, bar.sizeDelta.y);
            return PanelFrom(copy, title);
        }

        /// <summary>Puts a panel at the given centre and top edge, tall enough for the given slot height.</summary>
        public static void PlacePanel(ItemPanel panel, float x, float top, float slotsHeight)
        {
            Place(panel.Window, x, top, panel.Window.sizeDelta.x, slotsHeight + GridMargin);
            var grid = (RectTransform)panel.Grid.transform;
            grid.sizeDelta = new Vector2(grid.sizeDelta.x, slotsHeight);
            var scrollBar = (RectTransform)grid.GetComponentInChildren<CommonScrollBar>(true).transform;
            scrollBar.sizeDelta = new Vector2(scrollBar.sizeDelta.x, slotsHeight);
        }

        public CommonButton AddButton(string text, float x, float top, float width, Action clicked)
        {
            GameObject copy = Object.Instantiate(_buttonTemplate, _root, false);
            copy.name = text;
            var button = copy.GetComponent<HotkeyButton>();

            // The original has a hotkey. Ours don't, so remove the key and its icon.
            var keyPanel = (Component)Field(button, "_gameKeyPanel").GetValue(button);
            Field(button, "_gameKeyPanel").SetValue(button, null);
            Field(button, "_keyId").SetValue(button, "");
            if (keyPanel != null) Object.DestroyImmediate(keyPanel.gameObject);

            LocalizableLabel label = button.CaptionLabel;
            if (label == null) throw new InvalidOperationException("the game's button has no caption");
            Field(label, "_label").SetValue(label, ""); // or it would put the original caption back
            RectTransform labelRect = label.Text.rectTransform;
            labelRect.anchoredPosition = new Vector2(4, labelRect.anchoredPosition.y);
            labelRect.sizeDelta = new Vector2(width - 6, labelRect.sizeDelta.y);
            button.SetRawCaption(text);

            var rect = (RectTransform)copy.transform;
            Place(rect, x, top, width, rect.sizeDelta.y);
            button.OnClick += (sender, clicks) => clicked();
            copy.SetActive(true);
            return button;
        }

        public TextMeshProUGUI AddText(float x, float top, float width, float height)
        {
            GameObject copy = Object.Instantiate(_firstPanel.Title.gameObject, _root, false);
            copy.name = "Message";
            Place((RectTransform)copy.transform, x, top, width, height);
            return copy.GetComponent<TextMeshProUGUI>();
        }

        /// <summary>
        /// Everything the game's shared cargo code needs to run in our screen. Its parts come from
        /// our copy, and its links to the game's data from the original screen. Reading the whole
        /// list means that anything a game update adds comes along too.
        /// </summary>
        private static List<KeyValuePair<FieldInfo, object>> CargoScreenFields(ArsenalScreen copy, ArsenalScreen source)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var result = new List<KeyValuePair<FieldInfo, object>>();
            foreach (FieldInfo field in typeof(ScreenWithShipCargo).GetFields(flags))
            {
                if (field.IsDefined(typeof(SerializeField), true))
                    result.Add(new KeyValuePair<FieldInfo, object>(field, field.GetValue(copy)));
                else if (field.IsDefined(typeof(Inject), true))
                    result.Add(new KeyValuePair<FieldInfo, object>(field, field.GetValue(source)));
            }
            return result;
        }

        public static void Write(object owner, string field, object value)
        {
            Field(owner, field).SetValue(owner, value);
        }

        /// <summary>Reads a private field, looking through base classes too.</summary>
        public static object Read(object owner, string field)
        {
            return Field(owner, field).GetValue(owner);
        }

        private static ItemPanel PanelFrom(Transform window, Transform title)
        {
            return new ItemPanel
            {
                Window = (RectTransform)window,
                Grid = window.GetComponentInChildren<ItemGrid>(true),
                Title = title.GetComponent<TextMeshProUGUI>()
            };
        }

        private static void Place(RectTransform rect, float x, float top, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 1);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, top);
        }

        private static string PathFrom(Transform parent, Transform child)
        {
            var names = new List<string>();
            for (Transform t = child; t != parent; t = t.parent) names.Insert(0, t.name);
            return string.Join("/", names);
        }

        private static void HideAllExcept(Transform parent, Transform[] keep)
        {
            foreach (Transform child in parent)
            {
                bool wanted = Array.IndexOf(keep, child) >= 0;
                bool holdsWanted = ContainsAny(child, keep);
                child.gameObject.SetActive(wanted || holdsWanted);
                if (!wanted && holdsWanted) HideAllExcept(child, keep);
            }
        }

        /// <summary>True if any of the parts is this object or somewhere inside it.</summary>
        private static bool ContainsAny(Transform parent, Transform[] parts)
        {
            foreach (Transform part in parts)
                if (part.IsChildOf(parent)) return true;
            return false;
        }

        private static Transform Part(object owner, string field)
        {
            object value = Read(owner, field);
            var gameObject = value as GameObject;
            if (gameObject != null) return gameObject.transform;
            var component = value as Component;
            if (component != null) return component.transform;
            throw new InvalidOperationException("the game's cargo screen has no " + field + ". Did the game update?");
        }

        private static FieldInfo Field(object owner, string name)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type type = owner.GetType(); type != null; type = type.BaseType)
            {
                FieldInfo info = type.GetField(name, flags);
                if (info != null) return info;
            }
            throw new MissingFieldException(owner.GetType().Name, name);
        }
    }
}
