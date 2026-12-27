using System;
using System.Collections.Generic;
using System.Reflection;
using MGSC;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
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
    /// Builds our screens from copies of the game's own cargo screen, so it looks native.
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

        /// <summary>Our screen of this type, built first if needed.</summary>
        public static T GetOrBuild<T>(Action<T, TradeScreenBuilder> arrange) where T : MonoBehaviour
        {
            // The game empties this list and destroys our screens whenever the player leaves the ship.
            var views = (Dictionary<Type, object>)Read(SingletonMonoBehaviour<UI>.Instance, "_instantiatedViews");
            object existing;
            if (views.TryGetValue(typeof(T), out existing) && existing as T != null) return (T)existing;

            if (!TypeCache.UiViews.ContainsKey(typeof(T)))
                throw new InvalidOperationException("the game didn't register our screen");
            var source = UI.Get<ArsenalScreen>();
            if (source == null) throw new InvalidOperationException("the game's cargo screen is missing");

            T built = Build(source, arrange);
            views[typeof(T)] = built;
            return built;
        }

        /// <summary>
        /// Copies the cargo screen and strips it down to one panel and the Back button. Then
        /// "arrange" adds the rest. Everything stays switched off until the game shows it.
        /// </summary>
        private static T Build<T>(ArsenalScreen source, Action<T, TradeScreenBuilder> arrange) where T : MonoBehaviour
        {
            // Copy into a switched-off parent, so none of the copied scripts start running yet.
            var holder = new GameObject("QuasiTradeHolder", typeof(RectTransform));
            holder.SetActive(false);
            holder.transform.SetParent(UI.ScreenRoot, false);
            try
            {
                GameObject root = Object.Instantiate(source.gameObject, holder.transform, false);
                root.name = typeof(T).Name;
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
                Object.DestroyImmediate(original); // our screen takes its place

                var keep = new[] { window, grid, caption, back };
                HideAllExcept(root.transform, keep);
                foreach (Transform part in unwanted)
                    if (!ContainsAny(part, keep)) part.gameObject.SetActive(false);
                foreach (CargoRemovalSlot bin in root.GetComponentsInChildren<CargoRemovalSlot>(true))
                    bin.gameObject.SetActive(false);
                foreach (ItemSlot leftover in grid.GetComponentsInChildren<ItemSlot>(true))
                    Object.DestroyImmediate(leftover.gameObject);
                // Our own frames, if items were marked on the game's screen. Nothing would ever move the copies.
                foreach (RectTransform part in grid.GetComponentsInChildren<RectTransform>(true))
                    if (part != null && part.name == SlotMarkers.Name) Object.DestroyImmediate(part.gameObject);
                var translation = caption.GetComponent<LocalizableLabel>();
                if (translation != null) Object.DestroyImmediate(translation); // would overwrite our text

                // Close the gap in the title bar where the tab settings button was.
                float gap = sort.anchoredPosition.x - manage.anchoredPosition.x;
                sort.anchoredPosition = manage.anchoredPosition;
                var bar = (RectTransform)caption.parent;
                bar.anchoredPosition += new Vector2(gap / 2, 0);
                bar.sizeDelta += new Vector2(gap, 0);

                back.GetComponent<CommonButton>().OnClick += (button, clicks) => UI.Back(true);

                T screen = root.AddComponent<T>();
                if (screen is ScreenWithShipCargo)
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
            RemoveCargoControls(copy, title);
            return PanelFrom(copy, title);
        }

        /// <summary>Turns the screen's own panel into an empty window with a title.</summary>
        public void MakePlainWindow(float x, float top, float height)
        {
            RemoveCargoControls(_firstPanel.Window, _firstPanel.Title.transform);
            MakePlain(_firstPanel, x, top, height);
        }

        /// <summary>A second empty window. Call this before MakePlainWindow. Returns its title.</summary>
        public TextMeshProUGUI AddPlainWindow(float x, float top, float height)
        {
            ItemPanel panel = CopyPanel();
            MakePlain(panel, x, top, height);
            return panel.Title;
        }

        private static void MakePlain(ItemPanel panel, float x, float top, float height)
        {
            Object.DestroyImmediate(panel.Grid.gameObject);
            Place(panel.Window, x, top, panel.Window.sizeDelta.x, height);
        }

        private static void RemoveCargoControls(Transform window, Transform title)
        {
            foreach (ItemTabsView tabs in window.GetComponentsInChildren<ItemTabsView>(true))
                Object.DestroyImmediate(tabs.gameObject);

            var bar = (RectTransform)title.parent;
            foreach (CommonButton button in bar.GetComponentsInChildren<CommonButton>(true))
                button.gameObject.SetActive(false);
            bar.anchoredPosition = new Vector2(0, bar.anchoredPosition.y);
            bar.sizeDelta = new Vector2(0, bar.sizeDelta.y);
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
            CommonButton button = CopyButton(_buttonTemplate, _root, text, clicked);
            var rect = (RectTransform)button.transform;
            Place(rect, x, top, width, rect.sizeDelta.y);
            RectTransform label = button.CaptionLabel.Text.rectTransform;
            label.sizeDelta = new Vector2(width - 6, label.sizeDelta.y);
            button.gameObject.SetActive(true);
            return button;
        }

        /// <summary>Copies one of the game's buttons, without its hotkey. The copy starts switched off.</summary>
        public static CommonButton CopyButton(GameObject template, Transform parent, string text, Action clicked)
        {
            // Copy into a switched-off parent, so the copy doesn't start running with the original's hotkey.
            var holder = new GameObject("QuasiTradeHolder", typeof(RectTransform));
            holder.SetActive(false);
            holder.transform.SetParent(parent, false);
            GameObject copy = Object.Instantiate(template, holder.transform, false);
            copy.SetActive(false);
            copy.transform.SetParent(parent, false);
            Object.DestroyImmediate(holder);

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
            labelRect.anchoredPosition = new Vector2(4, labelRect.anchoredPosition.y); // where the key was
            button.SetRawCaption(text);
            button.OnClick += (sender, clicks) => clicked();
            return button;
        }

        public TextMeshProUGUI AddText(float x, float top, float width, float height)
        {
            GameObject copy = Object.Instantiate(_firstPanel.Title.gameObject, _root, false);
            copy.name = "Message";
            Place((RectTransform)copy.transform, x, top, width, height);
            return copy.GetComponent<TextMeshProUGUI>();
        }

        /// <summary>Several lines of small text, from the top left.</summary>
        public TextMeshProUGUI AddParagraph(float x, float top, float width, float height)
        {
            TextMeshProUGUI text = AddText(x, top, width, height);
            text.raycastTarget = false;
            text.enableAutoSizing = false;
            text.fontSize = _buttonTemplate.GetComponent<CommonButton>().CaptionLabel.Text.fontSize;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        /// <summary>A place for a small icon, such as a faction's. See SetIcon.</summary>
        public Image AddSmallIcon(float x, float top, float size)
        {
            Image icon = AddIcon();
            icon.name = "Icon";
            icon.preserveAspect = true;
            Place(icon.rectTransform, x, top, size, size);
            return icon;
        }

        public static void SetIcon(Image icon, Sprite sprite)
        {
            icon.sprite = sprite;
            icon.gameObject.SetActive(sprite != null);
        }

        /// <summary>A second text on a button, at its right edge. Goes where the button goes. See SetRightText.</summary>
        public TextMeshProUGUI AddRightText(CommonButton button)
        {
            TextMeshProUGUI caption = button.CaptionLabel.Text;
            TextMeshProUGUI text = AddText(0, 0, 0, 0);
            text.name = "RightText";
            text.raycastTarget = false; // clicks go to the button
            text.fontSize = caption.fontSize;
            text.color = caption.color;
            text.alignment = TextAlignmentOptions.MidlineRight;
            RectTransform rect = text.rectTransform;
            rect.SetParent(button.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(4, 0);
            rect.offsetMax = new Vector2(-4, 0);
            caption.overflowMode = TextOverflowModes.Ellipsis;
            caption.textWrappingMode = TextWrappingModes.NoWrap;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.gameObject.AddComponent<SameColor>().As = caption;
            return text;
        }

        /// <summary>The game recolors a button's caption under the mouse. This keeps the right text readable too.</summary>
        private sealed class SameColor : MonoBehaviour
        {
            public TextMeshProUGUI As;

            private void LateUpdate()
            {
                var text = GetComponent<TextMeshProUGUI>();
                if (As != null && text.color != As.color) text.color = As.color;
            }
        }

        /// <summary>Sets the right text, and cuts off a long caption before it runs into it.</summary>
        public static void SetRightText(CommonButton button, TextMeshProUGUI rightText, string text)
        {
            rightText.text = text;
            float room = text == "" ? 0 : rightText.GetPreferredValues(text).x + 6;
            button.CaptionLabel.Text.margin = new Vector4(0, 0, room, 0);
        }

        /// <summary>A square for a Steam picture. Steam's pictures are upside down, so this flips them.</summary>
        public RawImage AddPicture(float x, float top, float size)
        {
            var picture = new GameObject("Picture", typeof(RectTransform)).AddComponent<RawImage>();
            picture.transform.SetParent(_root, false);
            picture.uvRect = new Rect(0, 1, 1, -1);
            picture.raycastTarget = false;
            Place(picture.rectTransform, x, top, size, size);
            return picture;
        }

        /// <summary>A hidden picture that follows the mouse while the player moves an item.</summary>
        public Image AddIcon()
        {
            var icon = new GameObject("HeldItem", typeof(RectTransform)).AddComponent<Image>();
            icon.transform.SetParent(_root, false);
            icon.raycastTarget = false;
            icon.gameObject.SetActive(false);
            return icon;
        }

        /// <summary>The game's titles have a cream first letter.</summary>
        public static string Title(string text)
        {
            return "<color=#FFFEC1>" + text[0] + "</color>" + text.Substring(1);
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

        /// <summary>
        /// Marks the game's cargo tutorial as seen, but only for this screen, so it neither pops up
        /// here nor gets used up in the save.
        /// </summary>
        public static void SkipTutorial(ScreenWithShipCargo screen)
        {
            var tutorials = new StoryTriggers();
            tutorials.Pass("tutorial.pickup_pact");
            Write(screen, "_tutorialStoryTriggers", tutorials);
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
