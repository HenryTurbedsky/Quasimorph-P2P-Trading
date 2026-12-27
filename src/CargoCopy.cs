using System;
using System.Collections.Generic;
using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Makes copies of items: the pictures of offered items, and the pretend friend's cargo.
    /// The real cargo is only read. Nothing here can move an item that is already in a cargo.
    /// </summary>
    internal static class CargoCopy
    {
        private const int MaxSplits = 1000;

        /// <summary>
        /// Something for the pretend friend to trade: copies of some of our stacks, but not of our
        /// own items for trade. Sorting is off, because only the owner should rearrange their items.
        /// </summary>
        public static MagnumCargo PretendFriend(MagnumCargo ours, List<BasePickupItem> stacks)
        {
            const int limit = TradeItems.Columns * TradeItems.Rows;
            stacks.RemoveAll(TradeItems.Contains);
            MagnumCargo friend = OneTab(ours);
            int step = Math.Max(1, stacks.Count / limit);
            for (int i = 0; i < stacks.Count && friend.ShipCargo[0].CurrentCapacity + 2 <= limit; i += step)
                TryAddCopy(friend.ShipCargo[0], stacks[i], stacks[i].StackCount);
            return friend;
        }

        /// <summary>An empty cargo with one tab, for pictures.</summary>
        public static MagnumCargo OneTab(MagnumCargo ours)
        {
            var cargo = new MagnumCargo();
            cargo.ShipCargo.Clear();
            cargo.Tabs.Clear();
            var tab = new ItemStorage(ItemStorageSource.ShipCargo, ours.ShipCargo[0].Width, 5);
            int stackBonus = 0; // some ships allow bigger stacks
            foreach (ItemStorage real in ours.ShipCargo) stackBonus = Math.Max(stackBonus, real.ConsumablesStackBonus);
            tab.SetConsumablesStackBonus(stackBonus);
            cargo.ShipCargo.Add(tab);
            cargo.Tabs.Add(FriendTab(ours.Tabs[0]));
            return cargo;
        }

        /// <summary>
        /// Puts a copy of an item in one of our own storages. Returns the pieces it went in as:
        /// usually one, more if the stack is too big for one slot, none if it can't be copied.
        /// </summary>
        public static List<BasePickupItem> TryAddCopy(ItemStorage storage, BasePickupItem item, int count)
        {
            var before = new HashSet<BasePickupItem>(storage.Items);
            try
            {
                BasePickupItem copy = Clone(item);
                copy.StackCount = (short)count;
                Put(storage, copy);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't copy " + item.Id + ": " + e.Message);
            }
            var pieces = new List<BasePickupItem>(storage.Items);
            pieces.RemoveAll(before.Contains);
            return pieces;
        }

        /// <summary>
        /// Puts a picture of the whole stack in a fixed place, or with -1 anywhere, adding a row if
        /// it's full. False if it can't be copied.
        /// </summary>
        public static bool TryPlaceCopy(ItemStorage storage, BasePickupItem item, int cell)
        {
            try
            {
                BasePickupItem copy = Clone(item);
                // One at first, because this storage may only allow smaller stacks and would split it.
                copy.StackCount = 1;
                if (cell < 0) storage.ExpandHeightAndPutItem(copy);
                else storage.TryPutItem(copy, new CellPosition(cell % storage.Width, cell / storage.Width), true, false);
                if (copy.Storage != storage) return false;
                copy.SetMaxStack((short)Math.Max(copy.MaxStack, item.StackCount));
                copy.StackCount = item.StackCount;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't copy " + item.Id + ": " + e.Message);
                return false;
            }
        }

        public static MagnumCargoTab FriendTab(MagnumCargoTab ours)
        {
            return new MagnumCargoTab { DefaultNameTag = ours.DefaultNameTag, SortTemporarilyBlocked = true };
        }

        /// <summary>Copies an item the same way the game saves and loads one.</summary>
        private static BasePickupItem Clone(BasePickupItem item)
        {
            if (item.GetType() != typeof(PickupItem))
                throw new NotSupportedException("unexpected item type " + item.GetType().Name);
            var copy = new PickupItem();
            copy.LoadJSON(SaveToJSON.CreateNode(item)["Content"]);
            return copy;
        }

        private static void Put(ItemStorage storage, BasePickupItem item)
        {
            if (item.Storage != null) throw new InvalidOperationException("only new copies can be put anywhere");
            // An oversized stack goes in piece by piece. The last piece is the item itself.
            for (int i = 0; i < MaxSplits && item.Storage != storage; i++)
                storage.ExpandHeightAndPutItem(item);
            if (item.Storage != storage) throw new InvalidOperationException("no room for " + item.Id);
        }
    }
}
