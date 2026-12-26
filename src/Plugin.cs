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
            _host = new GameObject("QuasiTrade");
            Object.DontDestroyOnLoad(_host);
            _host.AddComponent<TestWindow>();
        }
    }
}
