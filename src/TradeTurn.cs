namespace QuasiTrade
{
    /// <summary>Whose move it is in a trade, for the list of ongoing trades. Tested, no game types.</summary>
    public static class TradeTurn
    {
        public static bool IsOurs(bool weAccepted, bool theyAccepted, bool weOfferNothing, bool theyOfferNothing)
        {
            if (weAccepted) return false;
            if (theyAccepted || weOfferNothing) return true;
            return !theyOfferNothing;
        }
    }
}
