namespace QuasiTrade
{
    /// <summary>
    /// What a room is like, as shown in the list of public rooms. Its rules are fixed when it's
    /// made, so they can't change on people who joined because of them. Players see rooms as trade signals.
    /// </summary>
    public sealed class TradeRoom
    {
        public readonly RoomAccess Access;

        /// <summary>Locks every trade in the room to fair ones, whatever each person's own setting is.</summary>
        public readonly bool FairTradesOnly;

        public TradeRoom(RoomAccess access, bool fairTradesOnly)
        {
            Access = access;
            FairTradesOnly = fairTradesOnly;
        }

        public string TradeRule { get { return FairTradesOnly ? "Fair trades only" : "Any trades"; } }

        /// <summary>
        /// Must this player's trades here be fair? The room can make the rule stricter than the
        /// player's own setting, but never looser.
        /// </summary>
        public bool MustBeFair(bool ownSetting)
        {
            return FairTradesOnly || ownSetting;
        }

        /// <summary>Does it belong in the list of public rooms, perhaps with only fair rooms showing?</summary>
        public bool ShowInList(bool onlyFairRooms)
        {
            return Access == RoomAccess.Public && (FairTradesOnly || !onlyFairRooms);
        }
    }
}
