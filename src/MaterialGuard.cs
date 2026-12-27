using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Crafting, ship projects, ship upgrades, skull rituals and the Reload command look for items in
    /// the whole cargo and use up what they find. While they look, items for trade are hidden from
    /// them. So those don't count as materials, and never get used up.
    /// </summary>
    internal static class MaterialGuard
    {
        private static readonly HiddenItems<BasePickupItem> _hidden = new HiddenItems<BasePickupItem>();

        /// <summary>False if the game changed too much. Then crafting can use items for trade, and the offers follow that.</summary>
        public static bool Ready { get; private set; }

        public static void TryInstall()
        {
            var harmony = new Harmony("QuasiTrade.Materials");
            try
            {
                // The counts the player sees, and then the parts that take the items.
                Type items = typeof(ItemInteractionSystem), production = typeof(ItemProductionSystem);
                foreach (MethodInfo method in new[]
                {
                    Find(items, "Count", 3), Find(items, "ExtractItemsForUse", 5), Find(items, "RemoveSpecificItem", 5),
                    Find(typeof(ItemReceiptPanel), "RefreshComponentsAvailable", 1),
                    Find(typeof(MagnumSelectItemToProduceWindow), "ReceiptPanelOnStartProduction", 1),
                    Find(production, "StartMagnumItemProduction", 8),
                    Find(typeof(MagnumRitualSelectItemWindow), "Show", 6), Find(typeof(SkullRitualSystem), "ApplyOutcome", 3)
                })
                    harmony.Patch(method, Mine(nameof(HideInCargo)), null, null, Mine(nameof(ShowAgain)));

                // These run in missions too, for everyone who has a weapon, so they only look at the one tab.
                foreach (MethodInfo method in new[]
                {
                    Find(typeof(ReloadWeaponSystem), "ReloadWeaponFromAmmoSource", 3),
                    Find(typeof(ReloadWeaponSystem), "CanReloadWeaponFromAmmoSource", 3),
                    Find(typeof(ReloadLauncherSystem), "ReloadWeaponFromAmmoSource", 3),
                    Find(typeof(ReloadLauncherSystem), "CanReloadWeaponFromStorage", 2)
                })
                    harmony.Patch(method, Mine(nameof(HideInTab)), null, null, Mine(nameof(ShowAgain)));
                Ready = true;
            }
            catch (Exception e)
            {
                harmony.UnpatchAll("QuasiTrade.Materials");
                Debug.LogWarning("[QuasiTrade] Couldn't keep crafting from using items for trade: " + e);
            }
        }

        private static void HideInCargo(out bool __state)
        {
            __state = false;
            MagnumCargo cargo = TradeKeeper.Cargo;
            if (cargo != null)
                __state = _hidden.Hide(cargo.ShipCargo.Concat(new[] { cargo.FridgeStorage }).Select(tab => tab.Items), TradeItems.IsLocked);
        }

        private static void HideInTab(ItemStorage __1, out bool __state)
        {
            __state = TradeItems.IsOurTab(__1) && _hidden.Hide(new[] { __1.Items }, TradeItems.IsLocked);
        }

        /// <summary>Also runs if the game's own code failed, so the items always come back.</summary>
        private static void ShowAgain(bool __state)
        {
            if (__state) _hidden.Restore();
        }

        private static HarmonyMethod Mine(string name)
        {
            return new HarmonyMethod(typeof(MaterialGuard).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic));
        }

        private static MethodInfo Find(Type type, string name, int parameters)
        {
            const BindingFlags declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            List<MethodInfo> found = type.GetMethods(declared).Where(method => method.Name == name && method.GetParameters().Length == parameters).ToList();
            if (found.Count != 1) throw new MissingMethodException(type.Name, name);
            return found[0];
        }
    }
}
