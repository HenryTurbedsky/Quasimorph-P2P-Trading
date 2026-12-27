using System;
using System.Collections.Generic;
using System.IO;
using MGSC;
using SimpleJSON;
using UnityEngine;
using Item = MGSC.BasePickupItem;

namespace QuasiTrade
{
    /// <summary>
    /// The player's items for trade. They stay in the cargo, but are locked (ItemGuard), and friends
    /// see them in a trade. Only what's in here can be offered. Kept in our own file for each save
    /// slot, because the save itself must stay as the game made it.
    /// Nothing in this file may move an item in the cargo.
    /// </summary>
    internal static class TradeItems
    {
        public const int Columns = 8, Rows = 5; // the same as a cargo tab
        private const float SaveEverySeconds = 2, LookEverySeconds = 0.5f;

        private static readonly TradeSelection<Item> _items = new TradeSelection<Item>(Columns, Rows);
        private static MagnumCargo _cargo; // the save these items belong to
        private static float _nextSave, _nextLook;
        private static int _looks; // what the pictures show, as a number
        private static string _saved;

        /// <summary>Goes up with every change, so screens know when to redraw.</summary>
        public static int Version { get; private set; }

        /// <summary>In the player's own order.</summary>
        public static List<Item> All { get { return _items.Items; } }

        public static int UsedCells { get { return _items.UsedCells; } }

        public static bool Contains(Item item)
        {
            return _items.Contains(item);
        }

        public static int CellOf(Item item)
        {
            return _items.CellOf(item);
        }

        /// <summary>For trade, or in an open offer. Then nothing else may use it.</summary>
        public static bool IsLocked(Item item)
        {
            return item != null && (_items.Contains(item) || TradeSession.IsReserved(item) || Pickups.IsGiven(item));
        }

        /// <summary>Is this in the player's cargo, so it could be put up for trade?</summary>
        public static bool IsOurs(Item item)
        {
            return item != null && IsOurTab(item.Storage);
        }

        /// <summary>Is this one of the player's cargo tabs, or the fridge?</summary>
        public static bool IsOurTab(ItemStorage storage)
        {
            return _cargo != null && TradeSession.IsTabOf(_cargo, storage);
        }

        /// <summary>May it be moved around the cargo? Everything can, except during the swap.</summary>
        public static bool CanMove(Item item)
        {
            return !TradeSession.IsSwapping(item) && !Pickups.IsGiven(item);
        }

        /// <summary>Returns a problem for the player, or null if it worked.</summary>
        public static string Add(Item item)
        {
            if (_items.Contains(item)) return null;
            if (Pickups.IsGiven(item)) return Pickups.WhyGiven(item);
            if (!IsOurs(item)) return "Only items in your ship cargo can be traded.";
            string problem = StackCodec.WhyNot(item, item.StackCount);
            if (problem != null) return problem;
            if (!_items.Add(item, item.InventoryWidthSize)) return "There's no room left in your items for trade.";
            Changed();
            return null;
        }

        /// <summary>Unlocks an item, and takes it out of all open offers. Returns a problem, or null if it worked.</summary>
        public static string Remove(Item item)
        {
            if (TradeSession.IsSwapping(item)) return "That item is being traded right now.";
            if (!_items.Remove(item)) return null;
            Changed();
            foreach (TradeSession trade in TradeSession.All) trade.NoLongerForTrade(item);
            return null;
        }

        public static void Move(Item item, int cell)
        {
            if (_items.Move(item, cell)) Changed();
        }

        private static void Changed()
        {
            Version++;
            _nextSave = 0;
        }

        /// <summary>Call every frame on the ship and in missions, but not while a save is still loading.</summary>
        public static void Tick(MagnumCargo cargo)
        {
            if (cargo != _cargo)
            {
                _cargo = cargo;
                _items.Clear();
                Version++;
                if (cargo != null) Load();
            }
            if (_cargo == null) return;

            // Traded, used up by the game, or gone some other way.
            foreach (Item item in _items.Items)
                if ((!TradeSession.IsIn(_cargo, item) || Pickups.IsGiven(item)) && _items.Remove(item)) Changed();
            if (Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + LookEverySeconds;
                int looks = 0;
                foreach (Item item in _items.Items) looks = HashCode.Combine(looks, item.Id, item.StackCount, TradeSession.ConditionOf(item));
                if (looks != _looks) Version++;
                _looks = looks;
            }
            if (Time.unscaledTime < _nextSave) return;
            _nextSave = Time.unscaledTime + SaveEverySeconds;
            Save();
        }

        // ---- Our file ----

        private static string FilePath
        {
            get { return Path.Combine(Settings.Folder, "items-for-trade-" + UI.Resolve<SavedGameMetadata>().Slot + ".json"); }
        }

        private static List<ItemStorage> Tabs()
        {
            return new List<ItemStorage>(_cargo.ShipCargo) { _cargo.FridgeStorage };
        }

        /// <summary>Writes where each item is, if that changed. A loaded save has new item objects, so we have to find them again.</summary>
        private static void Save()
        {
            try
            {
                List<ItemStorage> tabs = Tabs();
                var list = new JSONArray();
                foreach (Item item in _items.Items)
                {
                    if (item.Storage == null) return; // being moved this moment. Try again later
                    var entry = new JSONObject();
                    entry["cell"] = _items.CellOf(item);
                    entry["id"] = item.Id;
                    entry["count"] = (int)item.StackCount;
                    entry["tab"] = tabs.IndexOf(item.Storage);
                    entry["x"] = item.InventoryPos.X;
                    entry["y"] = item.InventoryPos.Y;
                    list.Add(entry);
                }
                string now = list.ToString();
                if (now == _saved) return;
                var json = new JSONObject();
                json["minutesPlayed"] = (int)UI.Resolve<SavedGameMetadata>().Played.TotalMinutes;
                json["items"] = list;
                Directory.CreateDirectory(Settings.Folder);
                File.WriteAllText(FilePath, json.ToString(2));
                _saved = now;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't save your items for trade: " + e.Message);
                _saved = null;
                _nextSave = Time.unscaledTime + 60;
            }
        }

        private static void Load()
        {
            _saved = null;
            try
            {
                if (!File.Exists(FilePath)) return;
                JSONNode json = JSON.Parse(File.ReadAllText(FilePath));
                // A new game in a slot that had another one. Those items weren't these.
                if (UI.Resolve<SavedGameMetadata>().Played.TotalMinutes < 1 && json["minutesPlayed"].AsInt >= 1) return;

                List<ItemStorage> tabs = Tabs();
                int lost = 0;
                foreach (JSONNode entry in json["items"].AsArray.Children)
                {
                    string id = entry["id"].Value;
                    int tab = entry["tab"].AsInt, x = entry["x"].AsInt, y = entry["y"].AsInt, count = entry["count"].AsInt;
                    Item item = null;
                    if (tab >= 0 && tab < tabs.Count)
                        item = tabs[tab].Items.Find(i => i.Id == id && i.InventoryPos.X == x && i.InventoryPos.Y == y && Free(i));
                    // In an older save it can be somewhere else.
                    for (int i = 0; i < tabs.Count && item == null; i++)
                        item = tabs[i].Items.Find(other => other.Id == id && other.StackCount == count && Free(other));
                    if (item == null || !_items.AddAt(item, item.InventoryWidthSize, entry["cell"].AsInt)
                        && !_items.Add(item, item.InventoryWidthSize)) lost++;
                }
                Debug.Log("[QuasiTrade] " + _items.Items.Count + " items for trade loaded, " + lost + " not found.");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't load your items for trade: " + e);
            }
        }

        private static bool Free(Item item)
        {
            return !_items.Contains(item) && !item.IsModifiedItem && !ItemInteractionSystem.IsQuestItem(item);
        }
    }
}
