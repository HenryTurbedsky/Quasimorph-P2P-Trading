using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Stops the player from picking up or using items that are for trade, on every screen of the
    /// game. Uses Harmony, which comes with the game, to check first in the few places all of those
    /// actions go through. On the hub, the trade screen and in a trade signal nothing can be picked up at all, because they only
    /// show pictures of items, and a picture in the cargo would be a free copy.
    /// On the page to select items (SelectScreen), items can be moved around the cargo but not used,
    /// and a click selects instead of picking up.
    /// Also adds our commands to the game's right-click menu (TradeMenu).
    ///
    /// MaterialGuard does the same for what the game uses up by itself, such as materials for crafting.
    /// </summary>
    internal static class ItemGuard
    {
        private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public
            | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static MethodInfo _slotUnderCursor, _putBack, _reset;
        private static FieldInfo _refresh;

        // A slow click on SelectScreen is a very short drag. These tell the two apart.
        private const float SlowClickSeconds = 0.25f;
        private static BasePickupItem _pickedUp;
        private static ItemStorage _pickedFrom;
        private static CellPosition _pickedAt;
        private static float _pickedTime;

        /// <summary>False if the game changed too much. Then items for trade aren't locked, and there's no right-click menu.</summary>
        public static bool Ready { get; private set; }

        public static void TryInstall()
        {
            var harmony = new Harmony("QuasiTrade");
            try
            {
                _slotUnderCursor = Find(typeof(DragController), "RaycastSlotUnderCursor", typeof(bool));
                _putBack = Find(typeof(DragController), "ReturnToOriginalStorage");
                _reset = Find(typeof(DragController), "ResetDragState");
                _refresh = typeof(DragController).GetField("_refreshCallback", Declared);
                if (_refresh == null) throw new MissingFieldException("DragController", "_refreshCallback");

                harmony.Patch(Find(typeof(DragController), "BeginDrag", typeof(ItemSlot), typeof(DragMode)), Mine(nameof(BeforePickUp)));
                harmony.Patch(Find(typeof(DragController), "EndDrag", typeof(ItemSlot)), Mine(nameof(BeforeDrop)));

                // Dropping one item on another: loads ammo, repairs, or joins stacks.
                harmony.Patch(Find(typeof(DragController), "InteractWithOtherSlot", typeof(ItemSlot),
                    typeof(InventoryInteractionType).MakeByRefType()), Mine(nameof(BeforeInteract)));

                // A stack that's for trade must not grow or disappear into another one when sorting.
                Type[] pair = { typeof(BasePickupItem), typeof(BasePickupItem) };
                harmony.Patch(Find(typeof(ItemInteractionSystem), "CanMerge", pair), Mine(nameof(BeforeCanMerge)));
                harmony.Patch(Find(typeof(ItemInteractionSystem), "Merge", typeof(SpaceTime), pair[0], pair[1],
                    typeof(bool).MakeByRefType()), Mine(nameof(BeforeMerge)));

                // Sorting follows the player's tab filters, which can include the recycling tab.
                harmony.Patch(Find(typeof(MagnumCargoSystem), "FilterCargo", typeof(MagnumCargo), typeof(BasePickupItem),
                    typeof(ItemStorage), typeof(bool), typeof(bool)), Mine(nameof(BeforeFilter)));

                // Ctrl+click, the item menu, and moving every item of a kind. Each screen has its own.
                int menus = 0, clicks = 0, drops = 0;
                foreach (Type type in typeof(DragController).Assembly.GetTypes())
                {
                    if (type.IsGenericTypeDefinition || !typeof(MonoBehaviour).IsAssignableFrom(type)) continue;
                    foreach (MethodInfo method in type.GetMethods(Declared))
                    {
                        if (method.IsAbstract) continue;
                        if (method.Name == "DragControllerShowContextMenuCallback" && Takes(method, typeof(ItemSlot)))
                        {
                            if (type == typeof(ScreenWithShipCargo))
                                harmony.Patch(method, Mine(nameof(BeforeCargoMenu)), Mine(nameof(AfterCargoMenu)));
                            else harmony.Patch(method, Mine(nameof(BeforeUse)));
                            menus++;
                        }
                        else if (method.Name == "DragControllerControlClickCallback" && Takes(method, typeof(ItemSlot)))
                        {
                            harmony.Patch(method, Mine(nameof(BeforeUse)));
                            clicks++;
                        }
                        else if (method.Name == "CanDropItemInStorage" && Takes(method, typeof(BasePickupItem), typeof(ItemStorage)))
                        {
                            harmony.Patch(method, null, Mine(nameof(AfterCanDrop)));
                            drops++;
                        }
                    }
                }

                // Buttons and clicks that move many items at once without asking CanDropItemInStorage. The
                // first is at stations, the others where the shuttle opens the ship cargo in a mission.
                harmony.Patch(Find(typeof(FastTradeScreen), "ExchangePageOnTransferItemsToStation"), Mine(nameof(BeforeEmptyTab)));
                harmony.Patch(Find(typeof(InventoryScreen), "TakeAllFromItemStorage", typeof(ItemsStorageView)), Mine(nameof(BeforeTakeAll)));
                foreach (Type target in new[] { typeof(ItemStorage), typeof(ItemTab) })
                    harmony.Patch(Find(typeof(InventoryScreen), target == typeof(ItemTab) ? "DragControllerShiftClickToTabCallback"
                        : "DragControllerShiftClickToStorageCallback", typeof(string), typeof(ItemStorage), target), Mine(nameof(BeforeMoveMany)));
                if (menus == 0 || clicks == 0 || drops == 0) throw new MissingMethodException("the cargo screens have changed");
                Ready = true;
                Debug.Log("[QuasiTrade] Items for trade are locked (" + menus + " menus, " + clicks + " clicks, " + drops + " drops).");
            }
            catch (Exception e)
            {
                harmony.UnpatchAll("QuasiTrade");
                Debug.LogWarning("[QuasiTrade] Couldn't lock items for trade or add to the right-click menu: " + e);
            }
        }

        private static bool BeforePickUp(ItemSlot __0)
        {
            BasePickupItem item = __0 == null ? null : __0.Item;
            if (item == null) return true;
            if (!Selecting) return !OnPictures && !TradeItems.IsLocked(item);

            if (!Input.GetMouseButton(0)) // already let go, so it was a click
            {
                SelectScreen.Toggle(item);
                return false;
            }
            _pickedUp = item;
            _pickedFrom = item.Storage;
            _pickedAt = item.InventoryPos;
            _pickedTime = Time.unscaledTime;
            return TradeItems.CanMove(item);
        }

        private static bool Selecting { get { return UI.IsShowing<SelectScreen>(); } }

        private static bool OnPictures { get { return UI.IsShowing<TradeScreen>() || UI.IsShowing<HubScreen>() || UI.IsShowing<SignalScreen>(); } }

        /// <summary>
        /// Dropping something on a locked item could swap the two and put the locked one in the
        /// player's hand, or use it up. So put the dragged item back, as the game does for a bad drop.
        /// </summary>
        private static bool BeforeDrop(DragController __instance, ItemSlot __0)
        {
            ItemSlot target = __0 != null ? __0 : (ItemSlot)_slotUnderCursor.Invoke(__instance, new object[] { false });
            if (Selecting)
            {
                BasePickupItem item = __instance.DraggableItem;
                bool click = item != null && item == _pickedUp && Time.unscaledTime - _pickedTime < SlowClickSeconds
                    && target != null && target.Item == null && target.Storage == _pickedFrom && target.CellPos.Y == _pickedAt.Y
                    && target.CellPos.X >= _pickedAt.X && target.CellPos.X < _pickedAt.X + item.InventoryWidthSize;
                _pickedUp = null;
                if (!click) return target == null || target.Item == null || TradeItems.CanMove(target.Item) || PutBack(__instance);
                PutBack(__instance);
                SelectScreen.Toggle(item);
                return false;
            }
            return target == null || !TradeItems.IsLocked(target.Item) || PutBack(__instance);
        }

        /// <summary>Ends the drag with the item where it was. Always false, to skip the game's own drop.</summary>
        private static bool PutBack(DragController __instance)
        {
            _putBack.Invoke(__instance, null);
            var refresh = (Action)_refresh.GetValue(__instance);
            if (refresh != null) refresh();
            _reset.Invoke(__instance, null);
            return false;
        }

        /// <summary>
        /// While selecting items, only equal stacks can be joined. Anything else swaps places, as
        /// the game does when two items have nothing to do with each other.
        /// </summary>
        private static bool BeforeInteract(DragController __instance, ItemSlot __0, ref bool __result)
        {
            if (!Selecting || __instance.DraggableItem.Id == __0.Item.Id) return true;
            return __result = false;
        }

        private static bool BeforeUse(ItemSlot __0)
        {
            return !OnPictures && (__0 == null || !TradeItems.IsLocked(__0.Item));
        }

        private static bool BeforeEmptyTab(FastTradeScreen __instance)
        {
            var tab = (ItemStorage)TradeScreenBuilder.Read(__instance, "_activeShipCargo");
            return tab == null || NoneLocked(tab.Items);
        }

        private static bool BeforeTakeAll(ItemsStorageView __0)
        {
            return NoneLocked(__0.Storage.Items);
        }

        private static bool BeforeMoveMany(string __0, ItemStorage __1)
        {
            return __1 == null || NoneLocked(__1.Items.FindAll(item => item.Id == __0));
        }

        private static bool NoneLocked(List<BasePickupItem> items)
        {
            if (!items.Exists(TradeItems.IsLocked)) return true;
            UI.Staff.NotificationPanel.AddNotification("Some of these are for trade. Move the others one by one.");
            return false;
        }

        private static void AfterCanDrop(BasePickupItem __0, ItemStorage __1, ref bool __result)
        {
            if (TradeItems.IsLocked(__0) && !(Selecting && TradeItems.IsOurTab(__1))) __result = false;
        }

        private static bool BeforeCanMerge(BasePickupItem __0, BasePickupItem __1, ref bool __result)
        {
            if (!TradeItems.IsLocked(__0) && !TradeItems.IsLocked(__1)) return true;
            return __result = false;
        }

        private static bool BeforeMerge(BasePickupItem __1, BasePickupItem __2, ref bool __result)
        {
            return BeforeCanMerge(__1, __2, ref __result);
        }

        private static void BeforeFilter(BasePickupItem __1, ref bool __3)
        {
            if (TradeItems.IsLocked(__1)) __3 = false; // not to the recycling tab
        }

        private static bool BeforeCargoMenu(ScreenWithShipCargo __instance, ItemSlot __0, out bool __state)
        {
            __state = false;
            return !OnPictures && TradeMenu.Before(__instance, __0, out __state);
        }

        private static void AfterCargoMenu(bool __state)
        {
            if (__state) TradeMenu.After();
        }

        private static HarmonyMethod Mine(string name)
        {
            return new HarmonyMethod(typeof(ItemGuard).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));
        }

        private static MethodInfo Find(Type type, string name, params Type[] parameters)
        {
            MethodInfo method = type.GetMethod(name, Declared | BindingFlags.Static, null, parameters, null);
            if (method == null) throw new MissingMethodException(type.Name, name);
            return method;
        }

        private static bool Takes(MethodInfo method, params Type[] parameters)
        {
            ParameterInfo[] actual = method.GetParameters();
            if (actual.Length != parameters.Length) return false;
            for (int i = 0; i < actual.Length; i++)
                if (actual[i].ParameterType != parameters[i]) return false;
            return true;
        }
    }
}
