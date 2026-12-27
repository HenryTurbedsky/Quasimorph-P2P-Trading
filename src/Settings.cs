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
        // These starting values are the defaults.

        /// <summary>Turns on the trade screen with a pretend friend. Off for normal players.</summary>
        public static bool TestMode { get; private set; }

        /// <summary>
        /// For testing: trades with pretend friends really swap items, like with a real
        /// friend. Only counts in TEST mode.
        /// </summary>
        public static bool SwapWithPretendFriends { get; private set; }

        /// <summary>Lets friends in a trade see our whole cargo, not just the items for trade, and ask for the rest.</summary>
        public static bool ShowEntireCargo { get; private set; }

        /// <summary>Allows trade signals, where strangers can trade with the player. They still have to join one themselves.</summary>
        public static bool PublicRooms { get; private set; } = true;

        /// <summary>Refuses trades that aren't about even in value (FairTrade), in public rooms.</summary>
        public static bool FairInPublic { get; private set; } = true;

        /// <summary>The same for trades with friends. Turning it off allows gifts.</summary>
        public static bool FairInPrivate { get; private set; } = true;

        /// <summary>The last trade signal the player started, so they can easily return to it. Not in the menu.</summary>
        public static string LastFrequency { get; private set; } = "";

        public static string Folder
        {
            get
            {
                return Path.GetFullPath(Path.Combine(
                    Application.persistentDataPath, "..", "Quasimorph_ModConfigs", "QuasiTrade"));
            }
        }

        private static string FilePath { get { return Path.Combine(Folder, "config.json"); } }

        public static bool FairTradesOnly(RoomAccess access)
        {
            return access == RoomAccess.Public ? FairInPublic : FairInPrivate;
        }

        public static void Load()
        {
            try
            {
                JSONNode json = File.Exists(FilePath) ? JSON.Parse(File.ReadAllText(FilePath)) : new JSONObject();
                bool complete = true;
                TestMode = Read(json, nameof(TestMode), TestMode, ref complete);
                SwapWithPretendFriends = Read(json, nameof(SwapWithPretendFriends), SwapWithPretendFriends, ref complete);
                ShowEntireCargo = Read(json, nameof(ShowEntireCargo), ShowEntireCargo, ref complete);
                PublicRooms = Read(json, nameof(PublicRooms), PublicRooms, ref complete);
                FairInPublic = Read(json, nameof(FairInPublic), FairInPublic, ref complete);
                FairInPrivate = Read(json, nameof(FairInPrivate), FairInPrivate, ref complete);
                string frequency = json[nameof(LastFrequency)] == null ? "" : json[nameof(LastFrequency)].Value;
                if (SignalFrequency.IsValid(frequency)) LastFrequency = frequency;
                if (!complete) // so every setting is there to edit
                    Save(TestMode, SwapWithPretendFriends, ShowEntireCargo, PublicRooms, FairInPublic, FairInPrivate);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't read all the settings, so the rest use the defaults: " + e.Message);
            }
        }

        public static void SaveFrequency(string frequency)
        {
            LastFrequency = frequency;
            try
            {
                Save(TestMode, SwapWithPretendFriends, ShowEntireCargo, PublicRooms, FairInPublic, FairInPrivate);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't save the frequency: " + e.Message);
            }
        }

        private static bool Read(JSONNode json, string name, bool ifMissing, ref bool complete)
        {
            if (json[name] != null) return json[name].AsBool;
            complete = false;
            return ifMissing;
        }

        public static void Save(bool testMode, bool swapWithPretendFriends, bool showEntireCargo, bool publicRooms,
            bool fairInPublic, bool fairInPrivate)
        {
            var json = new JSONObject();
            json[nameof(TestMode)] = testMode;
            json[nameof(SwapWithPretendFriends)] = swapWithPretendFriends;
            json[nameof(ShowEntireCargo)] = showEntireCargo;
            json[nameof(PublicRooms)] = publicRooms;
            json[nameof(FairInPublic)] = fairInPublic;
            json[nameof(FairInPrivate)] = fairInPrivate;
            json[nameof(LastFrequency)] = LastFrequency;
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, json.ToString(2));
            TestMode = testMode;
            SwapWithPretendFriends = swapWithPretendFriends;
            ShowEntireCargo = showEntireCargo;
            PublicRooms = publicRooms;
            FairInPublic = fairInPublic;
            FairInPrivate = fairInPrivate;
        }
    }
}
