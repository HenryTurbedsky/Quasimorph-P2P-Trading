using System;
using System.Collections.Generic;
using System.Linq;

namespace QuasiTrade.Tests
{
    /// <summary>Several trades with the same items, and trade signals.</summary>
    internal static partial class Program
    {
        private static void ClaimsAreExclusive()
        {
            var claims = new ItemClaims<string>();
            object a = new object(), b = new object();
            Check(claims.TryClaim(a, new[] { "rifle", "ammo" }, out _), "first claim refused");
            Check(!claims.TryClaim(b, new[] { "food", "rifle" }, out string taken) && taken == "rifle", "claimed twice");
            Check(claims.TryClaim(a, new[] { "rifle", "ammo" }, out _), "a trade can't check its own items again");
            claims.Release(a);
            Check(claims.TryClaim(b, new[] { "food", "rifle" }, out _), "still held after the release");
            Check(claims.OwnerOf("rifle") == b && claims.OwnerOf("ammo") == null, "wrong owner");
        }

        private static void RefusedClaimKeepsNothing()
        {
            var claims = new ItemClaims<string>();
            object a = new object(), b = new object(), c = new object();
            claims.TryClaim(a, new[] { "rifle" }, out _);
            claims.TryClaim(b, new[] { "food", "rifle" }, out _);
            Check(claims.TryClaim(c, new[] { "food" }, out _), "a refused trade kept an item");
        }

        /// <summary>One player with the same rifle in a trade with each of two others.</summary>
        private sealed class TwoTrades
        {
            public readonly HashSet<string> Cargo = new HashSet<string> { "rifle" };
            public readonly ItemClaims<string> Claims = new ItemClaims<string>();
            public readonly TradeWorld[] Worlds = { new TradeWorld(), new TradeWorld() };

            /// <param name="asHost">Whether our player decides in that trade. Both roles must be safe.</param>
            public TwoTrades(bool firstAsHost, bool secondAsHost)
            {
                for (int i = 0; i < 2; i++)
                {
                    TradeWorld world = Worlds[i];
                    Side us = i == 0 ? Us(firstAsHost, 0) : Us(secondAsHost, 1), them = us.Other;
                    world.Joined();
                    us.Offer("rifle");
                    them.Offer("coin");
                    world.Run(1);
                    us.Check = () => !Cargo.Contains("rifle") ? "gone" : Claims.TryClaim(us, new[] { "rifle" }, out _) ? null : "taken";
                    us.OnSwap = () =>
                    {
                        Program.Check(Cargo.Remove("rifle"), "swapped an item that was gone");
                        Claims.Release(us);
                    };
                    us.OnCalledOff = () => Claims.Release(us);
                    world.BothAccept();
                }
            }

            public Side Us(bool host, int i) => host ? Worlds[i].Host : Worlds[i].Guest;
        }

        private static void SameItemInTwoTrades()
        {
            foreach (bool first in new[] { true, false })
                foreach (bool second in new[] { true, false })
                {
                    var both = new TwoTrades(first, second);
                    for (int i = 0; i < 40; i++)
                        foreach (TradeWorld world in both.Worlds) world.Run(0.25);
                    int[] swaps = both.Worlds.Select(w => w.Host.Swaps + w.Guest.Swaps).ToArray();
                    Check(swaps.OrderBy(n => n).SequenceEqual(new[] { 0, 2 }), "swaps: " + string.Join(" and ", swaps));
                }
        }

        private static void SameItemAnyTiming()
        {
            var random = new Random(7);
            for (int round = 0; round < 400; round++)
            {
                var both = new TwoTrades(random.Next(2) == 0, random.Next(2) == 0);
                foreach (TradeWorld world in both.Worlds) world.Lose = type => random.Next(4) == 0;
                for (int i = 0; i < 200; i++)
                {
                    both.Worlds[random.Next(2)].Run(0.25);
                    if (random.Next(20) == 0) foreach (TradeWorld world in both.Worlds) world.Host.Dragging = world.Guest.Dragging = random.Next(2) == 0;
                }
                foreach (TradeWorld world in both.Worlds)
                {
                    world.Lose = type => false;
                    world.Host.Dragging = world.Guest.Dragging = false;
                }
                for (int i = 0; i < 200; i++)
                    foreach (TradeWorld world in both.Worlds) world.Run(0.25);
                foreach (TradeWorld world in both.Worlds)
                    Check(world.Host.Swaps == world.Guest.Swaps, "only one side swapped, round " + round);
                Check(both.Worlds.Sum(w => w.Host.Swaps) <= 1, "swapped twice, round " + round);
            }
        }

        private static SignalInfo ASignal() => new SignalInfo
        {
            Frequency = "0417", Room = new TradeRoom(RoomAccess.Public, true), GameVersion = "1.1.625",
            Trading = { "item:Ammo", "faction:some_corp" }, LookingFor = { "item:Food" }, BroadcastBy = ulong.MaxValue, Faction = "some_corp"
        };

        private static SignalInfo Reread(Dictionary<string, string> data) => SignalInfo.Read(key => data.TryGetValue(key, out string v) ? v : "");

        private static void SignalRoundTrip()
        {
            SignalInfo read = Reread(ASignal().ToData());
            Check(read != null, "couldn't read it");
            Check(read.Frequency == "0417" && read.Room.Access == RoomAccess.Public && read.Room.FairTradesOnly, "wrong rules");
            Check(read.Trading.SequenceEqual(ASignal().Trading) && read.LookingFor.SequenceEqual(ASignal().LookingFor), "wrong labels");
            Check(read.BroadcastBy == ulong.MaxValue && read.Faction == "some_corp" && read.GameVersion == "1.1.625", "wrong maker");
            Check(Reread(new SignalInfo().ToData()) != null, "a signal without labels is fine too");
        }

        private static void SignalRejectsBadData()
        {
            var bad = new (string Key, string Value)[]
            {
                (SignalInfo.Tag, "2"), (SignalInfo.Tag, ""), ("frequency", "12"), ("frequency", "12a4"), ("frequency", "\u0661\u0662\u0663\u0664"),
                ("access", ""), ("access", "PUBLIC"), ("fair", ""), ("fair", "yes"), ("game", new string('1', 33)),
                ("trading", "a,b,c,d"), ("trading", "a,a"), ("trading", "a,,b"), ("trading", "<size=99>a"), ("looking", "buy my stuff"),
                ("looking", new string('a', 500)), ("by", ""), ("by", "-1"), ("by", " 5"), ("faction", "<b>"), ("faction", new string('a', 61))
            };
            foreach (var (key, value) in bad)
            {
                Dictionary<string, string> data = ASignal().ToData();
                data[key] = value;
                Check(Reread(data) == null, "accepted " + key + " = " + value);
            }
            Check(SignalInfo.Read(key => null) == null, "accepted nothing at all");
        }

        private static void FrequencyTyping()
        {
            var frequency = new SignalFrequency();
            Check(frequency.Shown == "____" && !frequency.Type('x') && !frequency.Type('\b'), "typed a letter");
            foreach (char c in "044") frequency.Type(c);
            Check(frequency.Shown == "044_" && !frequency.Complete, "wrong so far: " + frequency.Shown);
            frequency.Type('\b');
            frequency.Type('1');
            frequency.Type('7');
            Check(frequency.Complete && frequency.Typed == "0417", "wrong: " + frequency.Typed);
            frequency.Type('9');
            Check(frequency.Shown == "9___", "a fifth digit should start again");
            frequency.Set("12345");
            Check(frequency.Typed == "", "took five digits");
        }

        private static void LabelClicks()
        {
            var labels = new SignalLabels();
            labels.Click("a");
            Check(labels.Trading.Contains("a"), "first click is trading");
            labels.Click("a");
            Check(!labels.Trading.Contains("a") && labels.LookingFor.Contains("a"), "second click is looking for");
            labels.Click("a");
            Check(labels.Trading.Count + labels.LookingFor.Count == 0, "third click is neither");
            foreach (string label in new[] { "a", "b", "c", "d", "e", "f" }) Check(labels.Click(label), "no room for " + label);
            Check(labels.Trading.Count == 3 && labels.LookingFor.Count == 3 && !labels.Click("g"), "more than three each");
            Check(labels.Click("a") && !labels.Trading.Contains("a") && labels.LookingFor.Count == 3, "can't take one out when full");
        }

        private static void ShownItems()
        {
            var stacks = Enumerable.Range(0, 45).Select(i => new StackInfo { Key = (uint)i, Id = "item" + i, Count = i + 1 }).ToList();
            List<StackInfo> read = TradeWire.ShownFromText(TradeWire.ShownToText(stacks));
            Check(read.Select(s => s.Id + s.Count).SequenceEqual(stacks.Take(TradeWire.MaxShown).Select(s => s.Id + s.Count)), "wrong items");
            Check(TradeWire.ShownFromText(TradeWire.ShownToText(new List<StackInfo>())).Count == 0, "items from nowhere");

            byte[] tooMany = TradeWire.Write(w =>
            {
                w.Write((byte)stacks.Count);
                foreach (StackInfo stack in stacks) TradeWire.WriteStack(w, stack);
            });
            foreach (string text in new[] { null, "", "not base64!", "AAAA", new string('A', 100000), Convert.ToBase64String(tooMany) })
                Check(TradeWire.ShownFromText(text).Count == 0, "accepted " + (text ?? "null"));

            // One huge item is left out, not the others.
            var huge = new StackInfo { Key = 9, Id = "huge", Parts = StackInfo.Part.Grenades };
            for (int i = 0; i < 100; i++) huge.Grenades.Add(new string('g', 80));
            read = TradeWire.ShownFromText(TradeWire.ShownToText(new List<StackInfo> { huge, stacks[0], stacks[1] }));
            Check(read.Select(s => s.Id).SequenceEqual(new[] { "item0", "item1" }), "a huge item pushed out the rest");

            // A full grid of well-equipped items. Steam refuses more than 8192 letters.
            var full = Enumerable.Range(0, 40).Select(i => FullStack((uint)i)).ToList();
            string longText = TradeWire.ShownToText(full);
            Check(longText.Length <= 8000 && TradeWire.ShownFromText(longText).Count == 40, "a full grid doesn't fit: " + longText.Length);
        }

        private static void StrangersAreLimited()
        {
            var limits = new StrangerLimits();
            int allowed = 0;
            for (int i = 0; i < 1000; i++) if (limits.AllowMessage(1, 0)) allowed++;
            Check(allowed == StrangerLimits.MessagesAtOnce, "allowed " + allowed);
            Check(limits.AllowMessage(2, 0), "someone else has to pay for it");
            Check(limits.AllowMessage(1, 1), "never allowed again");
            for (int i = 0; i < 3000; i++) Check(limits.AllowMessage(3, i * 0.2), "stopped a normal game");

            for (int i = 0; i < StrangerLimits.Invites; i++) Check(limits.AllowInvite(1, 5), "too strict");
            Check(!limits.AllowInvite(1, 6), "endless invites");
            Check(limits.AllowInvite(1, 6 + StrangerLimits.InviteSeconds), "never allowed to invite again");

            limits.Ignore(1);
            Check(limits.IsIgnored(1) && !limits.IsIgnored(2), "ignored the wrong one");
            limits.StopIgnoring(1);
            Check(!limits.IsIgnored(1), "still ignored");
        }
    }
}
