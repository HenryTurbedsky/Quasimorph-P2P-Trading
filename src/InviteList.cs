using System;
using System.Collections.Generic;

namespace QuasiTrade
{
    public enum InviteState
    {
        None,
        Waiting,
        /// <summary>They invited us, and we haven't answered.</summary>
        Asked,
        /// <summary>The invite was accepted, so either player can open the trade.</summary>
        Ready,
    }

    /// <summary>
    /// Who we invited to trade, who invited us, and who said yes. Several can be open at once, but only one trade
    /// can, so the others wait. Times are in seconds, from any clock that only goes forward.
    /// </summary>
    public sealed class InviteList
    {
        public const double LastsSeconds = 10 * 60;
        public const int Limit = RoomRules.PrivatePlaces - 1; // everyone else in a private room

        private sealed class Invite
        {
            public double SentAt;
            public bool Accepted;
            public bool FromThem;
        }

        private readonly Dictionary<ulong, Invite> _invites = new Dictionary<ulong, Invite>();

        public int Count { get { return _invites.Count; } }

        /// <summary>A copy, so invites can be removed while going through it.</summary>
        public List<ulong> Everyone { get { return new List<ulong>(_invites.Keys); } }

        /// <summary>False if they're already invited or the list is full.</summary>
        public bool Send(ulong friend, double now)
        {
            return Add(friend, now, false);
        }

        /// <summary>
        /// They invited us. If we had invited them too, that's a yes from both. False if there are
        /// too many already. Ours and theirs count apart, so nobody can use up our places.
        /// </summary>
        public bool Receive(ulong friend, double now)
        {
            return StateOf(friend) == InviteState.Ready || Accept(friend, now) || Add(friend, now, true);
        }

        private bool Add(ulong friend, double now, bool fromThem)
        {
            if (_invites.ContainsKey(friend)) return false;
            int count = 0;
            foreach (Invite invite in _invites.Values)
                if (invite.FromThem == fromThem) count++;
            if (count >= Limit) return false;
            _invites[friend] = new Invite { SentAt = now, FromThem = fromThem };
            return true;
        }

        /// <summary>We say yes to their invite.</summary>
        public bool SayYes(ulong friend, double now)
        {
            if (StateOf(friend) != InviteState.Asked || SecondsLeft(friend, now) <= 0) return false;
            _invites[friend].Accepted = true;
            return true;
        }

        /// <summary>False if we aren't waiting for them, so an answer nobody asked for or a late one does nothing.</summary>
        public bool Accept(ulong friend, double now)
        {
            if (StateOf(friend) != InviteState.Waiting || SecondsLeft(friend, now) <= 0) return false;
            _invites[friend].Accepted = true;
            return true;
        }

        public bool Remove(ulong friend)
        {
            return _invites.Remove(friend);
        }

        public void Clear()
        {
            _invites.Clear();
        }

        public InviteState StateOf(ulong friend)
        {
            Invite invite;
            if (!_invites.TryGetValue(friend, out invite)) return InviteState.None;
            return invite.Accepted ? InviteState.Ready : invite.FromThem ? InviteState.Asked : InviteState.Waiting;
        }

        /// <summary>How long there still is to answer. 0 if nobody has to.</summary>
        public double SecondsLeft(ulong friend, double now)
        {
            InviteState state = StateOf(friend);
            return state == InviteState.Waiting || state == InviteState.Asked
                ? Math.Max(0, _invites[friend].SentAt + LastsSeconds - now)
                : 0;
        }

        /// <summary>Drops invites that weren't answered in time, and returns who they were for.</summary>
        public List<ulong> RemoveExpired(double now)
        {
            List<ulong> expired = Everyone.FindAll(
                friend => StateOf(friend) != InviteState.Ready && SecondsLeft(friend, now) <= 0);
            foreach (ulong friend in expired) _invites.Remove(friend);
            return expired;
        }
    }
}
