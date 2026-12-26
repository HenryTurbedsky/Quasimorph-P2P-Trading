using System;
using System.IO;
using SimpleJSON;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// The player's settings, in our own file so they work without Mod Config Menu.
    /// The folder is the one other Quasimorph mods use for theirs.
    /// </summary>
    internal static class Settings
    {
        /// <summary>Turns on the trade screen with a pretend friend. Off for normal players.</summary>
        public static bool TestMode { get; private set; }

        private static string FilePath
        {
            get
            {
                return Path.GetFullPath(Path.Combine(
                    Application.persistentDataPath, "..", "Quasimorph_ModConfigs", "QuasiTrade", "config.json"));
            }
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath)) TestMode = JSON.Parse(File.ReadAllText(FilePath))["TestMode"].AsBool;
                else Save(false); // so there's a file to edit
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't read the settings, so TEST mode is off: " + e.Message);
            }
        }

        public static void Save(bool testMode)
        {
            var json = new JSONObject();
            json["TestMode"] = testMode;
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, json.ToString(2));
            TestMode = testMode;
        }
    }
}
