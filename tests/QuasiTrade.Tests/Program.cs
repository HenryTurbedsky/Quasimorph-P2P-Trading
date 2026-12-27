using System;
using System.Collections.Generic;
using System.Linq;

namespace QuasiTrade.Tests
{
    internal static partial class Program
    {
        private static int Main()
        {
            var tests = new (string Name, Action Run)[]
            {
                ("ignores junk", Junk),
                ("random bytes never crash the reader", RandomBytes),
                ("recognises a different mod version", OtherProtocol),
                ("trade needs both accepts", TradeNeedsBoth),
                ("changing an offer clears both accepts", ChangeClearsAccepts),
                ("ignores an accept for an old offer", StaleAccept),
                ("an empty trade can't be accepted, a gift can", EmptyTrade),
                ("a finished trade can't be changed", FinishedTrade),
                ("only shared cargo can be asked for", AskNeedsSharing),
                ("requests are limited and not repeated", AskLimits),
                ("a request follows a merged stack", AskFollowsMerge),
                ("can't offer more than the stack holds", OfferWithinStack),
                ("offers are limited", OfferLimit),
                ("an offer shrinks when its items are used", OfferShrinks),
                ("an offer follows stacks joined by sorting", OfferFollowsSorting),
                ("no cargo change can make an offer too big", OfferAlwaysCovered),
                ("rooms are private unless public ones are on", RoomsPrivateByDefault),
                ("only the right people fit in a room", RoomJoining),
                ("fair trades are at most 20% apart", FairTrades),
                ("a fair room locks every trade in it", FairRooms),
                ("the room list can show only fair rooms", RoomList),
                ("Steam names are safe to show", SafeNames),
                ("several friends can be invited at once", SeveralInvites),
                ("only an invited friend can accept", UninvitedAccept),
                ("invites run out, but a yes stays", InvitesRunOut),
                ("invites are limited and not repeated", InviteLimits),
                ("a friend can invite us", InvitedByFriend),
                ("items for trade have a limited number of places", SelectionFillsAndRefusesMore),
                ("wide items for trade stay on one row", SelectionKeepsWideItemsOnOneRow),
                ("items for trade can swap places", SelectionSwapsPlaces),
                ("moving items for trade never loses one", SelectionNeverLosesItems),
                ("an ongoing trade shows whose turn it is", TurnFollowsOffersAndAccepts),
                ("only one trade can claim an item", ClaimsAreExclusive),
                ("a refused claim keeps nothing", RefusedClaimKeepsNothing),
                ("two trades with the same item: only one swaps", SameItemInTwoTrades),
                ("no timing lets an item swap twice", SameItemAnyTiming),
                ("a signal survives the trip through Steam", SignalRoundTrip),
                ("a signal with anything wrong is left out", SignalRejectsBadData),
                ("a frequency is four digits", FrequencyTyping),
                ("labels go from trading to looking for to neither", LabelClicks),
                ("shown items survive the trip and stay few", ShownItems),
                ("strangers can't flood us", StrangersAreLimited),
                ("trade messages survive the trip", WireRoundTrip),
                ("bad trade messages are refused", WireRefusesBad),
                ("a cargo tab always fits in a message", BigCargoTab),
                ("two games swap once both accept", SwapWorks),
                ("offers made before the other joins arrive", JoinLate),
                ("a made trade waits in our file until collected", PickupSurvivesRestart),
                ("a collected trade is kept until the game saved it", PickupUntilSaved),
                ("hidden items come back where they were", HiddenItemsComeBack),
                ("a new game doesn't get an old trade", PickupStaysWithItsSave),
                ("shows items as soon as one side opens", OneSideStartsFirst),
                ("taking back an accept in time stops the swap", TakeBackInTime),
                ("a changed cargo stops the swap for both", CargoChangedStopsSwap),
                ("a lost answer is asked for again", LostCommit),
                ("late messages from an old trade do nothing", OldTradeIgnored),
                ("nothing moves while an item is dragged", DragDelaysSwap),
                ("closes a trade when the other game is gone", ClosesWhenGone),
                ("doesn't blame the other game for our own pause", StandingStillIsNotGone),
                ("closes a trade nobody can join", GoneBeforeJoining),
                ("nobody is left waiting if the connection dies mid-swap", GoneDuringSwap),
                ("closing the game after saying yes still trades", ClosingAfterYes),
                ("a player who is only slow isn't gone", SlowDragIsNotGone),
                ("quitting mid-swap calls it off", QuitDuringSwap),
                ("nobody gets stuck or trades twice when the connection dies (4000 times)", ConnectionFuzz),
                ("both swap the same, or neither, unless messages get lost", SwapFuzz),
            };

            int failed = 0;
            foreach (var test in tests)
            {
                try
                {
                    test.Run();
                    Console.WriteLine("ok    " + test.Name);
                }
                catch (Exception e)
                {
                    failed++;
                    Console.WriteLine("FAIL  " + test.Name + ": " + e.Message);
                }
            }
            Console.WriteLine((tests.Length - failed) + " of " + tests.Length + " passed");
            return failed == 0 ? 0 : 1;
        }

        private static void Check(bool condition, string what)
        {
            if (!condition) throw new Exception(what);
        }

        private static void Junk()
        {
            Check(!Message.TryParse(new byte[] { 1, 2, 3 }, out _), "accepted junk");
            Check(!Message.TryParse(null, out _), "accepted null");
            Check(!Message.TryParse(new byte[Message.MaxBytes + 1], out _), "accepted an oversized message");
            byte[] oldTest = new Message { Type = (MessageType)1 }.ToBytes();
            Check(!Message.TryParse(oldTest, out _), "accepted the connection test from 0.4.0");
        }

        private static void RandomBytes()
        {
            var random = new Random(1);
            byte[] valid = new Message { Type = MessageType.Invite, Id = 5, GameVersion = "1.1" }.ToBytes();
            Check(Message.TryParse(valid, out Message read) && read.Id == 5 && read.GameVersion == "1.1", "couldn't read a real message");
            for (int i = 0; i < 200000; i++)
            {
                var data = new byte[random.Next(0, 60)];
                random.NextBytes(data);
                // Half start like a real message, so the later fields get tested too.
                if (i % 2 == 0) Array.Copy(valid, data, Math.Min(data.Length, random.Next(6, valid.Length)));
                Message.TryParse(data, out _);
            }
        }

        private static void OtherProtocol()
        {
            byte[] newer = new Message { Protocol = Message.CurrentProtocol + 1, Type = MessageType.Invite, Id = 5 }.ToBytes();
            Check(Message.TryParse(newer, out Message read) && read.Protocol != Message.CurrentProtocol, "didn't see the other version");
            Check(read.Id == 0, "read more than the version");
        }

        private static TradeDeal DealWithOffers()
        {
            var deal = new TradeDeal();
            deal.ChangeMine(false);
            deal.ChangeTheirs(false);
            return deal;
        }

        private static bool TheyAcceptNow(TradeDeal deal)
        {
            return deal.AcceptTheirs(deal.MyRevision, deal.TheirRevision);
        }

        private static void TradeNeedsBoth()
        {
            var deal = DealWithOffers();
            Check(deal.AcceptMine() && !deal.Agreed, "done after one accept");
            Check(deal.TakeBackMine() && TheyAcceptNow(deal) && !deal.Agreed, "done after I took mine back");
            Check(deal.AcceptMine() && deal.Agreed && !deal.Done, "not done after both accepts");
        }

        private static void ChangeClearsAccepts()
        {
            var deal = DealWithOffers();
            deal.AcceptMine();
            deal.ChangeTheirs(false);
            Check(!deal.IAccepted, "my accept survived their change");
            TheyAcceptNow(deal);
            deal.ChangeMine(false);
            Check(!deal.TheyAccepted, "their accept survived my change");
        }

        private static void StaleAccept()
        {
            var deal = DealWithOffers();
            int mine = deal.MyRevision, theirs = deal.TheirRevision;
            deal.ChangeMine(false);
            Check(!deal.AcceptTheirs(mine, theirs) && !deal.TheyAccepted, "accepted my old offer");
            mine = deal.MyRevision;
            deal.ChangeTheirs(false);
            Check(!deal.AcceptTheirs(mine, theirs) && !deal.TheyAccepted, "accepted their old offer");
        }

        private static void EmptyTrade()
        {
            var deal = new TradeDeal();
            Check(!deal.AcceptMine() && !TheyAcceptNow(deal), "accepted an empty trade");
            deal.ChangeMine(false);
            Check(deal.AcceptMine() && TheyAcceptNow(deal) && deal.Agreed, "couldn't give a gift");
        }

        private static void FinishedTrade()
        {
            var deal = DealWithOffers();
            Check(!deal.Lock() && !deal.Finish(), "traded before both accepted");
            deal.AcceptMine();
            TheyAcceptNow(deal);
            Check(deal.Lock() && !deal.ChangeMine(true) && !deal.ChangeTheirs(true) && !deal.TakeBackMine() && !deal.TakeBackTheirs(),
                "changed during the swap");
            deal.CallOff();
            Check(!deal.IAccepted && !deal.TheyAccepted && deal.ChangeMine(false), "still locked after it was called off");
            deal.AcceptMine();
            TheyAcceptNow(deal);
            Check(deal.Finish() && !deal.Finish(), "finished twice");
            deal.CallOff();
            deal.ForgetTheirs();
            Check(!deal.ChangeMine(true) && !deal.ChangeTheirs(true) && !deal.TakeBackMine() && deal.Done,
                "a finished trade changed");
        }

        private static void AskNeedsSharing()
        {
            var requests = new TradeRequests<string>();
            Check(!requests.Ask("ammo") && requests.Count == 0, "asked for cargo that isn't shared");
            requests.Share(true);
            Check(requests.Ask("ammo") && requests.Contains("ammo"), "couldn't ask");
            requests.Share(false);
            Check(requests.Count == 0, "requests stayed after sharing stopped");
            requests.Share(true);
            Check(requests.Count == 0, "old requests came back");
        }

        private static void AskLimits()
        {
            var requests = new TradeRequests<string>();
            requests.Share(true);
            Check(requests.Ask("0") && !requests.Ask("0") && requests.Count == 1, "asked twice");
            for (int i = 1; i < 100; i++) requests.Ask(i.ToString());
            Check(requests.Full && requests.Count == TradeRequests<string>.Limit, "no limit");
            Check(requests.Remove("0") && !requests.Remove("0") && requests.Ask("new"), "couldn't swap a request");
        }

        private static void AskFollowsMerge()
        {
            var requests = new TradeRequests<string>();
            requests.Share(true);
            requests.Ask("a");
            requests.Ask("b");
            requests.Replace("a", "c");
            Check(requests.Contains("c") && !requests.Contains("a"), "didn't follow the stack");
            requests.Replace("b", "c");
            Check(requests.Count == 1, "the same stack is listed twice");
            requests.Replace("c", null);
            Check(requests.Count == 0, "kept a stack that's gone");
        }

        private static bool Match(TradeOffer<string> offer, Dictionary<string, int> cargo, params string[] sameKind)
        {
            return offer.Match(item => cargo.TryGetValue(item, out int count) ? count : 0, item => sameKind);
        }

        private static void OfferWithinStack()
        {
            var offer = new TradeOffer<string>();
            Check(offer.Add("ammo", 30, 40) == 30 && offer.Add("ammo", 30, 40) == 10, "wrong amount added");
            Check(offer.Add("ammo", 1, 40) == 0 && offer.CountOf("ammo") == 40, "offered more than there is");
            Check(offer.Items.Count == 1, "listed the same stack twice");
            offer.TakeBack("ammo", 15);
            Check(offer.CountOf("ammo") == 25, "took back the wrong amount");
            offer.TakeBack("ammo", 99);
            Check(offer.Empty && offer.CountOf("ammo") == 0, "didn't take back everything");
        }

        private static void OfferLimit()
        {
            var offer = new TradeOffer<string>();
            for (int i = 0; i < 100; i++) offer.Add(i.ToString(), 1, 5);
            Check(offer.Full && offer.Items.Count == TradeOffer<string>.Limit, "no limit");
            Check(offer.Add("0", 1, 5) == 1, "couldn't add to a stack that's already offered");
        }

        private static void OfferShrinks()
        {
            var offer = new TradeOffer<string>();
            offer.Add("ammo", 30, 40);
            offer.Add("rifle", 1, 1);
            var cargo = new Dictionary<string, int> { ["ammo"] = 40, ["rifle"] = 1 };
            Check(!Match(offer, cargo), "changed for no reason");
            cargo["ammo"] = 30;
            Check(!Match(offer, cargo), "changed while there was still enough");
            cargo["ammo"] = 12;
            Check(Match(offer, cargo) && offer.CountOf("ammo") == 12, "offers ammo that was used");
            cargo.Remove("rifle");
            Check(Match(offer, cargo) && offer.CountOf("rifle") == 0 && offer.Items.Count == 1, "offers a missing rifle");
        }

        private static void OfferFollowsSorting()
        {
            // 30 of "a" are offered. Sorting fills "b" from it, and "a" keeps only 10.
            var offer = new TradeOffer<string>();
            offer.Add("a", 30, 40);
            offer.Add("b", 65, 70);
            var cargo = new Dictionary<string, int> { ["a"] = 10, ["b"] = 100 };
            Check(Match(offer, cargo, "a", "b"), "didn't notice");
            Check(offer.CountOf("a") == 10 && offer.CountOf("b") == 85, "offers a different amount after sorting");
            Check(!Match(offer, cargo, "a", "b"), "didn't settle");
        }

        private static void OfferAlwaysCovered()
        {
            var random = new Random(1);
            string[] stacks = { "a", "b", "c", "d" };
            for (int run = 0; run < 2000; run++)
            {
                var offer = new TradeOffer<string>();
                var cargo = stacks.ToDictionary(s => s, s => random.Next(1, 50));
                foreach (string s in stacks) offer.Add(s, random.Next(0, 60), cargo[s]);
                int before = stacks.Sum(offer.CountOf);
                foreach (string s in stacks) cargo[s] = random.Next(0, 50);
                Match(offer, cargo, stacks);
                Check(stacks.All(s => offer.CountOf(s) <= cargo[s]), "offers more than there is");
                Check(stacks.Sum(offer.CountOf) == Math.Min(before, cargo.Values.Sum()), "lost or gained items");
                Check(offer.Items.All(s => offer.CountOf(s) > 0), "kept an empty entry");
            }
        }

        private static void RoomsPrivateByDefault()
        {
            Check(default(RoomAccess) == RoomAccess.Private, "an unset room is public");
        }

        private static void RoomJoining()
        {
            Check(RoomRules.CanJoin(RoomAccess.Private, true, 1, false) == JoinAnswer.Yes, "an invite didn't work");
            Check(RoomRules.CanJoin(RoomAccess.Private, false, 1, true) == JoinAnswer.NotInvited, "joined without an invite");
            Check(RoomRules.CanJoin((RoomAccess)99, false, 1, true) == JoinAnswer.NotInvited, "an unknown kind of room was open");
            Check(RoomRules.CanJoin(RoomAccess.Private, true, RoomRules.PrivatePlaces, false) == JoinAnswer.Full, "too many in a private room");
            Check(RoomRules.CanJoin(RoomAccess.Public, false, 1, true) == JoinAnswer.Yes, "couldn't join a public room");
            Check(RoomRules.CanJoin(RoomAccess.Public, true, 1, false) == JoinAnswer.PublicRoomsOff, "joined a public room while they're off");
            Check(RoomRules.CanJoin(RoomAccess.Public, false, RoomRules.PublicPlaces, true) == JoinAnswer.Full, "too many in a public room");
        }

        private static void FairTrades()
        {
            Check(FairTrade.IsFair(100, 100) && FairTrade.IsFair(100, 80) && FairTrade.IsFair(80, 100), "refused a fair trade");
            Check(!FairTrade.IsFair(1000, 790) && !FairTrade.IsFair(790, 1000), "allowed more than 20%");
            Check(!FairTrade.IsFair(10000, 7999) && FairTrade.GapPercent(10000, 7999) == 21, "rounded an unfair trade down");
            Check(FairTrade.IsFair(1, 30) && FairTrade.IsFair(30, 1) && FairTrade.IsFair(100, 71), "refused a small difference");
            Check(!FairTrade.IsFair(1, 31) && !FairTrade.IsFair(100, 70) && !FairTrade.IsFair(70, 100), "30 isn't a small difference");
            Check(!FairTrade.IsFair(0, 5) && !FairTrade.IsFair(5, 0) && FairTrade.GapPercent(5, 0) == 100, "a gift counts as fair");
            Check(FairTrade.GapPercent(long.MaxValue, long.MaxValue) == 0 && !FairTrade.IsFair(long.MaxValue, 1), "huge values broke it");
        }

        private static void FairRooms()
        {
            var fair = new TradeRoom(RoomAccess.Public, true);
            var open = new TradeRoom(RoomAccess.Public, false);
            Check(fair.MustBeFair(false) && fair.MustBeFair(true), "someone got around the room's rule");
            Check(open.MustBeFair(true), "an open room switched off the player's own rule");
            Check(!open.MustBeFair(false), "refused trades nobody asked to limit");
            Check(fair.TradeRule != open.TradeRule, "the list shows both the same");
        }

        private static void RoomList()
        {
            var fair = new TradeRoom(RoomAccess.Public, true);
            var open = new TradeRoom(RoomAccess.Public, false);
            var hidden = new TradeRoom(RoomAccess.Private, true);
            Check(fair.ShowInList(true) && !open.ShowInList(true), "the filter doesn't work");
            Check(fair.ShowInList(false) && open.ShowInList(false), "hid rooms without the filter");
            Check(!hidden.ShowInList(true) && !hidden.ShowInList(false), "listed a private room");
        }

        private static void SeveralInvites()
        {
            var invites = new InviteList();
            Check(invites.Send(1, 0) && invites.Send(2, 0) && invites.Send(3, 0), "all three are invited");
            Check(invites.Accept(3, 5) && invites.Accept(1, 9), "two can accept");
            Check(invites.StateOf(1) == InviteState.Ready && invites.StateOf(3) == InviteState.Ready, "both are ready");
            Check(invites.StateOf(2) == InviteState.Waiting, "the other is still waiting");
            Check(invites.Remove(1) && invites.StateOf(1) == InviteState.None, "one is done");
            Check(invites.StateOf(3) == InviteState.Ready, "the next one is still ready");
        }

        private static void UninvitedAccept()
        {
            var invites = new InviteList();
            Check(!invites.Accept(1, 0), "never invited");
            invites.Send(1, 0);
            invites.Remove(1);
            Check(!invites.Accept(1, 1) && invites.StateOf(1) == InviteState.None, "invite was cancelled");
            invites.Send(1, 2);
            Check(invites.Accept(1, 3) && !invites.Accept(1, 4), "a second yes changes nothing");
        }

        private static void InvitesRunOut()
        {
            const double end = InviteList.LastsSeconds;
            var invites = new InviteList();
            invites.Send(1, 0);
            invites.Send(2, 0);
            invites.Send(3, 100);
            invites.Accept(2, 50);
            Check(invites.RemoveExpired(end - 1).Count == 0, "not yet");
            Check(!invites.Accept(1, end), "too late to accept");
            List<ulong> expired = invites.RemoveExpired(end);
            Check(expired.Count == 1 && expired[0] == 1, "only the old unanswered one ran out");
            Check(invites.StateOf(2) == InviteState.Ready && invites.StateOf(3) == InviteState.Waiting, "the others stay");
            Check(invites.Send(1, end) && invites.SecondsLeft(1, end) == end, "can be invited again");
        }

        private static void InviteLimits()
        {
            var invites = new InviteList();
            for (ulong friend = 1; friend <= InviteList.Limit; friend++) Check(invites.Send(friend, 0), "there's room");
            Check(!invites.Send(99, 0) && invites.StateOf(99) == InviteState.None, "the list is full");
            Check(!invites.Send(1, 60) && invites.SecondsLeft(1, 60) == InviteList.LastsSeconds - 60, "asking twice doesn't restart the time");
            invites.Remove(1);
            Check(invites.Send(99, 0), "room again");
        }

        private static void SafeNames()
        {
            Check(PlayerName.Clean("Bob") == "Bob", "changed a normal name");
            Check(PlayerName.Clean("<size=900>Bob</size>") == "(size=900)Bob(/size)", "kept formatting");
            Check(PlayerName.Clean("a\nb\t\0c") == "abc", "kept control characters");
            foreach (string empty in new[] { null, "", "  ", "\n" })
                Check(PlayerName.Clean(empty) == "Unnamed player", "showed an empty name");
            Check(PlayerName.Clean(new string('x', 500)) == new string('x', PlayerName.MaxLength) + "...", "too long");
            string cut = PlayerName.Clean(new string('x', PlayerName.MaxLength - 1) + "\U0001F600 more");
            Check(cut == new string('x', PlayerName.MaxLength - 1) + "...", "cut an emoji in half");
        }
    }
}
