using System;
using System.Collections.Generic;

namespace QuasiTrade
{
    /// <summary>What a TradeLink needs from the game: the player's cargo and screen, or a fake in the tests.</summary>
    public interface ITradeSide
    {
        /// <summary>The other player is in the trade now, maybe again. Show them our cargo and requests.</summary>
        void TheyJoined();
        void TheyEnded();
        /// <summary>Their game closed or the connection is gone, before the trade was made.</summary>
        void TheyVanished();
        void TheyOffered(List<OfferedStack> offer);
        /// <summary>They accepted, or took it back.</summary>
        void TheirAcceptChanged();
        void TheyAskedFor(List<uint> keys);
        void TheyShowed(int tab, int tabs, List<StackInfo> stacks);
        void TheyHidCargo();

        /// <summary>False for a moment while the player is dragging an item.</summary>
        bool CanMoveItems { get; }
        /// <summary>Checks both offers, without moving anything. Null, or what's wrong.</summary>
        string PrepareSwap();
        /// <summary>
        /// The trade is made. Our items move now, or when our player is back on the ship. That's only
        /// up to us. Called at most once, only after PrepareSwap worked.
        /// </summary>
        void Swap(string tradeId);
        /// <summary>Nothing moved. Both must accept again.</summary>
        void SwapCalledOff(string why);
    }

    /// <summary>
    /// Keeps a trade the same in both games, and makes sure both players accepted the same offers.
    /// Then each game moves its own items, whenever its own player is ready for that. One player, the
    /// host, decides. It's the one with the lower Steam id:
    ///
    ///   both accept, then host: Prepare, guest: Prepared, host swaps: Commit, guest swaps.
    ///
    /// Until the guest says Prepared, either can call it off. After that only the host can. If the
    /// guest then loses the host, it makes the trade on its own: both players wanted it, and nobody
    /// should be stuck waiting for a game that's gone. In that rare case only one side may trade, so
    /// an item can be doubled. We don't guard against that, because nobody loses anything.
    ///
    /// Each player numbers their side of the trade, and every message names the receiver's number,
    /// so a late message from an earlier trade does nothing.
    /// Knows nothing about the game, Unity or Steam, so the tests can run without them.
    /// </summary>
    public sealed class TradeLink
    {
        public const double PrepareSeconds = 20;
        public const double AskAgainSeconds = 3;
        public const double PingSeconds = 5;
        public const double QuietSeconds = 12; // two pings missed
        public const double GoneSeconds = 30;
        private const double StallSeconds = 2;
        private const double DoubtSeconds = 8;

        private enum Phase
        {
            None,
            WaitingForGuest, // host: sent Prepare
            GuestReady,      // host: will swap as soon as the player lets go of an item
            Asked,           // guest: got Prepare
            InDoubt,         // guest: said Prepared, so only the host can decide now
            HostSwapped      // guest: will swap as soon as the player lets go of an item
        }

        private readonly ITradeSide _side;
        private readonly Func<double> _clock;
        private readonly Action<MessageType, ulong, byte[]> _send;
        private readonly bool _host;
        private Phase _phase;
        private int _attempt;
        private double _phaseSince, _askAt, _pingAt, _lastHeard, _resyncAt = double.MaxValue, _lastTick, _lastFailure = double.MinValue;
        private int _failures; // in a row, while they haven't joined

        public readonly TradeDeal Deal = new TradeDeal();

        /// <summary>Our number for this trade. The other player puts it in every message.</summary>
        public ulong MyNumber { get; private set; }
        public ulong TheirNumber { get; private set; }

        public bool Joined { get { return TheirNumber != 0; } }
        public bool Quiet { get { return Joined && _clock() - _lastHeard > QuietSeconds; } }

        /// <summary>We said yes for good, so from here on we only don't trade if the host calls it off.</summary>
        public bool InDoubt { get { return _phase == Phase.InDoubt || _phase == Phase.HostSwapped; } }

        /// <param name="send">Sends a message to the other player. The number is which trade it's about.</param>
        public TradeLink(ulong me, ulong them, ulong number, Func<double> clock, Action<MessageType, ulong, byte[]> send, ITradeSide side)
        {
            if (number == 0) throw new ArgumentException("0 means there's no trade", nameof(number));
            _host = me < them;
            MyNumber = number;
            _clock = clock;
            _send = send;
            _side = side;
        }

        /// <summary>The same in both games, to find a trade in both players' records.</summary>
        public static string IdOf(ulong hostNumber, ulong guestNumber)
        {
            return hostNumber.ToString("x16") + "-" + guestNumber.ToString("x16");
        }

        private string TradeId { get { return _host ? IdOf(MyNumber, TheirNumber) : IdOf(TheirNumber, MyNumber); } }

        // ---- What our player does ----

        /// <summary>Tells the other player we're in the trade.</summary>
        public void Open()
        {
            SendOpen(true);
        }

        public void End()
        {
            _send(MessageType.Ended, TheirNumber, null);
        }

        public void SendOffer(IReadOnlyList<OfferedStack> offer)
        {
            _myOffer = new List<OfferedStack>(offer);
            if (Joined) SendOffer();
        }

        private List<OfferedStack> _myOffer = new List<OfferedStack>();

        public bool Accept()
        {
            if (!Joined || !Deal.AcceptMine()) return false;
            SendAccept();
            return true;
        }

        public bool TakeBack()
        {
            if (!Deal.TakeBackMine()) return false;
            if (Joined) _send(MessageType.TakeBack, TheirNumber, null);
            return true;
        }

        public void AskFor(IReadOnlyList<uint> keys)
        {
            if (Joined) _send(MessageType.Asked, TheirNumber, TradeWire.Write(writer => TradeWire.WriteKeys(writer, keys)));
        }

        public void ShowCargo(int tab, int tabs, IReadOnlyList<StackInfo> stacks)
        {
            if (Joined) _send(MessageType.CargoTab, TheirNumber, TradeWire.CargoTab(tab, tabs, stacks));
        }

        // ---- What happens by itself ----

        /// <summary>Steam lost the connection, and maybe messages with it. Soon, try to catch up.</summary>
        public void Broken()
        {
            double now = _clock();
            if (_resyncAt == double.MaxValue) _resyncAt = now + AskAgainSeconds;
            if (now - _lastFailure < PingSeconds) return; // still the same failure
            _failures = now - _lastFailure > 4 * GoneSeconds ? 1 : _failures + 1;
            _lastFailure = now;
        }

        /// <summary>
        /// Until they join there are no answers to miss, so then it's Steam that says it can't reach
        /// them. Once can be bad luck.
        /// </summary>
        private bool Gone
        {
            get { return Joined ? _clock() - _lastHeard > GoneSeconds : _failures >= 2; }
        }

        /// <summary>
        /// Our side of the trade is closing. If a swap was starting, this stops it, unless we already
        /// said yes for good. Then it's made.
        /// </summary>
        public void Abandon()
        {
            if (!Deal.Locked) return;
            if (InDoubt)
            {
                Swap();
                return;
            }
            SendAttempt(_host ? MessageType.Abort : MessageType.Refuse);
            _phase = Phase.None;
            Deal.CallOff();
        }

        /// <summary>Call every frame.</summary>
        public void Tick()
        {
            double now = _clock();
            // While our own game stood still we couldn't hear them, so that doesn't count as silence.
            double stalled = now - _lastTick;
            _lastTick = now;
            if (stalled > StallSeconds) _lastHeard = Math.Min(now, _lastHeard + stalled);
            if (Deal.Done) return;
            if (Gone)
            {
                Abandon();
                if (!Deal.Done) _side.TheyVanished();
                return;
            }
            if (now >= _resyncAt)
            {
                _resyncAt = double.MaxValue;
                SendOpen(true);
            }
            if (now >= _pingAt)
            {
                _pingAt = now + PingSeconds;
                _send(MessageType.Ping, TheirNumber, null); // also before they join, so Steam notices if they're gone
            }
            if (!Joined) return;

            switch (_phase)
            {
                case Phase.None:
                    if (_host && Deal.Agreed && _side.CanMoveItems) StartSwap();
                    break;
                case Phase.WaitingForGuest:
                    if (now - _phaseSince > PrepareSeconds) CallOff("The other game didn't answer in time.");
                    break;
                case Phase.GuestReady:
                    if (!_side.CanMoveItems) break;
                    string problem = _side.PrepareSwap(); // the cargo may have changed since we asked
                    if (problem != null) CallOff(problem);
                    else Swap();
                    break;
                case Phase.Asked:
                    if (_side.CanMoveItems) AnswerPrepare();
                    break;
                case Phase.InDoubt:
                    // As long as we hear them they'll answer, for example when their player lets go of an item.
                    if (now - _phaseSince > DoubtSeconds && now - _lastHeard > DoubtSeconds) _phase = Phase.HostSwapped;
                    if (now < _askAt) break;
                    _askAt = now + AskAgainSeconds;
                    SendAttempt(MessageType.AskOutcome);
                    break;
                case Phase.HostSwapped:
                    if (_side.CanMoveItems) Swap();
                    break;
            }
        }

        // ---- What the other player's game says ----

        public void Receive(Message message)
        {
            if (message.Type == MessageType.Open)
            {
                bool answer = false;
                if (message.Id == 0 || !TradeWire.TryRead(message.Body, reader => answer = reader.ReadBoolean())) return;
                TheyOpened(message.Id, answer);
                return;
            }
            // Everything else is only for the trade we're in, not an earlier one.
            if (message.Id != MyNumber || !Joined) return;
            _lastHeard = _clock();
            byte[] body = message.Body;
            int first = 0, second = 0;
            switch (message.Type)
            {
                case MessageType.Ended:
                    if (_phase == Phase.InDoubt) _phase = Phase.HostSwapped; // it would have told us if it had called it off
                    if (_phase == Phase.HostSwapped && !_side.CanMoveItems) return;
                    if (_phase == Phase.HostSwapped) Swap();
                    if (Deal.Locked) Unlock("They ended the trade.");
                    _side.TheyEnded();
                    break;

                case MessageType.Offer:
                    List<OfferedStack> offer = null;
                    if (!TradeWire.TryRead(body, reader => { first = reader.ReadInt32(); offer = TradeWire.ReadOffer(reader); })) return;
                    // They changed it before our Prepare got there, so they'll refuse that.
                    if (_phase == Phase.WaitingForGuest && first > Deal.TheirRevision) Unlock("Their offer changed.");
                    if (Deal.ChangeTheirs(offer.Count == 0, first)) _side.TheyOffered(offer);
                    break;

                case MessageType.Accept:
                    if (!TradeWire.TryRead(body, reader => { first = reader.ReadInt32(); second = reader.ReadInt32(); })) return;
                    if (!Deal.TheyAccepted && Deal.AcceptTheirs(second, first)) _side.TheirAcceptChanged();
                    break;

                case MessageType.TakeBack:
                    if (_phase == Phase.WaitingForGuest) Unlock("They took back their accept.");
                    if (Deal.TakeBackTheirs()) _side.TheirAcceptChanged();
                    break;

                case MessageType.Asked:
                    List<uint> keys = null;
                    if (TradeWire.TryRead(body, reader => keys = TradeWire.ReadKeys(reader))) _side.TheyAskedFor(keys);
                    break;

                case MessageType.CargoTab:
                    List<StackInfo> stacks = null;
                    if (TradeWire.TryRead(body, reader => stacks = TradeWire.ReadCargoTab(reader, out first, out second)))
                        _side.TheyShowed(first, second, stacks);
                    break;

                case MessageType.CargoHidden:
                    _side.TheyHidCargo();
                    break;

                case MessageType.Prepare:
                    int mine = 0;
                    if (_host || !TradeWire.TryRead(body, reader =>
                        { first = reader.ReadInt32(); second = reader.ReadInt32(); mine = reader.ReadInt32(); })) return;
                    WasAsked(first, second, mine);
                    break;

                case MessageType.Prepared:
                    if (_host && ReadAttempt(body, out first)) GuestIsReady(first);
                    break;

                case MessageType.AskOutcome:
                    if (!_host || !ReadAttempt(body, out first)) return;
                    if (Deal.Done) SendAttempt(MessageType.Commit, first);
                    else GuestIsReady(first); // it's ready, even if we never heard
                    break;

                case MessageType.Refuse:
                    if (_host && ReadAttempt(body, out first) && _phase == Phase.WaitingForGuest && first == _attempt)
                        Unlock("The other game couldn't make the trade.");
                    break;

                case MessageType.Commit:
                    if (_host || !ReadAttempt(body, out first)) return;
                    HostDecided(first, true);
                    break;

                case MessageType.Abort:
                    if (_host || !ReadAttempt(body, out first)) return;
                    HostDecided(first, false);
                    break;
            }
        }

        /// <summary>What the host did with this trade.</summary>
        private void HostDecided(int attempt, bool swapped)
        {
            if (_phase == Phase.InDoubt && attempt == _attempt && swapped) _phase = Phase.HostSwapped;
            else if ((_phase == Phase.InDoubt || _phase == Phase.Asked) && attempt == _attempt && !swapped)
                Unlock("The other game called it off.");
            else if (!swapped && !Deal.Locked && Deal.Agreed) Unlock("The other game called it off."); // it never asked us
        }

        private void TheyOpened(ulong number, bool answer)
        {
            if (Deal.Done) return;
            bool isNew = number != TheirNumber;
            // They closed the trade we said yes to. If that was to call it off, they would have said so.
            if (isNew && InDoubt)
            {
                _phase = Phase.HostSwapped;
                if (_side.CanMoveItems) Swap();
                return;
            }
            if (isNew)
            {
                if (Deal.Locked) Unlock("They started over.");
                TheirNumber = number;
                _failures = 0;
                _attempt = 0;
                Deal.ForgetTheirs();
            }
            _lastHeard = _clock();
            if (answer) SendOpen(false);
            SendOffer();
            if (Deal.IAccepted) SendAccept();
            if (isNew || answer) _side.TheyJoined();
        }

        // ---- The swap ----

        private void StartSwap()
        {
            string problem = _side.PrepareSwap();
            _attempt++;
            if (problem != null || !Deal.Lock())
            {
                CallOff(problem);
                return;
            }
            SetPhase(Phase.WaitingForGuest);
            int attempt = _attempt;
            _send(MessageType.Prepare, TheirNumber, TradeWire.Write(writer =>
            {
                writer.Write(attempt);
                writer.Write(Deal.MyRevision);
                writer.Write(Deal.TheirRevision);
            }));
        }

        private void WasAsked(int attempt, int theirRevision, int myRevision)
        {
            if (Deal.Done || attempt <= _attempt) return;
            if (Deal.Locked) Unlock("The other game started over."); // it called off the last one, but we didn't hear
            _attempt = attempt;
            if (Deal.IsAbout(myRevision, theirRevision) && Deal.Lock()) SetPhase(Phase.Asked);
            else SendAttempt(MessageType.Refuse); // we changed something in the meantime
        }

        private void AnswerPrepare()
        {
            string problem = _side.PrepareSwap();
            if (problem != null)
            {
                SendAttempt(MessageType.Refuse);
                Unlock(problem);
                return;
            }
            SetPhase(Phase.InDoubt);
            _askAt = _clock() + AskAgainSeconds;
            SendAttempt(MessageType.Prepared);
        }

        private void GuestIsReady(int attempt)
        {
            if (_phase == Phase.WaitingForGuest && attempt == _attempt) SetPhase(Phase.GuestReady);
            else if (_phase != Phase.GuestReady || attempt != _attempt) SendAttempt(MessageType.Abort, attempt);
        }

        private void Swap()
        {
            // First, so nothing that goes wrong below can make it happen twice.
            Deal.Finish();
            _phase = Phase.None;
            try
            {
                _side.Swap(TradeId);
            }
            finally
            {
                if (_host) SendAttempt(MessageType.Commit);
            }
        }

        /// <summary>For the host, while the guest can still be stopped.</summary>
        private void CallOff(string why)
        {
            SendAttempt(MessageType.Abort);
            Unlock(why);
        }

        private void Unlock(string why)
        {
            _phase = Phase.None;
            Deal.CallOff();
            _side.SwapCalledOff(why);
        }

        private void SetPhase(Phase phase)
        {
            _phase = phase;
            _phaseSince = _clock();
        }

        // ---- Sending ----

        private void SendOpen(bool answer)
        {
            _send(MessageType.Open, MyNumber, TradeWire.Write(writer => writer.Write(answer)));
        }

        private void SendOffer()
        {
            _send(MessageType.Offer, TheirNumber, TradeWire.Write(writer =>
            {
                writer.Write(Deal.MyRevision);
                TradeWire.WriteOffer(writer, _myOffer);
            }));
        }

        private void SendAccept()
        {
            _send(MessageType.Accept, TheirNumber, TradeWire.Write(writer =>
            {
                writer.Write(Deal.MyRevision);
                writer.Write(Deal.TheirRevision);
            }));
        }

        private void SendAttempt(MessageType type)
        {
            SendAttempt(type, _attempt);
        }

        /// <summary>Our own number goes along, so it's clear which trade this is about.</summary>
        private void SendAttempt(MessageType type, int attempt)
        {
            _send(type, TheirNumber, AttemptBody(attempt, MyNumber));
        }

        public static byte[] AttemptBody(int attempt, ulong number)
        {
            return TradeWire.Write(writer =>
            {
                writer.Write(attempt);
                writer.Write(number);
            });
        }

        public static bool ReadAttempt(byte[] body, out int attempt, out ulong number)
        {
            int a = 0;
            ulong n = 0;
            bool read = TradeWire.TryRead(body, reader => { a = reader.ReadInt32(); n = reader.ReadUInt64(); });
            attempt = a;
            number = n;
            return read;
        }

        private static bool ReadAttempt(byte[] body, out int attempt)
        {
            ulong number;
            return ReadAttempt(body, out attempt, out number);
        }
    }
}
