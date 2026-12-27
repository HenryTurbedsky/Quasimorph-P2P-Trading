using System;
using System.Collections.Generic;

namespace QuasiTrade
{
    /// <summary>
    /// Trade signals can have people in them who aren't the player's Steam friends. This keeps them
    /// from flooding the player with messages or invites, and remembers who the player ignores,
    /// until the game closes. Far more than an honest game needs, so that one never notices.
    /// Times are in seconds, from any clock that only goes forward. Tested, no game types.
    /// </summary>
    public sealed class StrangerLimits
    {
        public const double MessagesPerSecond = 10;
        public const int MessagesAtOnce = 100;
        public const int Invites = 4;
        public const double InviteSeconds = 10 * 60;

        private sealed class Person
        {
            public double Left = MessagesAtOnce, At;
            public readonly Queue<double> InvitedAt = new Queue<double>();
        }

        private readonly Dictionary<ulong, Person> _people = new Dictionary<ulong, Person>();
        private readonly HashSet<ulong> _ignored = new HashSet<ulong>();

        public void Ignore(ulong person)
        {
            _ignored.Add(person);
        }

        public void StopIgnoring(ulong person)
        {
            _ignored.Remove(person);
        }

        public bool IsIgnored(ulong person)
        {
            return _ignored.Contains(person);
        }

        /// <summary>Counts a message. False if there were too many, so this one should be dropped.</summary>
        public bool AllowMessage(ulong from, double now)
        {
            Person person = Get(from, now);
            person.Left = Math.Min(MessagesAtOnce, person.Left + (now - person.At) * MessagesPerSecond);
            person.At = now;
            if (person.Left < 1) return false;
            person.Left--;
            return true;
        }

        /// <summary>Counts an invite. False if there were too many lately.</summary>
        public bool AllowInvite(ulong from, double now)
        {
            Queue<double> invites = Get(from, now).InvitedAt;
            while (invites.Count > 0 && now - invites.Peek() > InviteSeconds) invites.Dequeue();
            if (invites.Count >= Invites) return false;
            invites.Enqueue(now);
            return true;
        }

        private Person Get(ulong id, double now)
        {
            Person person;
            if (!_people.TryGetValue(id, out person)) _people[id] = person = new Person { At = now };
            return person;
        }
    }
}
