using System;
using System.Collections.Generic;
using MGSC;
using UnityEngine;
using Item = MGSC.BasePickupItem;

namespace QuasiTrade
{
    /// <summary>
    /// The trade that's open now, with a friend or a pretend friend. It lives apart from the trade
    /// screen, so the player can close the screen, play on and come back. It isn't saved: it ends
    /// when the game closes or loads another save, and offered items never leave the cargo before the swap.
    /// Nothing in this file may move an item. Only RemoteTrade.Swap does, after both games agreed.
    /// </summary>
    internal sealed partial class TradeSession
    {
        private const int MaxFriendStacks = 3;
        private const float PretendActsAfterSeconds = 20;

        public static TradeSession Current { get; private set; }

        public readonly ulong FriendId;
        public readonly string FriendName;

        public readonly MagnumCargo MyCargo; // the real one
        public readonly MagnumCargo FriendCargo; // pictures of what they showed us, or made up
        public readonly TradeOffer<Item> MyOffer = new TradeOffer<Item>();
        public readonly TradeOffer<Item> TheirOffer = new TradeOffer<Item>();
        public readonly TradeRequests<Item> IAsked = new TradeRequests<Item>();
        public readonly TradeRequests<Item> TheyAsked = new TradeRequests<Item>();
        public readonly TradeDeal Deal;

        private readonly TradeRoom _room = new TradeRoom(RoomAccess.Private, false); // a trade between friends counts as one
        private readonly Dictionary<Item, int> _conditions = new Dictionary<Item, int>();
        private float _pretendActsAt;
        private int _nextFriendItem;

        /// <summary>Goes up with every change, so the screen knows when to redraw.</summary>
        public int Version { get; private set; }
        public string Message { get; private set; }

        /// <summary>Something happened that the player hasn't seen, because the screen was closed.</summary>
        public bool HasNews { get; private set; }

        /// <summary>The trade screen is open.</summary>
        public bool Viewing { get; private set; }

        private TradeSession(MagnumCargo cargo, ulong friend)
        {
            FriendId = friend;
            FriendName = Invites.NameOf(friend);
            MyCargo = cargo;
            TheyAsked.Share(Settings.ShareCargo);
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
            FriendCargo = CargoCopy.PretendFriend(cargo);
            IAsked.Share(true); // the pretend friend always shares
            Say("Practice trade with " + FriendName + ". Drag items to You give, or Ctrl+click them.");
        }

        public static TradeSession Start(MagnumCargo cargo, ulong friend)
        {
            return Current = new TradeSession(cargo, friend);
        }

        public static void End()
        {
            TradeSession trade = Current;
            Current = null;
            if (trade != null && trade.Link != null) TradeNetwork.SendEnded(trade.FriendId, trade.Link.TheirNumber);
        }

        /// <summary>
        /// The items are being swapped, so nothing can change now. After a minute without an answer
        /// the player may still end the trade.
        /// </summary>
        public bool Busy { get { return Deal.Locked && (Link == null || !Link.StuckInDoubt); } }

        private bool CantChange()
        {
            if (Deal.Locked) Say("Finishing the trade with " + FriendName + "...");
            return Deal.Locked || Deal.Done;
        }

        /// <summary>True if this item is promised to a friend, so nothing else should use it.</summary>
        public static bool IsReserved(Item item)
        {
            return item != null && Current != null && !Current.Deal.Done && Current.MyOffer.CountOf(item) > 0;
        }

        /// <summary>The trade screen opened. Closing it takes back our accept, so a trade never finishes unseen.</summary>
        public void SetViewing(bool viewing)
        {
            Viewing = viewing;
            if (viewing)
            {
                HasNews = false;
                return;
            }
            if (Deal.Locked) return; // too late to take anything back
            bool nothingYet = MyOffer.Empty && TheirOffer.Empty && IAsked.Count == 0 && TheyAsked.Count == 0;
            // With nothing on the table there's no trade to keep, but the friend stays ready.
            if (Current == this && Deal.Done)
            {
                End();
                Invites.Forget(FriendId);
            }
            else if (Current == this && nothingYet)
            {
                Current = null;
                if (Link != null) Link.Leave();
            }
            if (Link != null ? Link.TakeBack() : Deal.TakeBackMine()) Say("You left, so your accept was taken back. Your offer stayed.");
            _pretendActsAt = Time.unscaledTime + PretendActsAfterSeconds;
        }

        /// <summary>Call every frame, whether or not the trade screen is open.</summary>
        public void Tick()
        {
            if (Deal.Done) return;
            if (Link != null) TickRemote();
            if (Deal.Done || Deal.Locked || Current != this) return;
            FollowSharingSetting();
            FollowCargoChanges();
            if (Link != null || Viewing || Deal.TheyAccepted || Time.unscaledTime < _pretendActsAt) return;
            _pretendActsAt = Time.unscaledTime + PretendActsAfterSeconds;
            if (TheirOffer.Empty || IAsked.Count > 0) FriendChanges();
            else FriendAccepts();
        }

        // ---- Our side ----

        /// <summary>Would Offer add this item?</summary>
        public bool CanOffer(Item item)
        {
            int offered = MyOffer.CountOf(item);
            return !Deal.Done && !Deal.Locked && !item.Locked && !ItemInteractionSystem.IsQuestItem(item)
                && offered < item.StackCount && (offered > 0 || !MyOffer.Full);
        }

        /// <summary>Offers the whole stack.</summary>
        public void Offer(Item item)
        {
            if (CantChange()) return;
            string problem = Link == null ? null : StackCodec.WhyNot(item, item.StackCount);
            if (problem != null) Say(problem);
            else if (ItemInteractionSystem.IsQuestItem(item)) Say("Quest items can't be traded.");
            else if (item.Locked) Say("That item is locked.");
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

        public void AskOrTakeBack(Item item)
        {
            if (CantChange()) return;
            if (IAsked.Remove(item)) Say("You no longer ask for " + NameOf(item) + ".");
            else if (TheirOffer.CountOf(item) == item.StackCount) Say(FriendName + " already offers all of that.");
            else if (IAsked.Ask(item)) Say("You asked for " + NameOf(item) + ". Your friend decides.");
            else Say("You can only ask for " + TradeRequests<Item>.Limit + " stacks at a time.");
            SendMyRequests();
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

        /// <summary>The setting can change while a trade is open.</summary>
        private void FollowSharingSetting()
        {
            if (TheyAsked.Shared == Settings.ShareCargo) return;
            TheyAsked.Share(Settings.ShareCargo);
            Say(TheyAsked.Shared
                ? FriendName + " can now see your cargo and ask for items."
                : FriendName + " can no longer see your cargo.");
            ShowOrHideMyCargo();
        }

        private void MyOfferChanged(string change)
        {
            bool hadAccept = Deal.IAccepted || Deal.TheyAccepted;
            Deal.ChangeMine(MyOffer.Empty);
            _conditions.Clear();
            foreach (Item item in MyOffer.Items) _conditions[item] = ConditionOf(item);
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
            bool changed = MyOffer.Match(TradableCount, SameKind);
            foreach (Item item in MyOffer.Items)
            {
                int before;
                changed |= !_conditions.TryGetValue(item, out before) || before != ConditionOf(item);
            }
            return changed;
        }

        /// <summary>How many of this stack can be traded: none if it left the cargo.</summary>
        private int TradableCount(Item item)
        {
            return IsIn(MyCargo, item) && IsTradable(item) ? item.StackCount : 0;
        }

        /// <summary>An item being dragged around is briefly in no tab at all, but it's still ours.</summary>
        private static bool IsIn(MagnumCargo cargo, Item item)
        {
            ItemStorage tab = item.Storage; // sorting clears this on a stack it joined to another
            return item == UI.Drag.DraggableItem || IsTabOf(cargo, tab) && tab.Items.Contains(item);
        }

        public static bool IsTabOf(MagnumCargo cargo, ItemStorage storage)
        {
            return storage != null && (storage == cargo.FridgeStorage || cargo.ShipCargo.Contains(storage));
        }

        /// <summary>Changes when an item is damaged, repaired, loaded, unloaded or partly used, and each day it gets older.</summary>
        private static int ConditionOf(Item item)
        {
            var wear = item.Comp<BreakableItemComponent>();
            var weapon = item.Comp<WeaponComponent>();
            var uses = item.Comp<UsableItemComponent>();
            return HashCode.Combine(
                wear == null ? 0 : wear.CurrentPercent, wear == null ? 0 : wear.MaxPenaltyPercent,
                weapon == null ? 0 : weapon.CurrentAmmo, weapon == null || weapon.CurrentAmmoType == null ? "" : weapon.CurrentAmmoType.Id,
                uses == null ? 0 : uses.CurrentUsageValue, DaysLeft(item));
        }

        private static int DaysLeft(Item item)
        {
            var expiry = item.Comp<ExpireComponent>();
            if (expiry == null || !expiry.IsStarted) return 0;
            return (int)(expiry.ExpireDate - (expiry.IsFrozen ? expiry.LastFreezeTickTime : UI.Resolve<SpaceTime>().Time)).TotalDays;
        }

        /// <summary>Only for things that stack. Another rifle isn't as good: it may be damaged.</summary>
        private IEnumerable<Item> SameKind(Item item)
        {
            return item.IsStackable
                ? Tradable(MyCargo).FindAll(other => other.IsStackable && other.Id == item.Id)
                : new List<Item>();
        }

        private static bool IsTradable(Item item)
        {
            return !item.Locked && !ItemInteractionSystem.IsQuestItem(item);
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

        public void FriendAsks()
        {
            if (Deal.Done) return;
            if (!TheyAsked.Shared)
            {
                Say(FriendName + " can't see your cargo. Turn on Share my cargo in the mod settings.");
                return;
            }
            List<Item> choices = Tradable(MyCargo);
            choices.RemoveAll(other => TheyAsked.Contains(other) || MyOffer.CountOf(other) == other.StackCount);
            if (choices.Count == 0 || TheyAsked.Full)
            {
                Say(FriendName + " has nothing more to ask for.");
                return;
            }
            Item item = choices[UnityEngine.Random.Range(0, choices.Count)];
            TheyAsked.Ask(item);
            Say(FriendName + " asks for " + NameOf(item) + " in " + TabNameOf(item) + ".");
        }

        private string TabNameOf(Item item)
        {
            return item.Storage == MyCargo.FridgeStorage
                ? "the fridge"
                : "tab " + (MyCargo.ShipCargo.IndexOf(item.Storage) + 1);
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
            if (Link != null || !Deal.Finish()) return; // with a real friend, both games finish it together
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
