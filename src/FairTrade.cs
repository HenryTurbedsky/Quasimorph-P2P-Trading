using System;

namespace QuasiTrade
{
    /// <summary>
    /// For players who want to keep their save feeling earned: is a trade about even?
    /// Each player's game checks this with its own prices, so nobody else can switch it off.
    /// Knows nothing about the game's items, so the tests can run without the game.
    /// </summary>
    public static class FairTrade
    {
        /// <summary>The cheaper side may be worth this much less than the other, in percent.</summary>
        public const int LimitPercent = 20;

        /// <summary>
        /// Between cheap items a small difference is a lot of percent, so less than this is always fine.
        /// Not for gifts. The game doesn't mention this rule to players, on purpose.
        /// </summary>
        public const int SmallDifference = 30;

        /// <summary>
        /// How much less the cheaper side is worth, in percent of the other. A gift is 100.
        /// Rounded up, so a trade just over the limit never looks like it's within it.
        /// </summary>
        public static int GapPercent(long mine, long theirs)
        {
            if (mine < 0 || theirs < 0) throw new ArgumentOutOfRangeException();
            long more = Math.Max(mine, theirs);
            return more == 0 ? 0 : (int)Math.Ceiling((more - Math.Min(mine, theirs)) * 100m / more);
        }

        public static bool IsFair(long mine, long theirs)
        {
            return GapPercent(mine, theirs) <= LimitPercent
                || mine > 0 && theirs > 0 && Math.Abs(mine - theirs) < SmallDifference;
        }
    }
}
