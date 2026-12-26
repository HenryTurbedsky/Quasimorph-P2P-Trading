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
        private const string TestModeKey = "TestMode";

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
                settings.Add(newSetting.Invoke(new object[]
                {
                    TestModeKey, Settings.TestMode, "Testing", false,
                    "Lets you try the trade screen with a pretend friend by pressing F9 on the ship. "
                        + "It only uses copies, so your real cargo doesn't change.",
                    "TEST mode"
                }));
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
                Settings.Save(Convert.ToBoolean(values[TestModeKey]));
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
