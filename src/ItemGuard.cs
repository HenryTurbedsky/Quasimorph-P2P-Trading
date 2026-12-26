using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Stops the player from picking up or using items that are in an open offer, on every screen
    /// of the game. Uses Harmony, which comes with the game, to check first in the few places all
    /// of those actions go through. On our own trade screen it does the opposite: offered items may
    /// be moved around the cargo, but the pictures of offered items can never be picked up.
    ///
    /// What the game uses up by itself, such as materials for production, isn't stopped. The
    /// offer follows that instead (TradeSession.FollowCargoChanges).
    /// </summary>
    internal static class ItemGuard
    {
        private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public
            | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static MethodInfo _slotUnderCursor, _putBack, _reset;
        private static FieldInfo _refresh;

        /// <summary>False if the game changed too much. Then the trade screen leaves dragging off.</summary>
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
                            harmony.Patch(method, Mine(nameof(BeforeUse)));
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
                if (menus == 0 || clicks == 0 || drops == 0) throw new MissingMethodException("the cargo screens have changed");
                Ready = true;
                Debug.Log("[QuasiTrade] Offered items are protected (" + menus + " menus, " + clicks + " clicks, " + drops + " drops).");
            }
            catch (Exception e)
            {
                harmony.UnpatchAll("QuasiTrade");
                Debug.LogWarning("[QuasiTrade] Couldn't protect offered items, so dragging is off on the trade screen: " + e);
            }
        }

        private static bool BeforePickUp(ItemSlot __0)
        {
            BasePickupItem item = __0 == null ? null : __0.Item;
            if (item == null) return true;
            if (UI.IsShowing<TradeScreen>())
                return TradeSession.Current != null && TradeSession.IsTabOf(TradeSession.Current.MyCargo, item.Storage);
            return !TradeSession.IsReserved(item);
        }

        /// <summary>
        /// Dropping something on an offered item could swap the two and put the offered one in the
        /// player's hand, or use it up. So put the dragged item back, as the game does for a bad drop.
        /// </summary>
        private static bool BeforeDrop(DragController __instance, ItemSlot __0)
        {
            if (TradeSession.Current == null || UI.IsShowing<TradeScreen>()) return true;
            ItemSlot target = __0 != null ? __0 : (ItemSlot)_slotUnderCursor.Invoke(__instance, new object[] { false });
            if (target == null || !TradeSession.IsReserved(target.Item)) return true;
            _putBack.Invoke(__instance, null);
            var refresh = (Action)_refresh.GetValue(__instance);
            if (refresh != null) refresh();
            _reset.Invoke(__instance, null);
            return false;
        }

        private static bool BeforeUse(ItemSlot __0)
        {
            return __0 == null || !TradeSession.IsReserved(__0.Item);
        }

        private static void AfterCanDrop(BasePickupItem __0, ref bool __result)
        {
            if (TradeSession.IsReserved(__0) && !UI.IsShowing<TradeScreen>()) __result = false;
        }

        private static HarmonyMethod Mine(string name)
        {
            return new HarmonyMethod(typeof(ItemGuard).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));
        }

        private static MethodInfo Find(Type type, string name, params Type[] parameters)
        {
            MethodInfo method = type.GetMethod(name, Declared, null, parameters, null);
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
