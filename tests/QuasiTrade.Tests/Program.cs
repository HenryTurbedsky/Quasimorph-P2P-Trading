using System;
using System.Collections.Generic;
using System.Linq;

namespace QuasiTrade.Tests
{
    internal static class Program
    {
        private sealed class Player
        {
            public readonly List<string> Log = new List<string>();
            public readonly FakeTransport Transport;
            public readonly HelloSession Session;

            public Player(World world, ulong id, string gameVersion = "1.1")
            {
                Transport = world.Network.Join(id);
                Session = new HelloSession(Transport, gameVersion, () => world.Now, p => "P" + p, Log.Add);
            }

            public string Last => Log.LastOrDefault() ?? "";
        }

        private sealed class World
        {
            public readonly FakeNetwork Network = new FakeNetwork();
            public double Now;
        }

        private static int Main()
        {
            var tests = new (string Name, Action Run)[]
            {
                ("hello gets an answer", HelloGetsAnswer),
                ("both players can say hello at once", BothAtOnce),
                ("clicking twice sends once", DoubleClick),
                ("gives up when nobody answers", Timeout),
                ("ignores a reply it didn't ask for", UnexpectedReply),
                ("ignores a reply from the wrong player", ReplyFromWrongPlayer),
                ("reports junk", Junk),
                ("random bytes never crash the reader", RandomBytes),
                ("rejects a different mod version", OtherProtocol),
                ("mentions different game versions", OtherGameVersion),
                ("reports a send error", SendError),
                ("reports a broken link", BrokenLink),
                ("trade needs both accepts", TradeNeedsBoth),
                ("changing an offer clears both accepts", ChangeClearsAccepts),
                ("ignores an accept for an old offer", StaleAccept),
                ("an empty trade can't be accepted, a gift can", EmptyTrade),
                ("a finished trade can't be changed", FinishedTrade),
                ("splits stacks correctly", StackAmounts),
                ("only shared cargo can be asked for", AskNeedsSharing),
                ("requests are limited and not repeated", AskLimits),
                ("a request follows a merged stack", AskFollowsMerge),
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

        private static void HelloGetsAnswer()
        {
            var world = new World();
            var a = new Player(world, 1);
            var b = new Player(world, 2);
            a.Session.SayHello(2);
            Check(a.Session.IsWaitingFor(2), "should be waiting");
            world.Now = 0.08;
            world.Network.Deliver();
            Check(b.Last.Contains("P1 says hello"), b.Last);
            Check(a.Last == "CONNECTED: P2 answered in 80 ms.", a.Last);
            Check(!a.Session.IsWaitingFor(2), "should have stopped waiting");
        }

        private static void BothAtOnce()
        {
            var world = new World();
            var a = new Player(world, 1);
            var b = new Player(world, 2);
            a.Session.SayHello(2);
            b.Session.SayHello(1);
            world.Network.Deliver();
            Check(a.Log.Count(l => l.StartsWith("CONNECTED")) == 1, "A not connected");
            Check(b.Log.Count(l => l.StartsWith("CONNECTED")) == 1, "B not connected");
        }

        private static void DoubleClick()
        {
            var world = new World();
            var a = new Player(world, 1);
            a.Session.SayHello(2);
            a.Session.SayHello(2);
            Check(world.Network.InFlight == 1, "sent " + world.Network.InFlight);
        }

        private static void Timeout()
        {
            var world = new World();
            var a = new Player(world, 1);
            a.Session.SayHello(2);
            world.Network.Deliver();
            world.Now = HelloSession.TimeoutSeconds - 1;
            a.Session.Tick();
            Check(a.Session.IsWaitingFor(2), "gave up too early");
            world.Now = HelloSession.TimeoutSeconds + 1;
            a.Session.Tick();
            Check(!a.Session.IsWaitingFor(2), "still waiting");
            Check(a.Last.StartsWith("No answer"), a.Last);
            Check(a.Transport.ClosedCount == 1, "link left open");
        }

        private static void UnexpectedReply()
        {
            var a = new Player(new World(), 1);
            a.Transport.Receive(2, new Message { Type = MessageType.HelloReply, Id = 1 }.ToBytes());
            Check(a.Log.Count == 0, a.Last);
        }

        private static void ReplyFromWrongPlayer()
        {
            var world = new World();
            var a = new Player(world, 1);
            ulong askedId = 0;
            world.Network.Join(2).Received += (from, data) =>
            {
                Message.TryParse(data, out Message hello);
                askedId = hello.Id;
            };
            a.Session.SayHello(2);
            world.Network.Deliver();
            Check(askedId != 0, "hello never arrived");
            a.Transport.Receive(3, new Message { Type = MessageType.HelloReply, Id = askedId }.ToBytes());
            Check(a.Session.IsWaitingFor(2), "accepted P3's reply to a question for P2");
        }

        private static void Junk()
        {
            var a = new Player(new World(), 1);
            a.Transport.Receive(2, new byte[] { 1, 2, 3 });
            Check(a.Last.StartsWith("Ignored"), a.Last);
            Check(!Message.TryParse(null, out _), "accepted null");
            Check(!Message.TryParse(new byte[Message.MaxBytes + 1], out _), "accepted an oversized message");
        }

        private static void RandomBytes()
        {
            var random = new Random(1);
            byte[] valid = new Message { Type = MessageType.Hello, Id = 5, GameVersion = "1.1" }.ToBytes();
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
            var world = new World();
            var a = new Player(world, 1);
            a.Transport.Receive(2, new Message { Protocol = 2, Type = MessageType.Hello }.ToBytes());
            Check(a.Last.Contains("different version"), a.Last);
            Check(world.Network.InFlight == 0, "answered an incompatible mod");
        }

        private static void OtherGameVersion()
        {
            var world = new World();
            var a = new Player(world, 1);
            var b = new Player(world, 2, "1.0.4");
            b.Session.SayHello(1);
            world.Network.Deliver();
            Check(a.Last.Contains("their game is 1.0.4"), a.Last);
            Check(b.Last.Contains("their game is 1.1"), b.Last);
        }

        private static void SendError()
        {
            var a = new Player(new World(), 1);
            a.Transport.SendError = "k_EResultNoConnection";
            a.Session.SayHello(2);
            Check(a.Last.StartsWith("Couldn't send"), a.Last);
            Check(!a.Session.IsWaitingFor(2), "waiting for a message that wasn't sent");
        }

        private static void BrokenLink()
        {
            var a = new Player(new World(), 1);
            a.Session.SayHello(2);
            a.Transport.Fail(2, "Steam code 5003");
            Check(!a.Session.IsWaitingFor(2), "still waiting");
            Check(a.Last.Contains("5003"), a.Last);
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
            Check(deal.AcceptMine() && !deal.Done, "done after one accept");
            Check(deal.TakeBackMine() && TheyAcceptNow(deal) && !deal.Done, "done after I took mine back");
            Check(deal.AcceptMine() && deal.Done, "not done after both accepts");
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
            Check(deal.AcceptMine() && TheyAcceptNow(deal) && deal.Done, "couldn't give a gift");
        }

        private static void FinishedTrade()
        {
            var deal = DealWithOffers();
            deal.AcceptMine();
            TheyAcceptNow(deal);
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

        private static void StackAmounts()
        {
            Check(TradeDeal.CountToMove(120, StackAmount.All) == 120, "all");
            Check(TradeDeal.CountToMove(120, StackAmount.Half) == 60, "half of an even stack");
            Check(TradeDeal.CountToMove(5, StackAmount.Half) == 3, "half of an odd stack");
            Check(TradeDeal.CountToMove(1, StackAmount.Half) == 1, "half of one");
            Check(TradeDeal.CountToMove(5, StackAmount.One) == 1, "one");
            Check(TradeDeal.CountToMove(0, StackAmount.One) == 0, "empty stack");
        }
    }
}
