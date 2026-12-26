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
            _host = new GameObject("QuasiTrade");
            Object.DontDestroyOnLoad(_host);
            _host.AddComponent<TestWindow>();
            _host.AddComponent<TradeKeeper>();
        }

        [Hook(ModHookType.SpaceStarted)]
        public static void SpaceStarted(IModContext context)
        {
            try
            {
                var hud = UI.Get<SpaceHudScreen>();
                TradeButton.AddTo(hud);
                LayoutLog.WriteOnce(hud, UI.Get<ArsenalScreen>(), UI.Get<FastTradeScreen>());
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}
