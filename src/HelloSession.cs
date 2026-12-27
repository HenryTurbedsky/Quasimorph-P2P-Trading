using System;
using System.Collections.Generic;
using System.Linq;

namespace QuasiTrade
{
    /// <summary>Says hello to a player, answers their hellos and gives up if nobody replies.</summary>
    public sealed class HelloSession
    {
        /// <summary>The first connection through Steam can take several seconds.</summary>
        public const double TimeoutSeconds = 20;

        private sealed class Pending
        {
            public ulong Peer;
            public double SentAt;
        }

        private readonly IPeerTransport _transport;
        private readonly Func<double> _clock;
        private readonly Func<ulong, string> _nameOf;
        private readonly Action<string> _report;
        private readonly Func<ulong, bool> _mayTalk;
        private readonly string _gameVersion;
        private readonly Dictionary<ulong, Pending> _pending = new Dictionary<ulong, Pending>();
        private ulong _nextId;

        public HelloSession(IPeerTransport transport, string gameVersion, Func<double> clock,
            Func<ulong, string> nameOf, Action<string> report, Func<ulong, bool> mayTalk = null)
        {
            _transport = transport;
            _gameVersion = gameVersion ?? "";
            _clock = clock;
            _nameOf = nameOf;
            _report = report;
            _mayTalk = mayTalk ?? (peer => true);
            _nextId = (ulong)DateTime.UtcNow.Ticks;
            _transport.Received += OnReceived;
            _transport.Failed += OnFailed;
        }

        public bool IsWaitingFor(ulong peer)
        {
            return _pending.Values.Any(p => p.Peer == peer);
        }

        public void SayHello(ulong peer)
        {
            if (IsWaitingFor(peer)) return;
            ulong id = _nextId++;
            string error = SendMessage(peer, MessageType.Hello, id);
            if (error != null)
            {
                _report("Couldn't send to " + _nameOf(peer) + ": " + error);
                return;
            }
            _pending[id] = new Pending { Peer = peer, SentAt = _clock() };
            _report("Saying hello to " + _nameOf(peer) + "...");
        }

        /// <summary>Call regularly so unanswered hellos time out.</summary>
        public void Tick()
        {
            double now = _clock();
            foreach (var entry in _pending.Where(p => now - p.Value.SentAt > TimeoutSeconds).ToList())
            {
                _pending.Remove(entry.Key);
                _transport.Close(entry.Value.Peer);
                _report("No answer from " + _nameOf(entry.Value.Peer)
                    + ". Check that they're in the game with this mod on.");
            }
        }

        private string SendMessage(ulong peer, MessageType type, ulong id)
        {
            return _transport.Send(peer, new Message { Type = type, Id = id, GameVersion = _gameVersion }.ToBytes());
        }

        private void OnReceived(ulong peer, byte[] data)
        {
            if (!_mayTalk(peer)) return;
            Message message;
            if (!Message.TryParse(data, out message))
            {
                _report("Ignored an unreadable message from " + _nameOf(peer) + ".");
                return;
            }
            if (message.Protocol != Message.CurrentProtocol)
            {
                _report(_nameOf(peer) + " has a different version of this mod. You both need the same one.");
                return;
            }

            if (message.Type == MessageType.Hello)
            {
                string error = SendMessage(peer, MessageType.HelloReply, message.Id);
                _report(_nameOf(peer) + " says hello!" + VersionNote(message)
                    + (error == null ? "" : " Couldn't answer: " + error));
                return;
            }

            if (message.Type != MessageType.HelloReply) return; // about a trade, see TradeNetwork

            // A reply only counts if we asked this exact player this exact question.
            Pending pending;
            if (!_pending.TryGetValue(message.Id, out pending) || pending.Peer != peer) return;
            _pending.Remove(message.Id);
            int milliseconds = (int)Math.Round((_clock() - pending.SentAt) * 1000);
            _report("CONNECTED: " + _nameOf(peer) + " answered in " + milliseconds + " ms." + VersionNote(message));
        }

        private void OnFailed(ulong peer, string reason)
        {
            foreach (var entry in _pending.Where(p => p.Value.Peer == peer).ToList()) _pending.Remove(entry.Key);
            _report("The link to " + _nameOf(peer) + " failed: " + reason);
        }

        private string VersionNote(Message message)
        {
            return message.GameVersion == _gameVersion
                ? ""
                : " Note: their game is " + message.GameVersion + ", yours is " + _gameVersion + ".";
        }
    }
}
