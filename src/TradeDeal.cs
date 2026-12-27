namespace QuasiTrade
{
    /// <summary>
    /// Who has accepted what. A trade can happen when both players accept the same two offers.
    /// Changing either offer clears both accepts, so nobody can swap an item at the last second.
    /// Knows nothing about the game's items, so the tests can run without the game.
    /// </summary>
    public sealed class TradeDeal
    {
        private bool _mineEmpty = true;
        private bool _theirsEmpty = true;

        /// <summary>Goes up each time that offer changes. An accept names the numbers it was for.</summary>
        public int MyRevision { get; private set; }
        public int TheirRevision { get; private set; }

        public bool IAccepted { get; private set; }
        public bool TheyAccepted { get; private set; }
        public bool Agreed { get { return IAccepted && TheyAccepted; } }

        /// <summary>The items are being swapped, so nothing may change until that worked or was called off.</summary>
        public bool Locked { get; private set; }

        /// <summary>The trade happened. Nothing can change any more.</summary>
        public bool Done { get; private set; }

        private bool Fixed { get { return Locked || Done; } }

        /// <summary>Returns false if the change isn't allowed any more.</summary>
        public bool ChangeMine(bool isEmptyNow)
        {
            if (Fixed) return false;
            MyRevision++;
            _mineEmpty = isEmptyNow;
            ClearAccepts();
            return true;
        }

        public bool ChangeTheirs(bool isEmptyNow)
        {
            return ChangeTheirs(isEmptyNow, TheirRevision + 1);
        }

        /// <summary>Their offer with the number they gave it. False if we already have that one, or a newer one.</summary>
        public bool ChangeTheirs(bool isEmptyNow, int revision)
        {
            if (Fixed || revision <= TheirRevision) return false;
            TheirRevision = revision;
            _theirsEmpty = isEmptyNow;
            ClearAccepts();
            return true;
        }

        /// <summary>The other player left or came back, so they start again with nothing offered.</summary>
        public void ForgetTheirs()
        {
            if (Fixed) return;
            TheirRevision = 0;
            _theirsEmpty = true;
            ClearAccepts();
        }

        /// <summary>One empty side is fine, that's a gift. Two empty sides can't be accepted.</summary>
        public bool AcceptMine()
        {
            if (Fixed || NothingOffered) return false;
            IAccepted = true;
            return true;
        }

        /// <summary>
        /// The other player accepted the offers with these numbers. Ignored if either offer has
        /// changed since, because then they accepted something that is no longer on the table.
        /// </summary>
        public bool AcceptTheirs(int myRevision, int theirRevision)
        {
            if (Fixed || NothingOffered || !IsAbout(myRevision, theirRevision)) return false;
            TheyAccepted = true;
            return true;
        }

        public bool TakeBackMine()
        {
            if (Fixed || !IAccepted) return false;
            IAccepted = false;
            return true;
        }

        public bool TakeBackTheirs()
        {
            if (Fixed || !TheyAccepted) return false;
            TheyAccepted = false;
            return true;
        }

        public bool IsAbout(int myRevision, int theirRevision)
        {
            return myRevision == MyRevision && theirRevision == TheirRevision;
        }

        /// <summary>Only what both accepted can be swapped.</summary>
        public bool Lock()
        {
            if (Fixed || !Agreed) return false;
            Locked = true;
            return true;
        }

        /// <summary>The swap was called off. Both must accept again.</summary>
        public void CallOff()
        {
            if (Done) return;
            Locked = false;
            ClearAccepts();
        }

        public bool Finish()
        {
            if (Done || !Agreed) return false;
            Locked = false;
            Done = true;
            return true;
        }

        private bool NothingOffered { get { return _mineEmpty && _theirsEmpty; } }

        private void ClearAccepts()
        {
            IAccepted = false;
            TheyAccepted = false;
        }
    }
}
