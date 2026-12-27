using System;
using System.Collections.Generic;
using System.Linq;
using MGSC;
using UnityEngine;
using Item = MGSC.BasePickupItem;

namespace QuasiTrade
{
    /// <summary>
    /// The part of a trade that's for real friends: showing each other cargo and offers, and the
    /// one place in the mod where items change hands (Swap). A setting for testing lets pretend
    /// friends use that too.
    /// </summary>
    internal sealed partial class TradeSession : ITradeSide
    {
        private const float ShowCargoEverySeconds = 0.5f; // only what changed
        private const int MaxKnown = 10000;

        private sealed class KnownStack
        {
            public Item Item;
            public byte[] Description; // to notice changes
        }

        private readonly Dictionary<Item, uint> _keys = new Dictionary<Item, uint>(); // our stacks, as we number them
        private readonly Dictionary<uint, KnownStack> _known = new Dictionary<uint, KnownStack>(); // theirs
        private readonly Dictionary<int, int> _shownTabs = new Dictionary<int, int>();
        private List<OfferedStack> _theirStacks = new List<OfferedStack>();
        private List<Item> _incoming;
        private string _theirProblem;
        private bool _cargoChanged, _wasJoined, _wasQuiet;
        private float _nextShow;
        private uint _nextKey = 1;
        private HashSet<uint> _askedBefore = new HashSet<uint>();
        private List<uint> _askedWhileLocked;

        /// <summary>Goes up when items changed hands, so cargo screens know to redraw.</summary>
        public static int Swaps { get; private set; }

        /// <summary>Items really changed hands. False in a practice trade.</summary>
        public bool Swapped { get; private set; }

        /// <summary>Null in a trade with a pretend friend.</summary>
        public TradeLink Link { get; private set; }

        /// <summary>Goes up when the friend's cargo gets other tabs, so the screen makes them again.</summary>
        public int FriendTabsVersion { get; private set; }

        private void ConnectToFriend()
        {
            ulong number = BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(), 0) | 1; // anything but 0
            Link = new TradeLink(TradeNetwork.Me, FriendId, number, () => TradeNetwork.Now,
                (type, about, body) => TradeNetwork.Send(FriendId, type, about, body), this);
            TradeNetwork.StopWaiting(FriendId);
            Link.Open();
        }

        private void TickRemote()
        {
            Link.Tick();
            if (Deal.Done || !IsOpen) return;
            if (Link.Quiet != _wasQuiet)
            {
                _wasQuiet = Link.Quiet;
                Say(!_wasQuiet ? FriendName + " is back."
                    : "Lost contact with " + FriendName + ". " + (Link.InDoubt
                        ? "This waits until their game says if the items changed hands."
                        : "The trade closes soon if they don't come back."));
            }
            if (Link.Joined && !Deal.Locked && Time.unscaledTime >= _nextShow) ShowMyCargo();
        }

        // ---- What we show them ----

        private uint KeyOf(Item item)
        {
            uint key;
            if (!_keys.TryGetValue(item, out key)) _keys[item] = key = _nextKey++;
            return key;
        }

        private void SendMyOffer()
        {
            if (Link == null) return;
            var offer = new List<OfferedStack>();
            foreach (Item item in MyOffer.Items)
                offer.Add(new OfferedStack { Stack = StackCodec.Describe(item, KeyOf(item)), Offered = MyOffer.CountOf(item) });
            Link.SendOffer(offer);
        }

        /// <summary>
        /// Sends every tab that changed since last time. The first one is our items for trade. The
        /// rest of the cargo only follows if the player chose to show it.
        /// </summary>
        private void ShowMyCargo()
        {
            _nextShow = Time.unscaledTime + ShowCargoEverySeconds;
            var tabs = new List<List<Item>> { TradeItems.All };
            if (_showsAll)
            {
                tabs.AddRange(MyCargo.ShipCargo.Take(TradeWire.MaxTabs - 2).Select(tab => tab.Items));
                tabs.Add(MyCargo.FridgeStorage.Items);
            }
            for (int i = 0; i < tabs.Count; i++)
            {
                int state = tabs.Count;
                var items = new List<Item>();
                foreach (Item item in tabs[i])
                {
                    if (ItemInteractionSystem.IsQuestItem(item) || i > 0 && TradeItems.Contains(item)) continue;
                    items.Add(item);
                    state = HashCode.Combine(state, KeyOf(item), item.StackCount, ConditionOf(item));
                }
                int before;
                if (_shownTabs.TryGetValue(i, out before) && before == state) continue;
                _shownTabs[i] = state;
                Link.ShowCargo(i, tabs.Count, items.ConvertAll(item => StackCodec.Describe(item, KeyOf(item))));
            }
        }

        private void ShowMyCargoAgain()
        {
            if (Link == null) return;
            _shownTabs.Clear();
            ShowMyCargo();
        }

        private void SendMyRequests()
        {
            if (Link != null)
                Link.AskFor(_known.Where(entry => IAsked.Contains(entry.Value.Item)).Select(entry => entry.Key).ToList());
        }

        // ---- What they show us ----

        public void TheyJoined()
        {
            ShowMyCargoAgain();
            SendMyRequests();
            if (_wasJoined) return; // only catching up after a lost connection
            _wasJoined = true;
            Say(FriendName + " joined the trade. " + (TradeItems.All.Count == 0 ? NoItems : "Click items to offer them."));
            Tell(FriendName + " opened the trade.");
        }

        public void TheyEnded()
        {
            Invites.Forget(FriendId);
            if (Deal.Done)
            {
                Say(FriendName + " left. Your trade is complete.");
                return;
            }
            Close();
            Invites.Tell(FriendName + " ended the trade or closed their save. Nothing was traded.");
        }

        public void TheirMissionChanged(bool started)
        {
            if (Deal.Done) return;
            Say(FriendName + (!started ? " is back on their ship."
                : Deal.Agreed ? " started a mission. The trade finishes when they're back." : " started a mission. Your trade stays open."));
        }

        public void TheyVanished()
        {
            End(); // also tells them, in case it was only the connection
            Invites.Forget(FriendId);
            Invites.Tell("Lost the connection to " + FriendName + ", so the trade closed. Nothing was traded.");
        }

        public void TheyOffered(List<OfferedStack> offer)
        {
            var before = new HashSet<Item>(TheirOffer.Items);
            _theirStacks = offer;
            _theirProblem = null;
            TheirOffer.Clear();
            Item added = null;
            int addedCount = 0;
            bool asked = false;
            foreach (OfferedStack entry in offer)
            {
                Item item = Know(entry.Stack);
                if (item == null)
                {
                    _theirProblem = FriendName + " offers something your game doesn't have, so you can't accept this. Do you both use the same mods?";
                    continue;
                }
                TheirOffer.Add(item, entry.Offered, entry.Stack.Count);
                if (entry.Offered == entry.Stack.Count) asked |= IAsked.Remove(item);
                if (before.Contains(item)) continue;
                added = item;
                addedCount++;
            }
            if (asked) SendMyRequests();
            string change = offer.Count == 0 ? FriendName + " took back their offer."
                : addedCount == 1 ? FriendName + " offered " + NameOf(added) + "."
                : FriendName + " changed their offer.";
            Say(_theirProblem ?? change);
            Tell(change);
        }

        public void TheirAcceptChanged()
        {
            Say(Deal.TheyAccepted ? FriendName + " accepted. Check the items." : FriendName + " took back their accept.");
            if (Deal.TheyAccepted) Tell(FriendName + " accepted your trade.");
        }

        public void TheyAskedFor(List<uint> keys)
        {
            if (Deal.Locked) _askedWhileLocked = keys; // their game won't repeat it
            if (Deal.Done || Deal.Locked) return;
            var wanted = new HashSet<uint>(keys);
            List<Item> asked = Tradable(MyCargo).FindAll(
                item => wanted.Contains(KeyOf(item)) && (_showsAll || TradeItems.Contains(item)));
            // Their game repeats the whole list with every change. Only react to what's new on it,
            // or something we took back would jump into our offer again.
            List<Item> added = asked.FindAll(item => !_askedBefore.Contains(KeyOf(item)) && MyOffer.CountOf(item) < item.StackCount);
            _askedBefore = wanted;

            asked.RemoveAll(TradeItems.Contains);
            foreach (Item item in new List<Item>(TheyAsked.Items)) TheyAsked.Remove(item);
            foreach (Item item in asked) TheyAsked.Ask(item);
            Version++;

            TheyPicked(added.FindAll(TradeItems.Contains));
            added.RemoveAll(TradeItems.Contains);
            if (added.Count == 0) return;
            string text = FriendName + " asks for " + NameOf(added[0]) + " from the rest of your cargo"
                + (added.Count > 1 ? ", and more." : ".");
            Say(text);
            Tell(text);
        }

        public void TheyShowed(int tab, int tabs, List<StackInfo> stacks)
        {
            if (!IAsked.Shared || FriendCargo.ShipCargo.Count != tabs)
            {
                SetFriendTabs(tabs);
                IAsked.Share(true);
            }
            ItemStorage storage = FriendCargo.ShipCargo[tab];
            storage.RemoveAllItems();
            foreach (StackInfo stack in stacks)
            {
                Item item = Know(stack);
                if (item == null) continue; // from a mod we don't have
                // One at first, because our game may only allow smaller stacks and would split it.
                item.StackCount = 1;
                storage.ExpandHeightAndPutItem(item);
                item.SetMaxStack((short)Math.Max(item.MaxStack, stack.Count));
                item.StackCount = (short)stack.Count;
            }
            bool gone = false;
            foreach (Item item in new List<Item>(IAsked.Items))
                if (item.Storage == null) gone |= IAsked.Remove(item);
            if (gone) SendMyRequests();
            if (tab == 0) PickWanted();
            if (_known.Count > MaxKnown)
                foreach (uint key in _known.Keys.ToList())
                    if (_known[key].Item.Storage == null && TheirOffer.CountOf(_known[key].Item) == 0) _known.Remove(key);
            Version++;
        }

        public void TheyHidCargo()
        {
            if (!IAsked.Shared) return;
            IAsked.Share(false);
            SetFriendTabs(1);
            Say(FriendName + " no longer shares their cargo.");
        }

        /// <summary>The first tab is their items for trade. If there are more, the last is their fridge.</summary>
        private void SetFriendTabs(int count)
        {
            FriendCargo.ShipCargo.Clear();
            FriendCargo.Tabs.Clear();
            for (int i = 0; i < count; i++)
            {
                bool fridge = count > 1 && i == count - 1;
                MagnumCargoTab named = fridge ? MyCargo.FridgeTab : MyCargo.Tabs[Mathf.Clamp(i - 1, 0, MyCargo.Tabs.Count - 1)];
                FriendCargo.ShipCargo.Add(new ItemStorage(ItemStorageSource.ShipCargo, MyCargo.ShipCargo[0].Width, 5));
                FriendCargo.Tabs.Add(CargoCopy.FriendTab(named));
            }
            FriendTabsVersion++;
            Version++;
        }

        /// <summary>
        /// Our picture of one of their stacks. The same one as long as it doesn't change, so an offer,
        /// a request and their cargo all mean the same item. Null if our game doesn't have it.
        /// </summary>
        private Item Know(StackInfo stack)
        {
            float hours = stack.HoursLeft;
            stack.HoursLeft = 0; // always counting down, and no reason to make a new picture
            byte[] description = TradeWire.Write(writer => TradeWire.WriteStack(writer, stack));
            stack.HoursLeft = hours;
            KnownStack known;
            _known.TryGetValue(stack.Key, out known);
            if (known != null && known.Description.SequenceEqual(description)) return known.Item;

            Item item = StackCodec.Build(stack, stack.Count);
            if (item == null) return null;
            if (known != null)
            {
                IAsked.Replace(known.Item, item);
                if (known.Item.Storage != null) known.Item.Storage.Remove(known.Item);
            }
            _known[stack.Key] = new KnownStack { Item = item, Description = description };
            return item;
        }

        // ---- The swap. TradeLink decides when ----

        public bool CanStartSwap { get { return TradeKeeper.OnShip && !TradeNetwork.IsOnMission(FriendId); } }

        public bool CanMoveItems { get { return !UI.Drag.IsDragging; } }

        public string PrepareSwap()
        {
            if (_theirProblem != null) return _theirProblem;
            if (!TradeKeeper.OnShip) return "Trades only finish on the ship."; // left in the last moment
            if (CargoChanged())
            {
                _cargoChanged = true;
                return "Your cargo changed.";
            }
            foreach (Item item in MyOffer.Items)
            {
                string problem = StackCodec.WhyNot(item, MyOffer.CountOf(item));
                if (problem != null) return problem;
            }
            _incoming = new List<Item>();
            foreach (OfferedStack entry in _theirStacks)
            {
                Item item = StackCodec.Build(entry.Stack, entry.Offered);
                if (item == null) return FriendName + " offers something your game can't make.";
                _incoming.Add(item);
            }
            // The last check, because from here on these items are only for this trade.
            Item taken;
            if (_claims.TryClaim(this, MyOffer.Items, out taken)) return null;
            return NameOf(taken) + " is being traded with " + ((TradeSession)_claims.OwnerOf(taken)).FriendName + " right now.";
        }

        public void SwapCalledOff(string why)
        {
            _incoming = null;
            _claims.Release(this);
            if (_cargoChanged)
            {
                _cargoChanged = false;
                MyOfferChanged("Your cargo changed, so your offer did too.");
            }
            else Say((why == null ? "" : why + " ") + "Nothing was traded. Both must accept again.");
            Tell("Your trade with " + FriendName + " didn't go through. Nothing was traded.");
            if (_askedWhileLocked == null || Deal.Locked) return;
            List<uint> keys = _askedWhileLocked;
            _askedWhileLocked = null;
            TheyAskedFor(keys);
        }

        public void Swap(string tradeId)
        {
            string gave = Describe(MyOffer), got = string.Join(", ", _incoming.Select(item => item.StackCount + " " + item.Id));
            Debug.Log("[QuasiTrade] Trade " + tradeId + " with " + FriendName + ". Gave: " + gave + ". Got: " + got + ".");
            TradeRecords.Add(tradeId, FriendName + " (" + FriendId + ")", gave, got);

            // Usually changes nothing. We promised these items, so if one moved in the last moment, follow it.
            MyOffer.Match(TradableCount, item => new Item[0]);
            var given = new List<Item>(MyOffer.Items);
            foreach (Item item in given)
            {
                try
                {
                    TakeFromCargo(item, MyOffer.CountOf(item));
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
            var time = UI.Resolve<SpaceTime>();
            foreach (Item item in _incoming)
            {
                try
                {
                    MagnumCargoSystem.AddCargo(MyCargo, time, item);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
            _incoming = null;
            foreach (Item item in TheirOffer.Items) // they don't have these any more
                if (item.Storage != null && FriendCargo.ShipCargo.Contains(item.Storage)) item.Storage.Remove(item);
            Swaps++;
            Swapped = true;
            _claims.Release(this);
            foreach (TradeSession other in All)
                if (other != this) other.WentTo(FriendName, given);
        }

        private bool SwapsWithPretend
        {
            get { return Link == null && Settings.TestMode && Settings.SwapWithPretendFriends; }
        }

        /// <summary>
        /// For testing. Does what TradeLink does in a real trade, with the same code from here on:
        /// their offer goes through our byte format, then Prepare, Swap and AfterSwap. Then
        /// counts the cargo, to be sure that nothing got lost or doubled.
        /// </summary>
        private void SwapWithPretendFriend()
        {
            var offer = new List<OfferedStack>();
            foreach (Item item in TheirOffer.Items)
                offer.Add(new OfferedStack { Stack = StackCodec.Describe(item, KeyOf(item)), Offered = TheirOffer.CountOf(item) });
            _theirStacks = null;
            TradeWire.TryRead(TradeWire.Write(writer => TradeWire.WriteOffer(writer, offer)),
                reader => _theirStacks = TradeWire.ReadOffer(reader));
            string problem = _theirStacks == null ? "The pretend friend's offer couldn't be read."
                : !CanMoveItems ? "Put down the item you're holding first." : PrepareSwap();
            if (problem != null)
            {
                Deal.CallOff();
                SwapCalledOff(problem);
                return;
            }

            Dictionary<string, int> expected = CountCargo();
            foreach (Item item in MyOffer.Items) Count(expected, item.Id, -MyOffer.CountOf(item));
            foreach (Item item in _incoming) Count(expected, item.Id, item.StackCount);
            Deal.Finish();
            Swap("test-" + Guid.NewGuid());
            Dictionary<string, int> actual = CountCargo();
            AfterSwap();

            List<string> wrong = expected.Keys.Union(actual.Keys).Where(id => CountOf(expected, id) != CountOf(actual, id))
                .Select(id => id + ": " + CountOf(actual, id) + " instead of " + CountOf(expected, id)).ToList();
            if (wrong.Count == 0)
            {
                Debug.Log("[QuasiTrade] Test trade checked: the cargo is exactly right.");
                Say("Test trade complete, and your cargo is exactly right. Your game was saved.");
                return;
            }
            Debug.LogError("[QuasiTrade] Test trade went wrong. " + string.Join(", ", wrong));
            Say("Test trade went WRONG. " + wrong[0] + (wrong.Count > 1 ? ", and more in the log." : "."));
        }

        /// <summary>How many of each item are anywhere in our cargo.</summary>
        private Dictionary<string, int> CountCargo()
        {
            var counts = new Dictionary<string, int>();
            foreach (ItemStorage tab in MyCargo.ShipCargo.Concat(new[] { MyCargo.FridgeStorage, MyCargo.RecyclingStorage }))
                foreach (Item item in tab.Items) Count(counts, item.Id, item.StackCount);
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

        private static void TakeFromCargo(Item item, int count)
        {
            if (count >= item.StackCount)
            {
                item.Storage.Remove(item);
                return;
            }
            item.StackCount -= (short)count;
            var uses = item.Comp<UsableItemComponent>();
            if (uses != null) uses.FixValuesAfterReStack(count);
        }

        public void AfterSwap()
        {
            IAsked.Share(false);
            TheyAsked.Share(false);
            // Both save right away, so quitting without saving can't bring back what was given.
            UI.Resolve<SaveManager>().SaveGame();
            Say(""); // the screen itself shows that the trade was made
            Tell("Your trade with " + FriendName + " is complete.");
        }

        private static string Describe(TradeOffer<Item> offer)
        {
            return string.Join(", ", offer.Items.Select(item => offer.CountOf(item) + " " + item.Id));
        }
    }
}
