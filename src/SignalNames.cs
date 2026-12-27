using System;
using System.Collections.Generic;
using System.Linq;
using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>The factions of the player's own game, and who likes them most. Only for show.</summary>
    internal static class FactionList
    {
        public static List<string> All()
        {
            return Data.Factions.Records.Where(faction => faction.Enabled && SignalInfo.IsId(faction.Id)
                && Localization.HasKey("faction." + faction.Id + ".name")).Select(faction => faction.Id).ToList();
        }

        /// <summary>The faction the player has the best reputation with, or empty if none likes them.</summary>
        public static string Mine()
        {
            var factions = UI.Resolve<MGSC.Factions>();
            Faction best = null;
            if (factions != null)
                foreach (Faction faction in factions.Values)
                    if (faction.PlayerReputation > (best == null ? 0 : best.PlayerReputation) && SignalInfo.IsId(faction.Id)) best = faction;
            return best == null ? "" : best.Id;
        }

        /// <summary>Its icon, or null if our game doesn't have that faction.</summary>
        public static Sprite IconOf(string id)
        {
            FactionRecord record = string.IsNullOrEmpty(id) ? null : Data.Factions.GetRecord(id, true);
            return record == null || record.Descriptor == null ? null : record.Descriptor.SmallIcon;
        }
    }

    /// <summary>The labels for trade signals: the game's own item types and factions, in the player's language.</summary>
    internal static class SignalNames
    {
        private const string Item = "item:", FactionStart = "faction:";

        private static readonly ItemClass[] NotTraded =
            { ItemClass.None, ItemClass.QuestItem, ItemClass.PlaceableObstacle, ItemClass.Key };

        public static List<string> All()
        {
            return ((ItemClass[])Enum.GetValues(typeof(ItemClass))).Except(NotTraded).Select(type => Item + type)
                .Concat(FactionList.All().Select(id => FactionStart + id)).ToList();
        }

        /// <summary>Null if our game doesn't have it, so another player's text never gets on screen.</summary>
        public static string Of(string label)
        {
            ItemClass type;
            if (label.StartsWith(Item))
            {
                string name = label.Substring(Item.Length);
                return Enum.TryParse(name, out type) && type.ToString() == name && !NotTraded.Contains(type) ? Text("item.class." + type, name) : null;
            }
            if (!label.StartsWith(FactionStart)) return null;
            string id = label.Substring(FactionStart.Length);
            return Data.Factions.GetRecord(id, true) == null ? null : Text("faction." + id + ".name", id);
        }

        /// <summary>Such as "Ammo, Food", or "anything".</summary>
        public static string List(List<string> labels)
        {
            List<string> names = labels.Select(Of).Where(name => name != null).ToList();
            return names.Count == 0 ? "anything" : string.Join(", ", names);
        }

        private static string Text(string key, string otherwise)
        {
            return Localization.HasKey(key) ? Localization.Get(key) : otherwise;
        }
    }
}
