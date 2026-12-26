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
                tab.SetConsumablesStackBonus(ours.ShipCargo[i].ConsumablesStackBonus);
                foreach (BasePickupItem item in ours.ShipCargo[i].Items)
                {
                    if (ItemInteractionSystem.IsQuestItem(item)) continue;
                    if (take) TryAddCopy(tab, item, item.StackCount);
                    take = !take;
                }
                friend.ShipCargo.Add(tab);
                friend.Tabs.Add(FriendTab(ours.Tabs[i]));
            }
            friend.FridgeTab = FriendTab(ours.FridgeTab);
            return friend;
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

        private static MagnumCargoTab FriendTab(MagnumCargoTab ours)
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
