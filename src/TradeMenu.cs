using System;
using System.Collections.Generic;
using MGSC;
using Item = MGSC.BasePickupItem;

namespace QuasiTrade
{
    /// <summary>
    /// Our commands in the game's right-click menu. On cargo screens "Trade" goes at the end of the
    /// game's own list. An item that's already for trade is locked, so there the menu only has
    /// "Remove from trade". Needs ItemGuard, which calls Before and After.
    /// </summary>
    internal static class TradeMenu
    {
        // The game's own commands are small numbers, and 99999 and 100000. It ignores ones it doesn't know.
        private const int FirstCommand = 74210;

        private static readonly List<Action> _commands = new List<Action>();

        /// <summary>Shows a menu with only our commands.</summary>
        public static void Show(params KeyValuePair<string, Action>[] commands)
        {
            CommonContextMenu menu = Begin();
            foreach (var command in commands) Add(menu, command.Key, command.Value);
            Open();
        }

        public static KeyValuePair<string, Action> Command(string caption, Action action)
        {
            return new KeyValuePair<string, Action>(caption, action);
        }

        public static KeyValuePair<string, Action> RemoveFromTrade(Item item)
        {
            return Command("Remove from trade", () => Tell(TradeItems.Remove(item)));
        }

        /// <summary>The game is about to show its menu for a cargo item. False stops it, because we showed ours.</summary>
        public static bool Before(ScreenWithShipCargo screen, ItemSlot slot, out bool added)
        {
            added = false;
            Item item = slot == null ? null : slot.Item;
            if (item == null) return true;
            if (TradeItems.Contains(item))
            {
                TradeScreenBuilder.Write(screen, "_pendingSlotEquipWeapon", null);
                TradeScreenBuilder.Write(screen, "_contextMenuItemSlot", slot);
                Show(RemoveFromTrade(item));
                return false;
            }
            if (TradeItems.IsLocked(item))
            {
                Tell(Pickups.WhyGiven(item));
                return false;
            }
            if (!TradeItems.IsOurs(item) || ItemInteractionSystem.IsQuestItem(item)) return true;
            // Before the game's own, so that the menu gets the right size. After moves it to the end.
            Add(Begin(), "Trade", () => Tell(TradeItems.Add(item)));
            added = true;
            return true;
        }

        public static void After()
        {
            var menu = UI.Get<CommonContextMenu>();
            var binds = (Dictionary<CommonButton, int>)TradeScreenBuilder.Read(menu, "_commandBinds");
            CommonButton ours = null;
            var reordered = new Dictionary<CommonButton, int>();
            foreach (var bind in binds)
            {
                if (bind.Value == FirstCommand) ours = bind.Key;
                else reordered.Add(bind.Key, bind.Value);
            }
            if (ours == null) return;
            reordered.Add(ours, FirstCommand);
            TradeScreenBuilder.Write(menu, "_commandBinds", reordered);
            ours.transform.SetAsLastSibling();
            if (!UI.IsShowing<CommonContextMenu>())
            {
                Open(); // the game had nothing to say about this item
                return;
            }
            ours.Select(false);
            menu.RefreshCommands(); // selects the first command again, which was ours
        }

        private static CommonContextMenu Begin()
        {
            _commands.Clear();
            var menu = UI.Get<CommonContextMenu>();
            menu.OnCmdSelected -= Chosen;
            menu.OnCmdSelected += Chosen;
            return menu;
        }

        private static void Add(CommonContextMenu menu, string caption, Action action)
        {
            menu.SetupCommand(caption, FirstCommand + _commands.Count);
            _commands.Add(action);
        }

        private static void Open()
        {
            UI.Chain<CommonContextMenu>().Show(true).SetBackgroundOrder(-1).SetBackOnBackgroundClick(true);
        }

        private static void Chosen(int command)
        {
            int index = command - FirstCommand;
            if (index >= 0 && index < _commands.Count) _commands[index]();
        }

        private static void Tell(string problem)
        {
            if (problem != null) TradeSession.PopUp(problem);
        }
    }
}
