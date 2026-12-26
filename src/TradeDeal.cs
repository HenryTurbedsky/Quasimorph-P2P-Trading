using System;

namespace QuasiTrade
{
    /// <summary>How much of a stack one click moves.</summary>
    public enum StackAmount
    {
        All,
        Half,
        One
    }

    /// <summary>
    /// Who has accepted what. A trade is done when both players accept the same two offers.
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
        public bool Done { get { return IAccepted && TheyAccepted; } }

        /// <summary>Returns false if the trade is already done, so the change isn't allowed.</summary>
        public bool ChangeMine(bool isEmptyNow)
        {
            if (Done) return false;
            MyRevision++;
            _mineEmpty = isEmptyNow;
            ClearAccepts();
            return true;
        }

        public bool ChangeTheirs(bool isEmptyNow)
        {
            if (Done) return false;
            TheirRevision++;
            _theirsEmpty = isEmptyNow;
            ClearAccepts();
            return true;
        }

        /// <summary>One empty side is fine, that's a gift. Two empty sides can't be accepted.</summary>
        public bool AcceptMine()
        {
            if (Done || NothingOffered) return false;
            IAccepted = true;
            return true;
        }

        /// <summary>
        /// The other player accepted the offers with these numbers. Ignored if either offer has
        /// changed since, because then they accepted something that is no longer on the table.
        /// </summary>
        public bool AcceptTheirs(int myRevision, int theirRevision)
        {
            if (Done || NothingOffered) return false;
            if (myRevision != MyRevision || theirRevision != TheirRevision) return false;
            TheyAccepted = true;
            return true;
        }

        public bool TakeBackMine()
        {
            if (Done || !IAccepted) return false;
            IAccepted = false;
            return true;
        }

        public static int CountToMove(int stack, StackAmount amount)
        {
            if (stack <= 0) return 0;
            switch (amount)
            {
                case StackAmount.All: return stack;
                case StackAmount.Half: return stack - stack / 2; // rounds up, so a single item still moves
                case StackAmount.One: return 1;
                default: throw new ArgumentOutOfRangeException(nameof(amount));
            }
        }

        private bool NothingOffered { get { return _mineEmpty && _theirsEmpty; } }

        private void ClearAccepts()
        {
            IAccepted = false;
            TheyAccepted = false;
        }
    }
}
