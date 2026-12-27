using System;
using System.Collections.Generic;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Sends invites and trade messages to real friends, and passes on what arrives: to the
    /// invites, or to the open trade with that player. Decides who may contact the player at all: Steam
    /// friends, people in the same trade signal, and people they already had a trade with.
    /// </summary>
    internal static class TradeNetwork
    {
        private static readonly HashSet<ulong> _oldVersions = new HashSet<ulong>(); // told the player already
        private static readonly Dictionary<ulong, ulong> _waiting = new Dictionary<ulong, ulong>();
        private static readonly StrangerLimits _limits = new StrangerLimits();
        private static readonly HashSet<ulong> _met = new HashSet<ulong>(); // had an invite or trade with, since the game started
        private static readonly Dictionary<ulong, bool> _told = new Dictionary<ulong, bool>(); // that we're on a mission, or not
        private static readonly HashSet<ulong> _onMission = new HashSet<ulong>();
        private static IPeerTransport _transport;

        public static ulong Me { get; private set; }
        public static double Now { get { return Time.unscaledTimeAsDouble; } }

        public static void Start(IPeerTransport transport, ulong me)
        {
            _transport = transport;
            Me = me;
            transport.Received += OnReceived;
            transport.Failed += OnFailed;
        }

        // ---- Who may contact us ----

        /// <summary>
        /// May this player connect? Someone we traded with must always be able to ask what happened to
        /// that trade, even after a restart, or they could be stuck in it.
        /// </summary>
        public static bool MayConnect(ulong peer)
        {
            return peer == Me || SteamFriendList.IsFriend(peer) || Signals.Has(peer) || _met.Contains(peer) || TradeRecords.Mentions(peer);
        }

        /// <summary>Counts each message from a stranger, so ask this once for each.</summary>
        public static bool MayDeliver(ulong peer)
        {
            return MayConnect(peer) && (peer == Me || SteamFriendList.IsFriend(peer) || _limits.AllowMessage(peer, Now));
        }

        /// <summary>We invited them, or they invited us. They can leave the signal without breaking the trade.</summary>
        public static void Met(ulong peer)
        {
            _met.Add(peer);
        }

        public static bool IsIgnored(ulong peer)
        {
            return _limits.IsIgnored(peer);
        }

        /// <summary>No more invites or trades with them until the game closes. Returns a problem, or null if it worked.</summary>
        public static string Ignore(ulong peer)
        {
            TradeSession trade = TradeSession.With(peer);
            if (trade != null && trade.Busy) return "Finishing the trade. One moment.";
            if (trade != null) trade.End();
            if (Invites.StateOf(peer) != InviteState.None) Invites.Cancel(peer);
            _limits.Ignore(peer);
            Invites.Changed();
            return null;
        }

        public static void StopIgnoring(ulong peer)
        {
            _limits.StopIgnoring(peer);
            Invites.Changed();
        }

        // ---- Who's on a mission ----

        /// <summary>As far as they told us. Only people we have an invite or a trade with do.</summary>
        public static bool IsOnMission(ulong friend)
        {
            return _onMission.Contains(friend);
        }

        private static HashSet<ulong> Known()
        {
            var known = new HashSet<ulong>(Invites.Everyone);
            foreach (TradeSession trade in TradeSession.All) known.Add(trade.FriendId);
            known.RemoveWhere(PretendFriends.Has);
            return known;
        }

        /// <summary>Tells everyone we have an invite or a trade with, if it changed. Call every frame.</summary>
        public static void TellStatus(bool onMission)
        {
            HashSet<ulong> known = Known();
            _onMission.IntersectWith(known);
            foreach (ulong gone in new List<ulong>(_told.Keys)) if (!known.Contains(gone)) _told.Remove(gone);
            foreach (ulong friend in known)
            {
                bool told;
                if (_told.TryGetValue(friend, out told) && told == onMission) continue;
                _told[friend] = onMission;
                Send(friend, MessageType.Status, 0, TradeWire.Write(writer => writer.Write(onMission)));
            }
        }

        // ---- Messages ----

        /// <summary>Returns null if it was sent, or the reason it wasn't.</summary>
        public static string Send(ulong friend, MessageType type, ulong number = 0, byte[] body = null)
        {
            if (_transport == null) return "Steam isn't ready";
            string problem;
            try
            {
                problem = _transport.Send(friend, new Message
                {
                    Type = type, Id = number, GameVersion = Application.version, Body = body ?? new byte[0]
                }.ToBytes());
            }
            catch (Exception e)
            {
                problem = e.Message;
            }
            if (problem != null)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't send " + type + ": " + problem);
                Broken(friend);
            }
            return problem;
        }

        /// <summary>They opened the trade and we haven't.</summary>
        public static bool IsWaitingForUs(ulong friend)
        {
            return _waiting.ContainsKey(friend);
        }

        /// <summary>We're joining, or it's over.</summary>
        public static void StopWaiting(ulong friend)
        {
            _waiting.Remove(friend);
        }

        /// <summary>Tells a friend there's no more trading until the next invite.</summary>
        public static void SendEnded(ulong friend, ulong theirNumber)
        {
            ulong newer; // they may have opened the next trade already
            if (_waiting.TryGetValue(friend, out newer)) theirNumber = newer;
            _waiting.Remove(friend);
            Send(friend, MessageType.Ended, theirNumber);
        }

        private static void OnFailed(ulong friend, string reason)
        {
            Broken(friend);
        }

        private static void Broken(ulong friend)
        {
            TradeSession trade = TradeWith(friend);
            if (trade != null) trade.Link.Broken();
        }

        private static TradeSession TradeWith(ulong friend)
        {
            TradeSession trade = TradeSession.With(friend);
            return trade != null && trade.Link != null ? trade : null;
        }

        private static void OnReceived(ulong friend, byte[] data)
        {
            Message message;
            if (friend == Me || !Message.TryParse(data, out message)) return; // HelloSession reports junk
            try
            {
                if (message.Protocol != Message.CurrentProtocol)
                {
                    if (!IsIgnored(friend) && _oldVersions.Add(friend))
                        Invites.Tell(Invites.NameOf(friend) + " has a different version of QuasiTrade. You both need the same one.");
                    return;
                }
                Handle(friend, message);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private static void Handle(ulong friend, Message message)
        {
            if (IsIgnored(friend) && message.Type != MessageType.AskOutcome) return;
            TradeSession trade = TradeWith(friend);
            bool aboutTrade = trade != null && message.Id == trade.Link.MyNumber;
            switch (message.Type)
            {
                case MessageType.Hello:
                case MessageType.HelloReply:
                    return;
                case MessageType.Invite:
                    // Strangers only while we're in a signal together, and not over and over.
                    if (!SteamFriendList.IsFriend(friend) && !(Signals.Has(friend) && _limits.AllowInvite(friend, Now))) return;
                    Invites.TheyInvited(friend, message.GameVersion);
                    return;
                case MessageType.InviteSeen:
                    Invites.TheySawIt(friend);
                    return;
                case MessageType.InviteYes:
                case MessageType.InviteNo:
                    Invites.TheyAnswered(friend, message.Type == MessageType.InviteYes);
                    return;

                case MessageType.Open:
                    _told.Remove(friend); // they may have missed it
                    if (trade != null && !trade.Deal.Done) trade.Link.Receive(message);
                    else if (trade == null && Invites.StateOf(friend) == InviteState.Ready && TradeKeeper.Cargo != null)
                    {
                        // We both said yes, so our side can start without its screen. Then they see our items right away.
                        TradeSession.Start(TradeKeeper.Cargo, friend).Link.Receive(message);
                    }
                    else if (Invites.StateOf(friend) == InviteState.Ready)
                    {
                        bool isNews = !_waiting.ContainsKey(friend);
                        _waiting[friend] = message.Id;
                        if (isNews) Invites.TheyAreWaiting(friend);
                    }
                    else Send(friend, MessageType.Ended, message.Id); // the invite is over
                    return;

                case MessageType.Status:
                    bool onMission = false;
                    if (!Known().Contains(friend) || !TradeWire.TryRead(message.Body, reader => onMission = reader.ReadBoolean())) return;
                    if (onMission ? !_onMission.Add(friend) : !_onMission.Remove(friend)) return;
                    Invites.Changed();
                    if (trade != null) trade.TheirMissionChanged(onMission);
                    return;

                case MessageType.Ended:
                    if (aboutTrade && trade.Link.Joined) trade.Link.Receive(message);
                    else if (aboutTrade || trade != null && message.Id == 0 && !trade.Link.Joined) trade.TheyEnded();
                    else if (trade == null)
                    {
                        _waiting.Remove(friend);
                        Invites.TheyCancelled(friend);
                    }
                    return;

                case MessageType.AskOutcome:
                    if (aboutTrade) trade.Link.Receive(message);
                    else AnswerFromRecords(friend, message);
                    return;

                default:
                    if (trade != null) trade.Link.Receive(message);
                    return;
            }
        }

        /// <summary>
        /// The other game was ready to swap and didn't hear what we did, and our side of that trade
        /// is closed. If it isn't in our records, we didn't swap, and never will.
        /// </summary>
        private static void AnswerFromRecords(ulong friend, Message message)
        {
            int attempt;
            ulong theirNumber;
            if (!TradeLink.ReadAttempt(message.Body, out attempt, out theirNumber)) return;
            bool made = TradeRecords.Contains(TradeLink.IdOf(message.Id, theirNumber));
            Send(friend, made ? MessageType.Commit : MessageType.Abort, theirNumber, TradeLink.AttemptBody(attempt, message.Id));
        }
    }
}
