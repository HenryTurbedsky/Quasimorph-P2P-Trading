using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    public static class Plugin
    {
        private static GameObject _host;

        [Hook(ModHookType.AfterConfigsLoaded)]
        public static void AfterConfigsLoaded(IModContext context)
        {
            if (_host != null) return;
            Settings.Load();
            ModConfigMenuLink.TryRegister();
            ItemGuard.TryInstall();
            MaterialGuard.TryInstall();
            _host = new GameObject("QuasiTrade");
            Object.DontDestroyOnLoad(_host);
            _host.AddComponent<SteamStart>();
            _host.AddComponent<TradeKeeper>();
        }

        [Hook(ModHookType.SpaceStarted)]
        public static void SpaceStarted(IModContext context)
        {
            try
            {
                TradeButton.AddTo(UI.Get<SpaceHudScreen>());
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}
