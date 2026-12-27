using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace QuasiTrade.Tests
{
    internal static partial class Program
    {
        /// <summary>One player's game in a trade. Items are just names with counts.</summary>
        private sealed class Side : ITradeSide
        {
            private readonly TradeWorld _world;
            public readonly ulong Id;
            public readonly TradeLink Link;
            public readonly Queue<Action> Inbox = new Queue<Action>();
            public Side Other;

            public List<OfferedStack> Mine = new List<OfferedStack>(), Theirs = new List<OfferedStack>();
            public string Problem, Gave, Got, TradeId;
            public bool Dragging, Ended, Vanished, Off; // Off: the game closed or stands still
            public int Swaps, Joins, CalledOff;
            public Func<string> Check = () => null; // more reasons not to swap, for several trades at once
            public Action OnSwap = () => { }, OnCalledOff = () => { };

            public Side(TradeWorld world, ulong id, ulong other, ulong number)
            {
                _world = world;
                Id = id;
                Link = new TradeLink(id, other, number, () => world.Now, Send, this);
            }

            private void Send(MessageType type, ulong number, byte[] body)
            {
                _world.Sent.Add(type);
                byte[] data = new Message { Type = type, Id = number, Body = body ?? new byte[0] }.ToBytes();
                if (_world.Lose(type)) return;
                Other.Inbox.Enqueue(() =>
                {
                    Program.Check(Message.TryParse(data, out Message message), "couldn't read " + type);
                    if (!Other.Vanished) Other.Link.Receive(message);
                });
            }

            public void Offer(params string[] items)
            {
                var offer = items.Select((id, i) => new OfferedStack
                    { Stack = new StackInfo { Key = (uint)i, Id = id, Count = 5 }, Offered = 3 }).ToList();
                if (!Link.Deal.ChangeMine(offer.Count == 0)) return;
                Mine = offer;
                Link.SendOffer(offer);
            }

            private static string Text(List<OfferedStack> offer) => string.Join(",", offer.Select(o => o.Stack.Id + o.Offered));

            public void TheyJoined() => Joins++;
            public void TheyEnded() => Ended = true;
            public void TheyVanished() => Vanished = true;
            public void TheyOffered(List<OfferedStack> offer) => Theirs = offer;
            public void TheirAcceptChanged() { }
            public void TheyAskedFor(List<uint> keys) { }
            public void TheyShowed(int tab, int tabs, List<StackInfo> stacks) { }
            public void TheyHidCargo() { }
            public bool CanMoveItems => !Dragging;
            public string PrepareSwap() => Problem ?? Check();

            public void SwapCalledOff(string why)
            {
                CalledOff++;
                OnCalledOff();
            }

            public void Swap(string tradeId)
            {
                // Quitting while holding an item is fine: then the trade is collected later (Pickups).
                Program.Check(!Dragging || Link.Quiet, "moved items during a drag");
                Swaps++;
                OnSwap();
                Gave = Text(Mine);
                Got = Text(Theirs);
                TradeId = tradeId;
            }
        }

        private sealed class TradeWorld
        {
            public double Now;
            public readonly List<MessageType> Sent = new List<MessageType>();
            public Func<MessageType, bool> Lose = type => false;
            public readonly Side Host, Guest;

            public TradeWorld()
            {
                Host = new Side(this, 1, 2, 111);
                Guest = new Side(this, 2, 1, 222);
                Host.Other = Guest;
                Guest.Other = Host;
            }

            public void Run(double seconds)
            {
                for (double end = Now + seconds; Now < end; Now += 0.25)
                {
                    foreach (Side side in new[] { Host, Guest })
                    {
                        if (side.Off) continue;
                        if (!side.Vanished) side.Link.Tick();
                        for (int i = 0; side.Inbox.Count > 0; i++)
                        {
                            Check(i < 1000, "endless messages");
                            side.Inbox.Dequeue()();
                        }
                    }
                }
            }

            public TradeWorld Joined()
            {
                Host.Link.Open();
                Guest.Link.Open();
                Run(1);
                Check(Host.Link.Joined && Guest.Link.Joined, "not joined");
                return this;
            }

            public TradeWorld WithOffers()
            {
                Joined();
                Host.Offer("rifle");
                Guest.Offer("ammo", "food");
                Run(1);
                return this;
            }

            public void BothAccept()
            {
                Check(Host.Link.Accept() && Guest.Link.Accept(), "couldn't accept");
            }

            public void CheckSwapped()
            {
                Check(Host.Swaps == 1 && Guest.Swaps == 1, "swapped " + Host.Swaps + " and " + Guest.Swaps + " times");
                Check(Host.Gave == Guest.Got && Host.Got == Guest.Gave, "swapped different things");
                Check(Host.TradeId == Guest.TradeId, "different trade ids");
            }

            public void CheckNothingHappened()
            {
                Check(Host.Swaps == 0 && Guest.Swaps == 0, "swapped anyway");
                Check(!Host.Link.Deal.Locked && !Guest.Link.Deal.Locked, "still locked");
                Check(!Host.Link.Deal.Agreed && !Guest.Link.Deal.Agreed, "still accepted");
            }
        }

        private static void SwapWorks()
        {
            var world = new TradeWorld().WithOffers();
            Check(world.Host.Theirs.Count == 2 && world.Guest.Theirs.Count == 1, "offers didn't arrive");
            Check(world.Host.Link.Accept(), "couldn't accept");
            world.Run(30);
            Check(world.Host.Swaps == 0 && world.Guest.Link.Deal.TheyAccepted, "one accept was enough, or didn't arrive");
            Check(world.Guest.Link.Accept(), "couldn't accept");
            world.Run(2);
            world.CheckSwapped();
            Check(world.Host.Got == "ammo3,food3", world.Host.Got);
            world.Run(60);
            world.CheckSwapped();
        }

        private static void JoinLate()
        {
            var world = new TradeWorld();
            world.Host.Offer("rifle");
            world.Guest.Offer("ammo");
            Check(!world.Host.Link.Accept(), "accepted without the other player");
            world.Joined();
            Check(world.Host.Theirs.Count == 1 && world.Guest.Theirs.Count == 1, "offers didn't arrive");
            Check(world.Host.Joins > 0 && world.Guest.Joins > 0, "never told to show our cargo");
            world.BothAccept();
            world.Run(2);
            world.CheckSwapped();
        }

        private static void OneSideStartsFirst()
        {
            // The guest's game starts its side by itself when the host's Open arrives (TradeNetwork).
            var world = new TradeWorld();
            world.Host.Link.Open();
            Action open = world.Guest.Inbox.Dequeue();
            world.Guest.Link.Open();
            open();
            world.Run(1);
            Check(world.Host.Link.Joined && world.Guest.Link.Joined, "not joined");
            Check(world.Host.Joins > 0 && world.Guest.Joins > 0, "never told to show our cargo");
        }

        private static void TakeBackInTime()
        {
            // Every way round: the change crosses the other player's accept or the host's Prepare.
            for (int run = 0; run < 4; run++)
            {
                var world = new TradeWorld().WithOffers();
                Side quitter = run % 2 == 0 ? world.Host : world.Guest;
                world.BothAccept();
                if (run < 2) Check(quitter.Link.TakeBack(), "couldn't take it back");
                else quitter.Offer("junk");
                world.Run(30);
                world.CheckNothingHappened();
                Check(quitter.Other.Theirs[0].Stack.Id == quitter.Mine[0].Stack.Id, "they see an old offer");
                world.BothAccept();
                world.Run(3);
                world.CheckSwapped();
            }
        }

        private static void CargoChangedStopsSwap()
        {
            for (int run = 0; run < 2; run++)
            {
                var world = new TradeWorld().WithOffers();
                Side side = run == 0 ? world.Host : world.Guest;
                side.Problem = "an item is gone";
                world.BothAccept();
                world.Run(5);
                world.CheckNothingHappened();
                side.Problem = null;
                world.BothAccept();
                world.Run(3);
                world.CheckSwapped();
            }
        }

        private static void LostCommit()
        {
            var world = new TradeWorld().WithOffers();
            int lost = 0;
            world.Lose = type => type == MessageType.Commit && lost++ < 3;
            world.BothAccept();
            world.Run(2);
            Check(world.Host.Swaps == 1 && world.Guest.Swaps == 0 && world.Guest.Link.Deal.Locked, "the guest should be waiting");
            Check(!world.Guest.Link.TakeBack() && !world.Guest.Link.Deal.ChangeMine(true), "changed something it had promised");
            world.Run(20);
            world.CheckSwapped();
        }

        private static void OldTradeIgnored()
        {
            var world = new TradeWorld().WithOffers();
            int revision = world.Host.Link.Deal.TheirRevision;
            foreach (MessageType type in Enum.GetValues(typeof(MessageType)))
            {
                if (type == MessageType.Open) continue;
                world.Host.Link.Receive(new Message { Type = type, Id = 999, Body = TradeLink.AttemptBody(1, 222) });
            }
            Check(world.Host.Link.Joined && !world.Host.Ended && world.Host.Link.Deal.TheirRevision == revision, "an old message counted");
        }

        private static void DragDelaysSwap()
        {
            var world = new TradeWorld().WithOffers();
            world.Host.Dragging = world.Guest.Dragging = true;
            world.BothAccept();
            world.Run(5);
            Check(world.Host.Swaps + world.Guest.Swaps == 0, "moved items during a drag");
            world.Host.Dragging = false;
            world.Run(5);
            Check(world.Host.Swaps + world.Guest.Swaps == 0, "moved items during a drag");
            world.Guest.Dragging = false;
            world.Run(5);
            world.CheckSwapped();
        }

        private static void ClosesWhenGone()
        {
            var world = new TradeWorld().WithOffers();
            world.Run(120);
            Check(!world.Host.Vanished && !world.Guest.Vanished, "closed while both were there");
            world.Guest.Off = true;
            world.Run(20);
            Check(world.Host.Link.Quiet && !world.Host.Vanished, "closed too soon, or didn't notice");
            world.Run(15);
            Check(world.Host.Vanished, "stayed open");
        }

        private static void StandingStillIsNotGone()
        {
            var world = new TradeWorld().WithOffers();
            // Our own game stood still, so we can't have heard anything.
            world.Host.Off = world.Guest.Off = true;
            world.Run(100);
            world.Host.Off = world.Guest.Off = false;
            world.Run(30);
            Check(!world.Host.Vanished && !world.Guest.Vanished, "blamed the other player for our own pause");
        }

        private static void GoneBeforeJoining()
        {
            var world = new TradeWorld();
            world.Guest.Off = true;
            world.Host.Link.Open();
            world.Run(300);
            Check(!world.Host.Vanished, "waiting for a player to join must be allowed");
            world.Host.Link.Broken();
            world.Host.Link.Broken();
            world.Run(10);
            Check(!world.Host.Vanished, "one failure was enough");
            world.Host.Link.Broken();
            world.Run(1);
            Check(world.Host.Vanished, "stayed open");
        }

        private static void GoneDuringSwap()
        {
            // The host made the trade, but its answer never arrives. The guest soon makes it too.
            var world = new TradeWorld().WithOffers();
            world.Lose = type => type == MessageType.Commit;
            world.BothAccept();
            world.Run(2);
            world.Lose = type => true;
            world.Run(12);
            world.CheckSwapped();

            // The host never hears that the guest is ready. The guest isn't left waiting, and both can go on.
            world = new TradeWorld().WithOffers();
            world.Lose = type => type == MessageType.Prepared || type == MessageType.AskOutcome;
            world.BothAccept();
            world.Run(2);
            world.Lose = type => true;
            world.Run(60);
            Check(world.Guest.Swaps == 1 && world.Host.Swaps == 0 && world.Host.Vanished, "the guest had to wait");
            Check(!world.Guest.Link.Deal.Locked && !world.Host.Link.Deal.Locked, "stuck");
        }

        private static void ClosingAfterYes()
        {
            // The guest said yes for good and closes the game. The trade must not be lost for them.
            var world = new TradeWorld().WithOffers();
            world.Lose = type => type == MessageType.Commit;
            world.BothAccept();
            world.Run(2);
            Check(world.Guest.Link.InDoubt, "the guest should be waiting");
            world.Guest.Link.Abandon();
            world.CheckSwapped();

            // The host makes the trade and closes, so its goodbye is all the guest hears.
            world = new TradeWorld().WithOffers();
            world.Lose = type => type == MessageType.Commit;
            world.BothAccept();
            world.Run(2);
            world.Host.Link.End();
            world.Host.Off = true;
            world.Run(1);
            world.CheckSwapped();
        }

        private static void SlowDragIsNotGone()
        {
            // The host is still there, only holding an item. The guest waits, so both trade or neither does.
            var world = new TradeWorld().WithOffers();
            world.Host.Dragging = false;
            world.BothAccept();
            world.Host.Link.Tick();
            world.Host.Dragging = true;
            world.Run(100);
            Check(world.Host.Swaps + world.Guest.Swaps == 0, "didn't wait");
            world.Host.Problem = "an item is gone";
            world.Host.Dragging = false;
            world.Run(5);
            world.CheckNothingHappened();
        }

        private static void QuitDuringSwap()
        {
            // The host quits while the guest waits for its decision: that calls it off.
            var world = new TradeWorld().WithOffers();
            world.Lose = type => type == MessageType.Prepared || type == MessageType.AskOutcome;
            world.BothAccept();
            world.Run(3);
            Check(world.Guest.Link.InDoubt, "the guest should be waiting");
            world.Lose = type => false;
            world.Host.Link.Abandon();
            world.Host.Link.End();
            world.Host.Off = true;
            world.Run(3);
            Check(world.Guest.Ended && !world.Guest.Link.Deal.Locked && world.Guest.Swaps == 0, "the guest is stuck");
        }

        private static void ConnectionFuzz()
        {
            int swapped = 0, closed = 0, alone = 0;
            for (int seed = 0; seed < 4000; seed++)
            {
                var random = new Random(seed);
                var world = new TradeWorld().WithOffers();
                if (random.Next(3) == 0) world.Host.Dragging = true;
                if (random.Next(3) == 0) world.Guest.Dragging = true;
                world.BothAccept();
                // Cut the connection after some number of messages, for a while.
                int left = random.Next(12);
                world.Lose = type => left-- <= 0;
                world.Run(random.Next(4) * 0.5);
                world.Host.Dragging = world.Guest.Dragging = false;
                world.Run(random.Next(70));
                world.Lose = type => false;
                world.Run(60);
                Check(world.Host.Swaps <= 1 && world.Guest.Swaps <= 1, "swapped twice, seed " + seed);
                if (world.Host.Swaps != world.Guest.Swaps) alone++;
                else if (world.Host.Swaps == 1) world.CheckSwapped();
                foreach (Side side in new[] { world.Host, world.Guest })
                    Check(!side.Link.Deal.Locked, "stuck, seed " + seed);
                if (world.Host.Swaps == 1) swapped++;
                if (world.Host.Vanished || world.Guest.Vanished) closed++;
            }
            Check(alone < 1000, "one side alone " + alone + " times");
            Check(swapped > 200 && closed > 200, "the test should see both, swapped " + swapped + ", closed " + closed);
        }

        private static void SwapFuzz()
        {
            int swapped = 0;
            for (int seed = 0; seed < 4000; seed++)
            {
                var random = new Random(seed);
                var world = new TradeWorld().Joined();
                double loss = random.Next(3) * 0.2;
                world.Lose = type => random.NextDouble() < loss;
                Side[] sides = { world.Host, world.Guest };
                for (int step = 0; step < 60; step++)
                {
                    Side side = sides[random.Next(2)];
                    switch (random.Next(9))
                    {
                        case 0: side.Offer("item" + random.Next(100)); break;
                        case 1: side.Link.TakeBack(); break;
                        case 2: side.Dragging = !side.Dragging; break;
                        case 3: side.Problem = random.Next(4) == 0 ? "problem" : null; break;
                        case 4: side.Link.Broken(); break;
                        default: side.Link.Accept(); break;
                    }
                    world.Run(random.Next(4) * 0.5);
                    Check(world.Host.Swaps <= 1 && world.Guest.Swaps <= 1, "swapped twice, seed " + seed);
                    if (loss == 0) Check(world.Guest.Swaps <= world.Host.Swaps, "the guest went first, seed " + seed);
                }
                // The connection comes back and the players let go of the mouse.
                world.Lose = type => false;
                foreach (Side side in sides)
                {
                    side.Dragging = false;
                    side.Problem = null;
                    side.Link.Broken();
                }
                world.Run(60);
                Check(!world.Host.Link.Deal.Locked && !world.Guest.Link.Deal.Locked, "stuck, seed " + seed);
                if (world.Host.Swaps + world.Guest.Swaps > 0)
                {
                    // With a bad connection one side may trade alone. Never with a good one.
                    if (loss == 0) world.CheckSwapped();
                    swapped++;
                }
            }
            Check(swapped > 500 && swapped < 4000, "the test should see both outcomes, swapped " + swapped);
        }

        private static StackInfo FullStack(uint key)
        {
            var stack = new StackInfo
            {
                Key = key, Id = "rifle", Count = 7, Parts = (StackInfo.Part)127, Condition = 0.25f, Penalty = 0.5f, Ammo = 30,
                AmmoId = "ammo", UsesLeft = 12, HoursLeft = 99.5f, UnlockId = "disk"
            };
            stack.Sockets.Add(new KeyValuePair<string, int>("arm", 2));
            stack.Grenades.Add("frag");
            return stack;
        }

        private static void WireRoundTrip()
        {
            var offer = new List<OfferedStack> { new OfferedStack { Stack = FullStack(1), Offered = 4 }, new OfferedStack { Stack = new StackInfo { Key = 2, Id = "food" }, Offered = 1 } };
            byte[] sent = TradeWire.Write(writer => TradeWire.WriteOffer(writer, offer));
            List<OfferedStack> got = null;
            Check(TradeWire.TryRead(sent, reader => got = TradeWire.ReadOffer(reader)), "couldn't read an offer");
            Check(got.Count == 2 && got[0].Offered == 4 && got[0].Stack.Penalty == 0.5f && got[0].Stack.Grenades[0] == "frag", "it changed on the way");
            Check(sent.SequenceEqual(TradeWire.Write(writer => TradeWire.WriteOffer(writer, got))), "it changed on the way");

            var message = new Message { Type = MessageType.Offer, Id = 9, Body = sent };
            Check(Message.TryParse(message.ToBytes(), out Message back) && back.Body.SequenceEqual(sent) && back.Id == 9, "the message changed");
            byte[] longer = message.ToBytes().Concat(new byte[] { 0 }).ToArray();
            Check(!Message.TryParse(longer, out _), "accepted extra bytes");
        }

        private static void WireRefusesBad()
        {
            Func<Action<StackInfo>, int, bool> reads = (change, offered) =>
            {
                StackInfo stack = FullStack(1);
                change(stack);
                var offer = new List<OfferedStack> { new OfferedStack { Stack = stack, Offered = offered } };
                return TradeWire.TryRead(TradeWire.Write(writer => TradeWire.WriteOffer(writer, offer)), reader => TradeWire.ReadOffer(reader));
            };
            Check(reads(s => { }, 7), "refused a good one");
            Check(!reads(s => { }, 8) && !reads(s => { }, 0) && !reads(s => { }, -1), "offered more than there is, or none");
            Check(!reads(s => s.Count = 0, 1) && !reads(s => s.Count = 40000, 1), "impossible count");
            Check(!reads(s => s.Condition = float.NaN, 1) && !reads(s => s.Condition = 1.5f, 1), "impossible condition");
            Check(!reads(s => s.HoursLeft = float.PositiveInfinity, 1) && !reads(s => s.UsesLeft = -5, 1), "impossible time or uses");
            Check(!reads(s => s.Id = "", 1) && !reads(s => s.Id = new string('x', 500), 1), "bad id");
            var twice = new List<OfferedStack> { new OfferedStack { Stack = FullStack(1), Offered = 1 }, new OfferedStack { Stack = FullStack(1), Offered = 1 } };
            Check(!TradeWire.TryRead(TradeWire.Write(writer => TradeWire.WriteOffer(writer, twice)), reader => TradeWire.ReadOffer(reader)), "one stack twice");

            var random = new Random(1);
            byte[] valid = TradeWire.Write(writer => TradeWire.WriteOffer(writer, new List<OfferedStack> { new OfferedStack { Stack = FullStack(1), Offered = 1 } }));
            for (int i = 0; i < 100000; i++)
            {
                byte[] data = valid.Take(random.Next(valid.Length + 1)).ToArray();
                for (int j = random.Next(4); j > 0 && data.Length > 0; j--) data[random.Next(data.Length)] = (byte)random.Next(256);
                TradeWire.TryRead(data, reader => TradeWire.ReadOffer(reader));
                TradeWire.TryRead(data, reader => TradeWire.ReadCargoTab(reader, out _, out _));
                TradeWire.TryRead(data, reader => TradeWire.ReadKeys(reader));
            }
        }

        private static void BigCargoTab()
        {
            var stacks = Enumerable.Range(0, 3000).Select(i => FullStack((uint)i)).ToList();
            foreach (StackInfo stack in stacks) stack.Id = new string('x', 80);
            byte[] body = TradeWire.CargoTab(2, 8, stacks);
            Check(new Message { Type = MessageType.CargoTab, Body = body }.ToBytes().Length <= Message.MaxBytes, "too big to send");
            int count = 0, tab = 0, tabs = 0;
            Check(TradeWire.TryRead(body, reader => count = TradeWire.ReadCargoTab(reader, out tab, out tabs).Count), "couldn't read it");
            Check(count > 100 && tab == 2 && tabs == 8, "wrong tab");
        }

        private static void InvitedByFriend()
        {
            var invites = new InviteList();
            Check(!invites.SayYes(1, 0), "said yes to nothing");
            Check(invites.Receive(1, 0) && invites.StateOf(1) == InviteState.Asked, "their invite didn't show");
            Check(!invites.Accept(1, 1) && invites.StateOf(1) == InviteState.Asked, "they answered their own invite");
            Check(invites.SayYes(1, 2) && invites.StateOf(1) == InviteState.Ready, "couldn't say yes");
            invites.Send(2, 0);
            Check(invites.Receive(2, 5) && invites.StateOf(2) == InviteState.Ready, "two invites should count as a yes");
            for (ulong friend = 10; friend < 40; friend++) invites.Receive(friend, 0);
            Check(invites.StateOf(39) == InviteState.None && invites.Send(50, 0), "others used up our places");
            Check(invites.RemoveExpired(InviteList.LastsSeconds).Contains(10) && !invites.SayYes(10, InviteList.LastsSeconds), "their invite never ends");
        }
    }
}
