using System;
using System.Collections.Generic;
using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Makes a separate copy of the ship cargo and moves the copies around.
    /// The real cargo and the save are only read.
    /// </summary>
    internal static class CargoCopy
    {
        private const int MaxSplits = 1000;

        /// <summary>
        /// Copies every tab, keeping items where the player put them. The copy isn't registered
        /// with the game, so it's never saved. Items being recycled are left out.
        /// </summary>
        public static MagnumCargo Of(MagnumCargo cargo)
        {
            var copy = new MagnumCargo();
            copy.ShipCargo.Clear();
            int skipped = 0, stacks = 0;
            foreach (ItemStorage tab in cargo.ShipCargo) copy.ShipCargo.Add(CopyTab(tab, ref stacks, ref skipped));
            copy.FridgeStorage = CopyTab(cargo.FridgeStorage, ref stacks, ref skipped);

            // Tab names and sorting rules are only read. Our screen hides the button that edits them.
            copy.Tabs = new List<MagnumCargoTab>(cargo.Tabs);
            copy.FridgeTab = cargo.FridgeTab;
            copy.RecyclingTab = cargo.RecyclingTab;

            Debug.Log("[QuasiTrade] Copied " + stacks + " stacks from ship cargo, skipped " + skipped + ".");
            return copy;
        }

        /// <summary>
        /// Something for the pretend friend to own: copies of every second stack of ours, so it
        /// looks different. Sorting is off, because only the owner should rearrange their cargo.
        /// </summary>
        public static MagnumCargo PretendFriend(MagnumCargo ours)
        {
            var friend = new MagnumCargo();
            friend.ShipCargo.Clear();
            friend.Tabs.Clear();
            bool take = true;
            for (int i = 0; i < ours.ShipCargo.Count; i++)
            {
                var tab = new ItemStorage(ItemStorageSource.ShipCargo, ours.ShipCargo[i].Width, ours.ShipCargo[i].Height);
                foreach (BasePickupItem item in ours.ShipCargo[i].Items)
                {
                    if (ItemInteractionSystem.IsQuestItem(item)) continue;
                    if (take) Put(tab, Clone(item));
                    take = !take;
                }
                friend.ShipCargo.Add(tab);
                friend.Tabs.Add(FriendTab(ours.Tabs[i]));
            }
            friend.FridgeTab = FriendTab(ours.FridgeTab);
            return friend;
        }

        private static MagnumCargoTab FriendTab(MagnumCargoTab ours)
        {
            return new MagnumCargoTab { DefaultNameTag = ours.DefaultNameTag, SortTemporarilyBlocked = true };
        }

        private static ItemStorage CopyTab(ItemStorage tab, ref int stacks, ref int skipped)
        {
            var result = new ItemStorage(ItemStorageSource.ShipCargo, tab.Width, tab.Height);
            result.SetConsumablesStackBonus(tab.ConsumablesStackBonus);
            foreach (BasePickupItem item in new List<BasePickupItem>(tab.Items))
            {
                try
                {
                    BasePickupItem copy = Clone(item);
                    result.TryPutItem(copy, item.InventoryPos, true);
                    Put(result, copy); // does nothing if it already fitted in its own place
                    stacks++;
                }
                catch (Exception e)
                {
                    skipped++;
                    Debug.LogWarning("[QuasiTrade] Couldn't copy " + item.Id + ": " + e.Message);
                }
            }
            return result;
        }

        /// <summary>Copies an item the same way the game saves and loads one.</summary>
        public static BasePickupItem Clone(BasePickupItem item)
        {
            if (item.GetType() != typeof(PickupItem))
                throw new NotSupportedException("unexpected item type " + item.GetType().Name);
            var copy = new PickupItem();
            copy.LoadJSON(SaveToJSON.CreateNode(item)["Content"]);
            return copy;
        }

        /// <summary>Moves some or all of a copied stack, joining stacks of the same item.</summary>
        public static void Move(BasePickupItem item, int count, ItemStorage target, SpaceTime time)
        {
            if (count <= 0) return;
            BasePickupItem moving = count >= item.StackCount
                ? item
                : ItemInteractionSystem.SplitStack(item, (short)count);
            bool allMerged;
            ItemInteractionSystem.TryMergeIntoStorage(target, moving, time, out allMerged);
            if (!allMerged) Put(target, moving);
        }

        public static void Put(ItemStorage storage, BasePickupItem item)
        {
            // An oversized stack goes in piece by piece. The last piece is the item itself.
            for (int i = 0; i < MaxSplits && item.Storage != storage; i++)
                storage.ExpandHeightAndPutItem(item);
            if (item.Storage != storage) throw new InvalidOperationException("no room for " + item.Id);
        }
    }
}
