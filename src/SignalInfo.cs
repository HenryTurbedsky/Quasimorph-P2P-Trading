using System;
using System.Collections.Generic;
using System.Globalization;

namespace QuasiTrade
{
    /// <summary>
    /// What a trade signal (a trade room) says about itself: its frequency, rules and labels. Kept as
    /// short texts on the Steam lobby, where anyone can put anything, so reading checks it all.
    /// Labels are ids of the game's own item types and factions. There's no free text, so there's
    /// nothing to moderate. Tested, no game types.
    /// </summary>
    public sealed class SignalInfo
    {
        public const string Tag = "quasitrade-signal";
        /// <summary>Raise this when the texts change, so older versions don't see signals they can't read.</summary>
        public const string TagValue = "1";
        public const string FrequencyKey = "frequency", FairKey = "fair", GameKey = "game";
        private const string AccessKey = "access", TradingKey = "trading", LookingForKey = "looking", ByKey = "by", FactionKey = "faction";

        public const int MaxLabels = 3;
        private const int MaxId = 60;

        public string Frequency = "0000";
        public TradeRoom Room = new TradeRoom(RoomAccess.Private, false);
        public string GameVersion = "";
        public List<string> Trading = new List<string>();
        public List<string> LookingFor = new List<string>();

        /// <summary>
        /// Who runs it, and the faction that likes them most. Only a claim until we're inside, because
        /// Steam doesn't tell outsiders who owns a lobby.
        /// </summary>
        public ulong BroadcastBy;
        public string Faction = "";

        public Dictionary<string, string> ToData()
        {
            return new Dictionary<string, string>
            {
                { FrequencyKey, Frequency },
                { AccessKey, Room.Access == RoomAccess.Public ? "public" : "private" },
                { FairKey, Room.FairTradesOnly ? "1" : "0" },
                { GameKey, GameVersion },
                { TradingKey, string.Join(",", Trading) },
                { LookingForKey, string.Join(",", LookingFor) },
                { ByKey, BroadcastBy.ToString(CultureInfo.InvariantCulture) },
                { FactionKey, Faction },
                { Tag, TagValue } // last, so a search can't find it half finished
            };
        }

        /// <summary>Null if anything about it is wrong.</summary>
        /// <param name="get">The text for a key, or empty if there's none.</param>
        public static SignalInfo Read(Func<string, string> get)
        {
            string access = get(AccessKey), fair = get(FairKey), faction = get(FactionKey) ?? "";
            var info = new SignalInfo
            {
                Frequency = get(FrequencyKey), GameVersion = get(GameKey) ?? "", Faction = faction,
                Trading = ReadLabels(get(TradingKey)), LookingFor = ReadLabels(get(LookingForKey))
            };
            if (get(Tag) != TagValue || !SignalFrequency.IsValid(info.Frequency)
                || access != "public" && access != "private" || fair != "0" && fair != "1"
                || info.GameVersion.Length > 32 || faction != "" && !IsId(faction)
                || info.Trading == null || info.LookingFor == null
                || !ulong.TryParse(get(ByKey), NumberStyles.None, CultureInfo.InvariantCulture, out info.BroadcastBy)) return null;
            info.Room = new TradeRoom(access == "public" ? RoomAccess.Public : RoomAccess.Private, fair == "1");
            return info;
        }

        private static List<string> ReadLabels(string text)
        {
            var labels = new List<string>();
            if (string.IsNullOrEmpty(text)) return labels;
            if (text.Length > MaxLabels * (MaxId + 1)) return null;
            foreach (string label in text.Split(','))
            {
                if (!IsId(label) || labels.Contains(label) || labels.Count == MaxLabels) return null;
                labels.Add(label);
            }
            return labels;
        }

        /// <summary>Letters, digits and a few signs, as in the game's own ids.</summary>
        public static bool IsId(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > MaxId) return false;
            foreach (char c in text)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-' || c == '.' || c == ':')) return false;
            return true;
        }
    }

    /// <summary>
    /// A frequency being typed, one digit at a time. Four digits, to find the same people again. It's
    /// no password: anyone could try all 10,000.
    /// </summary>
    public sealed class SignalFrequency
    {
        public const int Digits = 4;

        /// <summary>Zero to four digits.</summary>
        public string Typed { get; private set; } = "";

        public bool Complete { get { return Typed.Length == Digits; } }

        /// <summary>For on screen, such as "44__".</summary>
        public string Shown { get { return Typed.PadRight(Digits, '_'); } }

        /// <summary>A digit after the fourth starts again. Backspace takes one off. False if nothing changed.</summary>
        public bool Type(char key)
        {
            if (key == '\b')
            {
                if (Typed == "") return false;
                Typed = Typed.Substring(0, Typed.Length - 1);
                return true;
            }
            if (key < '0' || key > '9') return false;
            Typed = Complete ? key.ToString() : Typed + key;
            return true;
        }

        public void Set(string frequency)
        {
            Typed = IsValid(frequency) ? frequency : "";
        }

        public static bool IsValid(string text)
        {
            if (text == null || text.Length != Digits) return false;
            foreach (char c in text) if (c < '0' || c > '9') return false;
            return true;
        }
    }

    /// <summary>Which labels the maker of a signal picked. A click takes a label to the next: trading, looking for, neither.</summary>
    public sealed class SignalLabels
    {
        public readonly List<string> Trading = new List<string>();
        public readonly List<string> LookingFor = new List<string>();

        /// <summary>False if nothing changed, because both lists are full. A full list is skipped.</summary>
        public bool Click(string label)
        {
            if (LookingFor.Remove(label)) return true;
            bool wasTrading = Trading.Remove(label);
            List<string> next = wasTrading || Trading.Count >= SignalInfo.MaxLabels ? LookingFor : Trading;
            if (next.Count < SignalInfo.MaxLabels) next.Add(label);
            else return wasTrading;
            return true;
        }
    }
}
