using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MGSC;
using UnityEngine;
using Item = MGSC.BasePickupItem;

namespace QuasiTrade
{
    /// <summary>
    /// Trades that were made, and the only place in the mod where items change hands (Collect). On
    /// the ship that's right away. On a mission the trade waits here until the player is back and
    /// opens it from the hub. The other player never waits for that.
    ///
    /// We don't save the game ourselves. A trade stays in our file until the game's own next save has
    /// it, see PickupBook. So trading works while the ship travels, and doesn't hold up the game.
    /// </summary>
    internal static class Pickups
    {
        private const float LookEverySeconds = 1, TellAfterSeconds = 3;

        private static PickupBook _book;
        private static MagnumCargo _cargo; // the save that's open
        private static int _slot;
        private static readonly Dictionary<Pickup, List<Item>> _given = new Dictionary<Pickup, List<Item>>(); // null for one that's gone
        private static readonly HashSet<Pickup> _told = new HashSet<Pickup>();
        private static float _nextLook, _onShipSince;

        /// <summary>Goes up with every change, so the hub knows when to redraw.</summary>
        public static int Version { get; private set; }

        /// <summary>Trades the player can collect. Oldest first.</summary>
        public static List<Pickup> Waiting
        {
            get { return _book == null || _cargo == null ? new List<Pickup>() : _book.In(_slot).FindAll(pickup => pickup.Waiting); }
        }

        /// <summary>The oldest one with this person, or null.</summary>
        public static Pickup With(ulong friend)
        {
            return Waiting.Find(pickup => pickup.Friend == friend);
        }

        /// <summary>Already traded away, but still in the cargo. Then nothing else should use it.</summary>
        public static bool IsGiven(Item item)
        {
            if (item == null || _given.Count == 0) return false;
            foreach (KeyValuePair<Pickup, List<Item>> entry in _given)
                if (entry.Key.Waiting && entry.Value.Contains(item)) return true;
            return false;
        }

        public static string WhyGiven(Item item)
        {
            foreach (KeyValuePair<Pickup, List<Item>> entry in _given)
                if (entry.Key.Waiting && entry.Value.Contains(item))
                    return "You traded that to " + Invites.NameOf(entry.Key.Friend) + ". Click Trade on the ship to collect your items.";
            return null;
        }

        // ---- A trade was made ----

        public static GivenStack Describe(MagnumCargo cargo, Item item, StackInfo stack, int count)
        {
            int tab = item.Storage == cargo.FridgeStorage ? cargo.ShipCargo.Count : cargo.ShipCargo.IndexOf(item.Storage);
            return new GivenStack { Stack = stack, Count = count, Tab = tab, X = item.InventoryPos.X, Y = item.InventoryPos.Y };
        }

        /// <summary>Written down before anything else happens, so it can't get lost.</summary>
        public static void Add(Pickup pickup, MagnumCargo cargo, IEnumerable<Item> given)
        {
            Read();
            _book.Add(pickup);
            if (cargo == _cargo) _given[pickup] = new List<Item>(given);
            Write();
            Version++;
            string gave = string.Join(", ", pickup.Gave.Select(stack => stack.Count + " " + stack.Stack.Id));
            string got = string.Join(", ", pickup.Got.Select(entry => entry.Offered + " " + entry.Stack.Id));
            string name = Invites.NameOf(pickup.Friend);
            Debug.Log("[QuasiTrade] Trade " + pickup.TradeId + " with " + name + ". Gives: " + gave + ". Gets: " + got + ".");
            TradeRecords.Add(pickup.TradeId, name + " (" + pickup.Friend + ")", gave, got);
        }

        /// <summary>False if we got something this game can't make any more.</summary>
        public static bool CanMake(Pickup pickup)
        {
            return pickup.Got.TrueForAll(entry => StackCodec.Build(entry.Stack, entry.Offered) != null);
        }

        /// <summary>The trade can't be collected, so at least unlock the player's own items.</summary>
        public static void Cancel(Pickup pickup)
        {
            Debug.Log("[QuasiTrade] The player didn't collect trade " + pickup.TradeId + " and kept their items.");
            Drop(pickup);
            Write();
        }

        private static void Drop(Pickup pickup)
        {
            _book.Remove(pickup);
            _given.Remove(pickup);
            Version++;
        }

        // ---- Collecting ----

        /// <summary>What was wrong with the cargo after the last trade, or null. For testing.</summary>
        public static string LastProblem { get; private set; }

        /// <summary>
        /// The items change hands here, and nowhere else. First makes everything we get, so the player
        /// never gives something and gets nothing. Returns a problem, or null if it worked.
        /// </summary>
        public static string Collect(Pickup pickup, MagnumCargo cargo)
        {
            if (!TradeKeeper.OnShip || cargo != _cargo) return "You can collect that on your ship.";
            if (UI.Drag.IsDragging) return "Put down the item you're holding first.";
            var incoming = new List<Item>();
            foreach (OfferedStack entry in pickup.Got)
            {
                Item item = StackCodec.Build(entry.Stack, entry.Offered);
                if (item == null) return "Your game doesn't have " + entry.Stack.Id + " any more. Turn its mod back on, or right-click to keep your own items.";
                incoming.Add(item);
            }

            List<Item> given;
            if (!_given.TryGetValue(pickup, out given)) given = Locate(pickup);
            Dictionary<string, int> expected = CountCargo();
            pickup.CollectedAt = DateTime.UtcNow.Ticks; // first, so a problem below can't make it happen twice
            for (int i = 0; i < pickup.Gave.Count; i++)
            {
                Item item = given[i];
                int count = pickup.Gave[i].Count;
                // Gone, for example used up on the mission. The player still gets what they traded for.
                if (item == null || item.Storage == null || !TradeSession.IsIn(_cargo, item)) continue;
                count = Math.Min(count, item.StackCount);
                Count(expected, item.Id, -AmountIn(item, count));
                Try(() => Take(item, count));
            }
            var time = UI.Resolve<SpaceTime>();
            // Like the game's own rewards, they go where the player's tab filters say, and food to the
            // fridge. Only never to the recycling tab.
            bool blocked = _cargo.RecyclingTab.SortTemporarilyBlocked;
            _cargo.RecyclingTab.SortTemporarilyBlocked = true;
            foreach (Item item in incoming)
            {
                Count(expected, item.Id, AmountIn(item, item.StackCount));
                Try(() => MagnumCargoSystem.AddCargo(_cargo, time, item, null, false, true));
            }
            _cargo.RecyclingTab.SortTemporarilyBlocked = blocked;
            _given.Remove(pickup);
            Write();
            Version++;
            TradeSession.CargoSwapped();

            Dictionary<string, int> actual = CountCargo();
            LastProblem = expected.Keys.Union(actual.Keys).Where(id => CountOf(expected, id) != CountOf(actual, id))
                .Select(id => id + ": " + CountOf(actual, id) + " instead of " + CountOf(expected, id)).FirstOrDefault();
            if (LastProblem == null) Debug.Log("[QuasiTrade] Trade " + pickup.TradeId + " collected. The cargo is exactly right.");
            else Debug.LogError("[QuasiTrade] Trade " + pickup.TradeId + " went wrong. " + LastProblem);
            return null;
        }

        private static void Try(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Debug.LogException(e); // the other items still have to move
            }
        }

        private static void Take(Item item, int count)
        {
            if (count >= item.StackCount)
            {
                item.Storage.Remove(item);
                return;
            }
            item.StackCount -= (short)count;
            if (item.IsUsable) item.Comp<UsableItemComponent>().FixValuesAfterReStack(count);
        }

        /// <summary>A loaded save has new item objects. The same place first, then one just like it.</summary>
        private static List<Item> Locate(Pickup pickup)
        {
            List<ItemStorage> tabs = Tabs();
            var found = new List<Item>();
            foreach (GivenStack given in pickup.Gave)
            {
                List<Item> all = tabs.SelectMany(tab => tab.Items).Where(item => item.Id == given.Stack.Id && item.StackCount >= given.Count
                    && !ItemInteractionSystem.IsQuestItem(item) && !found.Contains(item) && !IsGiven(item)).ToList();
                byte[] looks = Looks(given.Stack);
                found.Add(all.Find(item => given.Tab >= 0 && given.Tab < tabs.Count && item.Storage == tabs[given.Tab]
                        && item.InventoryPos.X == given.X && item.InventoryPos.Y == given.Y)
                    ?? all.Find(item => Looks(StackCodec.Describe(item, 0)).SequenceEqual(looks)));
            }
            return found;
        }

        private static byte[] Looks(StackInfo stack)
        {
            float hours = stack.HoursLeft;
            uint key = stack.Key;
            stack.HoursLeft = 0;
            stack.Key = 0;
            byte[] bytes = TradeWire.Write(writer => TradeWire.WriteStack(writer, stack));
            stack.HoursLeft = hours;
            stack.Key = key;
            return bytes;
        }

        private static List<ItemStorage> Tabs()
        {
            return new List<ItemStorage>(_cargo.ShipCargo) { _cargo.FridgeStorage };
        }

        /// <summary>
        /// Of things like medkits the uses count: two that are partly used can become one. Materials have
        /// uses too, but the game leaves those at 1 for any stack.
        /// </summary>
        private static int AmountIn(Item item, int count)
        {
            if (!item.IsUsable) return count;
            var uses = item.Comp<UsableItemComponent>();
            return count >= item.StackCount ? uses.CurrentUsageValue : count * uses.MaxUsageValue;
        }

        /// <summary>How much of each item is anywhere in our cargo.</summary>
        private static Dictionary<string, int> CountCargo()
        {
            var counts = new Dictionary<string, int>();
            foreach (ItemStorage tab in Tabs().Concat(new[] { _cargo.RecyclingStorage }))
                foreach (Item item in tab.Items) Count(counts, item.Id, AmountIn(item, item.StackCount));
            return counts;
        }

        private static void Count(Dictionary<string, int> counts, string id, int change)
        {
            counts[id] = CountOf(counts, id) + change;
        }

        private static int CountOf(Dictionary<string, int> counts, string id)
        {
            int count;
            counts.TryGetValue(id, out count);
            return count;
        }

        // ---- Every frame ----

        /// <summary>Call on the ship and in missions, but not while a save is still loading.</summary>
        public static void Tick(MagnumCargo cargo)
        {
            Read();
            if (cargo != _cargo)
            {
                _cargo = cargo;
                _given.Clear();
                _told.Clear();
                Version++;
                if (cargo == null) return;
                var metadata = UI.Resolve<SavedGameMetadata>();
                _slot = metadata.Slot;
                if (_book.Loaded(_slot, metadata.Played.TotalMinutes, SavedAt())) Write();
                foreach (Pickup pickup in Waiting) _given[pickup] = Locate(pickup);
            }
            if (_cargo == null) return;
            if (!TradeKeeper.OnShip) _onShipSince = Time.unscaledTime;
            if (Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + LookEverySeconds;
            if (_book.In(_slot).Exists(pickup => !pickup.Waiting) && _book.Saved(_slot, SavedAt())) Write();
            if (Time.unscaledTime - _onShipSince < TellAfterSeconds) return; // the ship view is still fading in
            foreach (Pickup pickup in Waiting)
                if (_told.Add(pickup))
                    TradeSession.PopUp("Your trade with " + Invites.NameOf(pickup.Friend) + " is complete. Click Trade to collect your items.");
        }

        // ---- Files ----

        /// <summary>When the game last wrote this save, as UTC ticks. 0 if it never did.</summary>
        private static long SavedAt()
        {
            string path = Path.Combine(Application.persistentDataPath, "slot_" + _slot + "_session.dat");
            return File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0;
        }

        private static string FilePath { get { return Path.Combine(Settings.Folder, "trades-to-collect.txt"); } }

        private static void Read()
        {
            if (_book != null) return;
            try
            {
                _book = File.Exists(FilePath) ? PickupBook.FromText(File.ReadAllText(FilePath)) : new PickupBook();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't read the trades to collect: " + e.Message);
                _book = new PickupBook();
            }
        }

        /// <summary>Writes a new file next to it first, so there's always a whole one. If it fails, the trade still works, only not after a crash.</summary>
        private static void Write()
        {
            string next = FilePath + ".new";
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(_book.ToText());
                using (var stream = new FileStream(next, FileMode.Create, FileAccess.Write))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(FilePath)) File.Replace(next, FilePath, null);
                else File.Move(next, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogError("[QuasiTrade] Couldn't write the trades to collect: " + e.Message);
            }
        }
    }
}
