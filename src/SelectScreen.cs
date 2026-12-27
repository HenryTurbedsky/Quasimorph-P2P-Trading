using System;
using MGSC;
using TMPro;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// The page where the player picks items for trade: a click selects an item or takes it out
    /// again. Unlike our other screens this shows the real cargo, with the game's own code, so
    /// items can be dragged around and sorted as usual. They can't be used here: there's no
    /// mercenary, trash can or recycling, and ItemGuard stops ammo and repair kits.
    /// ItemGuard also turns clicks into Toggle, because the game would pick the item up.
    /// See TradeScreen for why the UIView group is a made-up number.
    /// </summary>
    [UIView((GameLoopGroup)7421, false, false)]
    public sealed class SelectScreen : ScreenWithShipCargo
    {
        private TextMeshProUGUI _title, _message;
        private int _drawnItems;

        /// <summary>Opens the page. Returns a message for the player, or null if it worked.</summary>
        public static string Open()
        {
            if (!ItemGuard.Ready) return "Items for trade don't work with this version of the game. Look for a newer version of Trade with Players.";
            try
            {
                HubScreen.Build();
                SelectScreen built = TradeScreenBuilder.GetOrBuild<SelectScreen>((screen, builder) => screen.Arrange(builder));
                TradeScreenBuilder.Write(built, "_magnumCargo", UI.Resolve<MagnumCargo>());
                UI.Chain<SelectScreen>().HideAll().Invoke(screen => screen.ShowCargo()).Show().Fallback<HubScreen>();
                return null;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return "Couldn't open your cargo: " + e.Message;
            }
        }

        private void Arrange(TradeScreenBuilder builder)
        {
            TradeScreenBuilder.PlacePanel(builder.FirstPanel, 0, 88, 128);
            float width = builder.FirstPanel.Window.sizeDelta.x;
            _title = builder.AddText(0, 139, width, 14);
            _title.text = TradeScreenBuilder.Title("Select items for trading");
            _message = builder.AddText(200 - width / 2, -70, 400, 14); // starts at the panel's left edge
            TradeScreenBuilder.Write(this, "_showResycleTab", false);
            TradeScreenBuilder.SkipTutorial(this);
        }

        private void ShowCargo()
        {
            Configure(); // the game's: adds the tabs and turns on dragging
            UI.Drag.SetShowContextMenuCallback(ShowMenu);
            ShowCount();
        }

        protected override void Update()
        {
            base.Update();
            if (_drawnItems != TradeItems.Version) ShowCount();
        }

        private void ShowCount()
        {
            _drawnItems = TradeItems.Version;
            _message.text = TradeItems.UsedCells + " of " + TradeItems.Columns * TradeItems.Rows + " places used";
        }

        /// <summary>The player clicked an item.</summary>
        public static void Toggle(BasePickupItem item)
        {
            string problem = TradeItems.Contains(item) ? TradeItems.Remove(item) : TradeItems.Add(item);
            var screen = UI.Get<SelectScreen>();
            screen.ShowCount();
            if (problem != null) screen._message.text = problem;
        }

        /// <summary>
        /// Right-click only splits a stack, to trade a part of it. With a controller this is the
        /// button that would pick an item, so there it selects.
        /// </summary>
        private void ShowMenu(ItemSlot slot)
        {
            BasePickupItem item = slot == null ? null : slot.Item;
            if (item == null) return;
            if (SingletonMonoBehaviour<InputController>.Instance.Mode != InputController.InputMode.KeyboardAndMouse)
            {
                Toggle(item);
                return;
            }
            if (!item.IsStackable || item.StackCount < 2 || TradeItems.IsLocked(item)) return;
            TradeScreenBuilder.Write(this, "_contextMenuItemSlot", slot); // the game splits this one
            UI.Get<CommonContextMenu>().AddSplitStacksCommand(item);
            UI.Chain<CommonContextMenu>().Show(true).SetBackgroundOrder(-1).SetBackOnBackgroundClick(true);
        }
    }
}
