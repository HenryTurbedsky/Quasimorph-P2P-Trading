using System;
using System.Collections.Generic;

namespace QuasiTrade.Tests
{
    /// <summary>Carries messages between fake players. Nothing arrives until Deliver is called.</summary>
    internal sealed class FakeNetwork
    {
        private readonly Dictionary<ulong, FakeTransport> _players = new Dictionary<ulong, FakeTransport>();
        private readonly Queue<Action> _inFlight = new Queue<Action>();

        public int InFlight => _inFlight.Count;

        public FakeTransport Join(ulong id)
        {
            var transport = new FakeTransport(this, id);
            _players[id] = transport;
            return transport;
        }

        public void Post(ulong from, ulong to, byte[] data)
        {
            byte[] copy = (byte[])data.Clone();
            _inFlight.Enqueue(() =>
            {
                if (_players.TryGetValue(to, out FakeTransport player)) player.Receive(from, copy);
            });
        }

        public void Deliver()
        {
            for (int i = 0; _inFlight.Count > 0; i++)
            {
                if (i > 1000) throw new InvalidOperationException("Players are messaging each other forever.");
                _inFlight.Dequeue()();
            }
        }

        public void DropAll() => _inFlight.Clear();
    }

    internal sealed class FakeTransport : IPeerTransport
    {
        private readonly FakeNetwork _network;
        private readonly ulong _id;

        public FakeTransport(FakeNetwork network, ulong id)
        {
            _network = network;
            _id = id;
        }

        public string SendError;
        public int ClosedCount;

        public event Action<ulong, byte[]> Received;
        public event Action<ulong, string> Failed;

        public string Send(ulong peer, byte[] data)
        {
            if (SendError == null) _network.Post(_id, peer, data);
            return SendError;
        }

        public void Close(ulong peer) => ClosedCount++;
        public void Receive(ulong from, byte[] data) => Received?.Invoke(from, data);
        public void Fail(ulong peer, string reason) => Failed?.Invoke(peer, reason);
    }
}
