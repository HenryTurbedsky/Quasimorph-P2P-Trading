using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Adds our settings to Mod Config Menu if the player has it. It's found by name at run
    /// time instead of being referenced, because players without it must still be able to load us.
    /// </summary>
    internal static class ModConfigMenuLink
    {
        public static void TryRegister()
        {
            Assembly menu = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "MCM");
            if (menu == null) return;
            try
            {
                Type api = menu.GetType("ModConfigMenu.ModConfigMenuAPI", true);
                Type saved = menu.GetType("ModConfigMenu.ModConfigMenuAPI+ConfigStoredDelegate", true);
                Type setting = menu.GetType("ModConfigMenu.Objects.ConfigValue", true);
                Type list = typeof(List<>).MakeGenericType(menu.GetType("ModConfigMenu.Contracts.IConfigValue", true));

                ConstructorInfo newSetting = setting.GetConstructor(new[]
                    { typeof(string), typeof(object), typeof(string), typeof(object), typeof(string), typeof(string) });
                MethodInfo register = api.GetMethod("RegisterModConfig", new[] { typeof(string), list, saved });
                if (newSetting == null || register == null) throw new MissingMethodException("its interface has changed");

                var settings = (IList)Activator.CreateInstance(list);
                Action<string, bool, bool, string, string, string> add = (key, now, byDefault, group, name, help) =>
                    settings.Add(newSetting.Invoke(new object[] { key, now, group, byDefault, help, name }));

                const string fairHelp = "You can't accept a trade if the two sides differ by more than 20% in value, "
                    + "using the prices in your own game. This also refuses gifts. ";
                add(nameof(Settings.ShowEntireCargo), Settings.ShowEntireCargo, false, "Trading", "Show entire cargo to friends",
                    "Off: friends you trade with only see your items for trade. On: they see your whole ship cargo "
                        + "and can ask for the rest too. You still decide what to give.");
                add(nameof(Settings.PublicRooms), Settings.PublicRooms, false, "Trade rooms", "Allow public rooms",
                    "Off: only private rooms, for people who were invited. On: you can also open and join "
                        + "public rooms with strangers. Rooms aren't in the mod yet, so this does nothing for now.");
                add(nameof(Settings.FairInPublic), Settings.FairInPublic, true, "Trade rooms", "Only fair trades: public rooms",
                    fairHelp + "Rooms aren't in the mod yet, so this does nothing for now.");
                add(nameof(Settings.FairInPrivate), Settings.FairInPrivate, false, "Trade rooms", "Only fair trades: private rooms",
                    fairHelp + "Trades between friends count as private.");
                add(nameof(Settings.TestMode), Settings.TestMode, false, "Testing", "TEST mode",
                    "Adds pretend friends to the friend list, to try trading on your own. No items change hands with them, unless you turn that on below.");
                add(nameof(Settings.SwapWithPretendFriends), Settings.SwapWithPretendFriends, false, "Testing", "Trade items with fake players",
                    "Needs TEST mode. Trades with pretend friends become real: you lose what you give, you get what they give, "
                        + "and your game is saved. There's no undo, so use a test save.");
                MethodInfo onSaved = typeof(ModConfigMenuLink).GetMethod(nameof(Saved), BindingFlags.Static | BindingFlags.NonPublic);
                register.Invoke(null, new object[] { "QuasiTrade", settings, Delegate.CreateDelegate(saved, onSaved) });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't add settings to Mod Config Menu: " + e);
            }
        }

        /// <summary>Called by the menu. Returning false makes it show the message and not save.</summary>
        private static bool Saved(Dictionary<string, object> values, out string message)
        {
            message = "";
            try
            {
                Func<string, bool> on = key => Convert.ToBoolean(values[key]);
                Settings.Save(on(nameof(Settings.TestMode)), on(nameof(Settings.SwapWithPretendFriends)),
                    on(nameof(Settings.ShowEntireCargo)), on(nameof(Settings.PublicRooms)), on(nameof(Settings.FairInPublic)), on(nameof(Settings.FairInPrivate)));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                message = "Couldn't save the QuasiTrade settings: " + e.Message;
                return false;
            }
        }
    }
}
