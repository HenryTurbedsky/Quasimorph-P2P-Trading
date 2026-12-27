using System;
using System.Collections.Generic;
using MGSC;
using UnityEngine;
using Item = MGSC.BasePickupItem;

namespace QuasiTrade
{
    /// <summary>
    /// An open trade with another player or a pretend friend. Several can be open at once, one with each
    /// person, even with the same items: the first to finish gets them. Trades live apart from the trade
    /// screen, so the player can close the screen, play on and come back. They aren't saved: they end
    /// when the game closes or loads another save, and offered items never leave the cargo before the swap.
    /// Nothing in this file may move an item. Only Pickups does, after both players accepted.
    /// </summary>
    internal sealed partial class TradeSession
    {
        private const int MaxFriendStacks = 3;
        public const string NoItems = "You have no items for trade. Go to All trades, then Select items for trading.";
        private const float PretendActsAfterSeconds = 20;

        private static readonly List<TradeSession> _open = new List<TradeSession>();
        private static readonly ItemClaims<Item> _claims = new ItemClaims<Item>();

        /// <summary>A copy, so trades can end while going through it.</summary>
        public static List<TradeSession> All { get { return new List<TradeSession>(_open); } }

        public static bool Any { get { return _open.Count > 0; } }

        public static bool AnyNews { get { return _open.Exists(trade => trade.HasNews); } }

        /// <summary>Goes up when any trade changes, starts or ends.</summary>
        public static int AnyVersion { get; private set; }

        /// <summary>The one on the trade screen, or null.</summary>
        public static TradeSession Viewed { get { return _open.Find(trade => trade.Viewing); } }

        /// <summary>The open trade with this person, or null.</summary>
        public static TradeSession With(ulong friend)
        {
            return _open.Find(trade => trade.FriendId == friend);
        }

        public bool IsOpen { get { return IsResult || _open.Contains(this); } }

        /// <summary>Only to show a trade that was collected later. Not in the list of open trades.</summary>
        public readonly bool IsResult;

        public readonly ulong FriendId;
        /// <summary>Not kept, because Steam may only learn a stranger's name later.</summary>
        public string FriendName { get { return Invites.NameOf(FriendId); } }

        public readonly MagnumCargo MyCargo; // the real one
        public readonly MagnumCargo FriendCargo; // pictures of what they showed us, or made up
        public readonly TradeOffer<Item> MyOffer = new TradeOffer<Item>();
        public readonly TradeOffer<Item> TheirOffer = new TradeOffer<Item>();
        public readonly TradeRequests<Item> IAsked = new TradeRequests<Item>();
        public readonly TradeRequests<Item> TheyAsked = new TradeRequests<Item>();
        public readonly TradeDeal Deal;

        private readonly int _slot, _minutesPlayed; // of the save it belongs to
        private readonly TradeRoom _room; // whose rules count
        private readonly bool _isFriend; // or a stranger from a trade signal
        private readonly Dictionary<Item, int> _conditions = new Dictionary<Item, int>();
        private float _pretendActsAt;
        private bool _showsAll; // they can see our whole cargo, not just the items for trade
        private int _nextFriendItem;
        private int _version, _noticed;

        /// <summary>Goes up with every change, so the screen knows when to redraw.</summary>
        public int Version
        {
            get { return _version; }
            private set
            {
                _version = value;
                AnyVersion++;
            }
        }
        public string Message { get; private set; }

        /// <summary>Something happened that the player hasn't seen, because the screen was closed.</summary>
        public bool HasNews { get; private set; }

        /// <summary>The trade screen is open.</summary>
        public bool Viewing { get; private set; }

        private TradeSession(MagnumCargo cargo, ulong friend)
        {
            FriendId = friend;
            MyCargo = cargo;
            var metadata = UI.Resolve<SavedGameMetadata>();
            _slot = metadata.Slot;
            _minutesPlayed = (int)metadata.Played.TotalMinutes;
            _room = Invites.RoomOf(friend);
            _isFriend = PretendFriends.Has(friend) || SteamFriendList.IsFriend(friend);
            TheyAsked.Share(true); // they can always pick from our items for trade
            _showsAll = ShouldShowAll;
            if (!PretendFriends.Has(friend))
            {
                FriendCargo = new MagnumCargo();
                SetFriendTabs(1);
                ConnectToFriend();
                Deal = Link.Deal;
                Say("Waiting for " + FriendName + " to open the trade. You can already offer items.");
                return;
            }
            Deal = new TradeDeal();
            FriendCargo = CargoCopy.PretendFriend(cargo, Tradable(cargo));
            IAsked.Share(true);
            Say(TradeItems.All.Count == 0 ? NoItems
                : SwapsWithPretend ? "Test trade with " + FriendName + ". Items really change hands, and your game is saved."
                : "Practice trade with " + FriendName + ". Click items to offer them.");
            PickWanted();
        }

        private TradeSession(MagnumCargo cargo, Pickup made)
        {
            IsResult = Swapped = true;
            FriendId = made.Friend;
            MyCargo = cargo;
            FriendCargo = CargoCopy.OneTab(cargo);
            foreach (GivenStack given in made.Gave) AddPicture(MyOffer, given.Stack, given.Count);
            foreach (OfferedStack got in made.Got) AddPicture(TheirOffer, got.Stack, got.Offered);
            Deal = new TradeDeal();
            Deal.ChangeMine(false);
            Deal.AcceptMine();
            Deal.AcceptTheirs(Deal.MyRevision, Deal.TheirRevision);
            Deal.Finish();
            Say(PretendFriends.Has(made.Friend) ? (Pickups.LastProblem == null
                ? "Test trade complete, and your cargo is exactly right." : "Test trade went WRONG. " + Pickups.LastProblem) : "");
        }

        private static void AddPicture(TradeOffer<Item> offer, StackInfo stack, int count)
        {
            Item picture = StackCodec.Build(stack, count);
            if (picture != null) offer.Add(picture, count, count);
        }

        /// <summary>For the screen, after the player collected a trade that was made earlier.</summary>
        public static TradeSession ResultOf(MagnumCargo cargo, Pickup made)
        {
            return new TradeSession(cargo, made);
        }

        public static TradeSession Start(MagnumCargo cargo, ulong friend)
        {
            TradeSession before = With(friend); // the one we just finished
            if (before != null) before.Close();
            var trade = new TradeSession(cargo, friend);
            _open.Add(trade);
            AnyVersion++;
            return trade;
        }

        public void End()
        {
            if (IsResult || !IsOpen) return;
            Close();
            if (Link == null) return;
            Link.Abandon();
            TradeNetwork.SendEnded(FriendId, Link.TheirNumber);
        }

        public static void EndAll()
        {
            foreach (TradeSession trade in All) trade.End();
        }

        /// <summary>The screen notices and closes.</summary>
        private void Close()
        {
            _claims.Release(this);
            _open.Remove(this);
            AnyVersion++;
        }

        /// <summary>The trade is being made, so nothing can change now. Never for long.</summary>
        public bool Busy { get { return Deal.Locked; } }

        private bool CantChange()
        {
            if (Deal.Locked) Say("Finishing the trade with " + FriendName + "...");
            return Deal.Locked || Deal.Done;
        }

        /// <summary>True if this item is in an open offer, so nothing else should use it.</summary>
        public static bool IsReserved(Item item)
        {
            return item != null && _open.Exists(trade => !trade.Deal.Done && trade.MyOffer.CountOf(item) > 0);
        }

        /// <summary>True while a trade with this item is being finished. Then it can't be moved or taken out of trade.</summary>
        public static bool IsSwapping(Item item)
        {
            return item != null && _open.Exists(trade => trade.Deal.Locked && trade.MyOffer.CountOf(item) > 0);
        }

        /// <summary>The trade screen opened or closed. Our accept stays either way: it's for exactly these offers, and any change takes it back.</summary>
        public void SetViewing(bool viewing)
        {
            Viewing = viewing;
            if (viewing)
            {
                HasNews = false;
                return;
            }
            if (Deal.Locked) return;
            if (IsResult)
            {
                // Like closing any made trade, unless they already started the next one.
                if (With(FriendId) == null && !TradeNetwork.IsWaitingForUs(FriendId) && Invites.StateOf(FriendId) == InviteState.Ready)
                    Invites.Cancel(FriendId);
                return;
            }
            bool nothingYet = MyOffer.Empty && TheirOffer.Empty && IAsked.Count == 0 && TheyAsked.Count == 0;
            if (IsOpen && Deal.Done)
            {
                End();
                Invites.Forget(FriendId);
            }
            // With real friends it stays open, so they can keep looking at our items for trade.
            else if (IsOpen && nothingYet && Link == null) Close();
            _pretendActsAt = Time.unscaledTime + PretendActsAfterSeconds;
        }

        /// <summary>Call every frame, whether or not the trade screen is open.</summary>
        public void Tick()
        {
            Follow();
            // Most changes raise Version themselves. This catches the rest, like a swap that starts.
            int now = HashCode.Combine(Deal.IAccepted, Deal.TheyAccepted, Deal.Locked, Deal.Done, Deal.MyRevision, Deal.TheirRevision,
                Link != null && Link.Joined, HashCode.Combine(IAsked.Count, TheyAsked.Count));
            if (now == _noticed) return;
            _noticed = now;
            Version++;
        }

        private void Follow()
        {
            if (Deal.Done) return;
            if (Link != null) TickRemote();
            if (Deal.Done || Deal.Locked || !IsOpen) return;
            FollowSharingSetting();
            FollowCargoChanges();
            if (Link != null || Viewing || Deal.TheyAccepted || Time.unscaledTime < _pretendActsAt) return;
            if (!TradeKeeper.OnShip && !(SwapsWithPretend && Deal.IAccepted)) return; // on a mission it can only accept
            _pretendActsAt = Time.unscaledTime + PretendActsAfterSeconds;
            if (TheirOffer.Empty || IAsked.Count > 0) FriendChanges();
            else FriendAccepts();
        }

        // ---- Our side ----

        /// <summary>Offers the whole stack.</summary>
        public void Offer(Item item)
        {
            if (CantChange()) return;
            // Something they asked for from the rest of our cargo has to be put up for trade first.
            string problem = TradeItems.Add(item) ?? StackCodec.WhyNot(item, item.StackCount);
            if (problem != null) Say(problem);
            else if (MyOffer.CountOf(item) == item.StackCount) Say("You already offer that. To take it back, click it under You give.");
            else if (MyOffer.Add(item, item.StackCount, item.StackCount) == 0)
                Say("You can only offer " + TradeOffer<Item>.Limit + " stacks at a time.");
            else MyOfferChanged(TheyAsked.Remove(item)
                ? "You offered " + NameOf(item) + ", as asked."
                : "You offered " + NameOf(item) + ".");
        }

        public void TakeBack(Item item)
        {
            if (CantChange()) return;
            MyOffer.TakeBack(item, MyOffer.CountOf(item));
            MyOfferChanged("You took back " + NameOf(item) + ".");
        }

        /// <summary>
        /// The player took an item out of their items for trade. TradeItems makes sure this can't
        /// happen during the swap.
        /// </summary>
        public void NoLongerForTrade(Item item)
        {
            if (Deal.Done || MyOffer.CountOf(item) == 0) return;
            MyOffer.TakeBack(item, MyOffer.CountOf(item));
            MyOfferChanged(NameOf(item) + " is no longer for trade, so it's out of your offer.");
        }

        /// <summary>Another trade finished first and took these. That one must not be held up, so this follows.</summary>
        private void WentTo(string friend, List<Item> items)
        {
            if (Deal.Done || Deal.Locked) return; // while locked, PrepareSwap notices
            items = items.FindAll(item => MyOffer.CountOf(item) > 0);
            if (items.Count == 0) return;
            foreach (Item item in items) MyOffer.TakeBack(item, MyOffer.CountOf(item));
            string text = NameOf(items[0]) + (items.Count > 1 ? " and more" : "") + " went to " + friend + ", so your offer to " + FriendName + " changed.";
            MyOfferChanged(text);
            Tell(text);
        }

        /// <summary>
        /// The friend picked these from our items for trade. That puts them in our offer right away,
        /// because we said they're for trade. Like any change it takes back both accepts.
        /// </summary>
        private void TheyPicked(List<Item> items)
        {
            int added = 0;
            foreach (Item item in items) added += MyOffer.Add(item, item.StackCount, item.StackCount);
            if (added == 0) return;
            string text = FriendName + " picked " + NameOf(items[0]) + (items.Count > 1 ? " and more" : "") + " from your items.";
            MyOfferChanged(text);
            Tell(text);
        }

        /// <summary>
        /// Picks something of theirs. If it's for trade, their game puts it in their offer. From the
        /// rest of their cargo it's only a question.
        /// </summary>
        public void AskOrTakeBack(Item item)
        {
            if (CantChange()) return;
            if (IAsked.Remove(item)) Say("You no longer ask for " + NameOf(item) + ".");
            else if (TheirOffer.CountOf(item) == item.StackCount) Say(FriendName + " already offers all of that.");
            else if (IAsked.Ask(item)) Say(item.Storage == FriendCargo.ShipCargo[0]
                ? "You picked " + NameOf(item) + "."
                : "You asked for " + NameOf(item) + ". Your friend decides.");
            else Say("You can only ask for " + TradeRequests<Item>.Limit + " stacks at a time.");
            SendMyRequests();
            if (Link == null && IAsked.Contains(item)) FriendChanges();
        }

        /// <summary>The items the player marked in a trade signal, as far as they still have them for trade.</summary>
        public void PickWanted()
        {
            if (!IAsked.Shared || CantChange()) return; // later, when their items are here
            List<StackInfo> wanted = Invites.TakeWanted(FriendId);
            if (wanted == null) return;
            foreach (StackInfo stack in wanted)
            {
                List<Item> same = FriendCargo.ShipCargo[0].Items.FindAll(
                    item => item.Id == stack.Id && TheirOffer.CountOf(item) == 0 && !IAsked.Contains(item));
                Item pick = same.Find(item => item.StackCount == stack.Count) ?? same.Find(item => true);
                if (pick != null) AskOrTakeBack(pick);
            }
        }

        public void AcceptOrTakeBack()
        {
            if (CantChange()) return;
            string unfair;
            if (Link != null ? Link.TakeBack() : Deal.TakeBackMine()) Say("You took back your accept.");
            else if (Link != null && !Link.Joined) Say(FriendName + " hasn't opened the trade yet.");
            else if (_theirProblem != null) Say(_theirProblem);
            else if ((unfair = WhyUnfair()) != null) Say(unfair);
            else if (Link != null ? Link.Accept() : Deal.AcceptMine()) Say("You accepted. Waiting for " + FriendName + ".");
            else Say("There's nothing to trade yet.");
            FinishIfDone();
        }

        /// <summary>Never to strangers, whatever the setting.</summary>
        private bool ShouldShowAll { get { return _isFriend && Settings.ShowEntireCargo; } }

        /// <summary>The setting can change while a trade is open.</summary>
        private void FollowSharingSetting()
        {
            if (_showsAll == ShouldShowAll) return;
            _showsAll = ShouldShowAll;
            foreach (Item item in new List<Item>(TheyAsked.Items))
                if (!_showsAll) TheyAsked.Remove(item);
            Say(FriendName + (_showsAll ? " can now see your entire cargo." : " can now only see your items for trade."));
            ShowMyCargoAgain();
        }

        private void MyOfferChanged(string change)
        {
            bool hadAccept = Deal.IAccepted || Deal.TheyAccepted;
            Deal.ChangeMine(MyOffer.Empty);
            _conditions.Clear();
            foreach (Item item in MyOffer.Items) _conditions[item] = ConditionOf(item, false);
            SendMyOffer();
            Say(hadAccept ? change + " Both must accept again." : change);
        }

        /// <summary>The cargo is live, so the items we offered can change. Then the offer must too.</summary>
        private void FollowCargoChanges()
        {
            // Sorting can join a stack our friend asked for to another. Point to that one instead.
            foreach (Item item in new List<Item>(TheyAsked.Items))
            {
                if (IsIn(MyCargo, item)) continue;
                TheyAsked.Replace(item, Tradable(MyCargo).Find(other => other.Id == item.Id));
                Version++;
            }

            if (!CargoChanged()) return;
            MyOfferChanged("Your cargo changed, so your offer did too.");
            Tell("An item you offered was used or changed. Check your trade.");
        }

        /// <summary>Makes our offer match the cargo. True if that changed it.</summary>
        private bool CargoChanged()
        {
            bool changed = MyOffer.Match(TradableCount, item => new Item[0]);
            foreach (Item item in MyOffer.Items)
            {
                int before;
                changed |= !_conditions.TryGetValue(item, out before) || before != ConditionOf(item, false);
            }
            return changed;
        }

        /// <summary>How many of this stack can be traded: none if it left the cargo.</summary>
        private int TradableCount(Item item)
        {
            return IsIn(MyCargo, item) && IsTradable(item) ? item.StackCount : 0;
        }

        /// <summary>An item being dragged around is briefly in no tab at all, but it's still ours.</summary>
        public static bool IsIn(MagnumCargo cargo, Item item)
        {
            ItemStorage tab = item.Storage; // sorting clears this on a stack it joined to another
            return item == UI.Drag.DraggableItem || IsTabOf(cargo, tab) && tab.Items.Contains(item);
        }

        public static bool IsTabOf(MagnumCargo cargo, ItemStorage storage)
        {
            return storage != null && (storage == cargo.FridgeStorage || cargo.ShipCargo.Contains(storage));
        }

        /// <summary>
        /// Changes when an item is damaged, repaired, loaded, unloaded or partly used. With age also each
        /// day it gets older, which is for pictures: that's no reason to take back anyone's accept.
        /// </summary>
        public static int ConditionOf(Item item, bool age = true)
        {
            var wear = item.Comp<BreakableItemComponent>();
            var weapon = item.Comp<WeaponComponent>();
            var uses = item.Comp<UsableItemComponent>();
            return HashCode.Combine(
                wear == null ? 0 : wear.CurrentPercent, wear == null ? 0 : wear.MaxPenaltyPercent,
                weapon == null ? 0 : weapon.CurrentAmmo, weapon == null || weapon.CurrentAmmoType == null ? "" : weapon.CurrentAmmoType.Id,
                uses == null ? 0 : uses.CurrentUsageValue, age ? DaysLeft(item) : 0);
        }

        private static int DaysLeft(Item item)
        {
            var expiry = item.Comp<ExpireComponent>();
            if (expiry == null || !expiry.IsStarted) return 0;
            return (int)(expiry.ExpireDate - (expiry.IsFrozen ? expiry.LastFreezeTickTime : UI.Resolve<SpaceTime>().Time)).TotalDays;
        }

        private static bool IsTradable(Item item)
        {
            return !item.Locked && !item.IsModifiedItem && !ItemInteractionSystem.IsQuestItem(item) && !Pickups.IsGiven(item);
        }

        private static List<Item> Tradable(MagnumCargo cargo)
        {
            var result = new List<Item>();
            foreach (ItemStorage tab in cargo.ShipCargo) result.AddRange(tab.Items);
            result.AddRange(cargo.FridgeStorage.Items);
            result.RemoveAll(item => !IsTradable(item));
            return result;
        }

        // ---- Fair trades ----

        /// <summary>Why "only fair trades" refuses this trade, by the room's rule or the player's own. Null if it doesn't.</summary>
        private string WhyUnfair()
        {
            if (!_room.MustBeFair(Settings.FairTradesOnly(_room.Access)) || MyOffer.Empty && TheirOffer.Empty) return null;
            foreach (TradeOffer<Item> offer in new[] { MyOffer, TheirOffer })
                foreach (Item item in offer.Items)
                    if (PriceOf(item) <= 0)
                        return "Only fair trades: the game has no price for " + NameOf(item) + ", so this can't be checked.";
            long mine = ValueOf(MyOffer), theirs = ValueOf(TheirOffer);
            return FairTrade.IsFair(mine, theirs)
                ? null
                : "Only fair trades: the values are " + FairTrade.GapPercent(mine, theirs) + "% apart. The limit is "
                    + FairTrade.LimitPercent + "%.";
        }

        /// <summary>The price in the player's own game, as its item tooltips show it. Ignores damage, as the game does.</summary>
        private static int PriceOf(Item item)
        {
            return Mathf.RoundToInt(UI.Resolve<ItemsPrices>().GetPrice(item.Id));
        }

        public static long ValueOf(TradeOffer<Item> offer)
        {
            long total = 0;
            foreach (Item item in offer.Items) total += (long)PriceOf(item) * offer.CountOf(item);
            return total;
        }

        // ---- The pretend friend ----

        /// <summary>What a pretend friend would have for trade, for the pretend trade signals.</summary>
        public static List<Item> PretendItems(MagnumCargo cargo)
        {
            return CargoCopy.PretendFriend(cargo, Tradable(cargo)).ShipCargo[0].Items;
        }

        public void FriendAccepts()
        {
            if (Deal.Done) return;
            if (Deal.AcceptTheirs(Deal.MyRevision, Deal.TheirRevision))
            {
                Say(FriendName + " accepted. Check the items.");
                Tell(FriendName + " accepted your trade.");
            }
            else Say("There's nothing to trade yet.");
            FinishIfDone();
        }

        /// <summary>Picks one of our items for trade.</summary>
        public void FriendAsks()
        {
            if (Deal.Done) return;
            List<Item> choices = TradeItems.All;
            choices.RemoveAll(other => MyOffer.CountOf(other) > 0);
            if (choices.Count == 0 || Deal.Locked)
            {
                Say(TradeItems.All.Count == 0 ? NoItems : FriendName + " has nothing more to pick.");
                return;
            }
            TheyPicked(new List<Item> { choices[UnityEngine.Random.Range(0, choices.Count)] });
        }

        /// <summary>
        /// The pretend friend offers what we asked for first, then its other items. Once it has
        /// offered a few and we want nothing more, it takes everything back.
        /// </summary>
        public void FriendChanges()
        {
            if (Deal.Done) return;
            List<Item> choices = Tradable(FriendCargo);
            choices.RemoveAll(other => TheirOffer.CountOf(other) > 0);
            string change;
            if (IAsked.Count > 0)
            {
                Item item = IAsked.Items[0];
                IAsked.Remove(item);
                TheirOffer.Add(item, item.StackCount, item.StackCount);
                change = FriendName + " offered " + NameOf(item) + ", as you asked.";
            }
            else if (choices.Count > 0 && TheirOffer.Items.Count < MaxFriendStacks)
            {
                Item item = choices[_nextFriendItem++ % choices.Count];
                TheirOffer.Add(item, item.StackCount, item.StackCount);
                change = FriendName + " offered " + NameOf(item) + ".";
            }
            else if (!TheirOffer.Empty)
            {
                TheirOffer.Clear();
                change = FriendName + " took back their offer.";
            }
            else
            {
                Say("The pretend friend needs items in your cargo to copy.");
                return;
            }
            bool hadAccept = Deal.IAccepted || Deal.TheyAccepted;
            Deal.ChangeTheirs(TheirOffer.Empty);
            Say(hadAccept ? change + " Both must accept again." : change);
            Tell(change);
        }

        // ---- Both ----

        private void FinishIfDone()
        {
            if (Link != null || !Deal.Agreed || Deal.Done) return; // with a real friend, both games finish it together
            if (SwapsWithPretend)
            {
                SwapWithPretendFriend();
                return;
            }
            Deal.Finish();
            IAsked.Share(false); // forgets the requests
            TheyAsked.Share(false);
            Say("Practice trade complete. No items changed hands.");
        }

        private static string NameOf(Item item)
        {
            return Localization.Get("item." + item.Id + ".name");
        }

        public void Say(string text)
        {
            Message = text;
            Version++;
        }

        /// <summary>If the trade screen is closed, lights up the Trade button and shows the game's own pop-up.</summary>
        private void Tell(string text)
        {
            if (Viewing) return;
            HasNews = true;
            PopUp(text);
        }

        /// <summary>The game's own pop-up. Not during missions, where it would get in the way. The button waits on the ship.</summary>
        public static void PopUp(string text)
        {
            if (SingletonMonoBehaviour<DungeonGameMode>.Instance == null) UI.Staff.NotificationPanel.AddNotification(text);
        }
    }
}
