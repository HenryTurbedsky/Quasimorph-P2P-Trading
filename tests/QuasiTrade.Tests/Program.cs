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
    }
}
