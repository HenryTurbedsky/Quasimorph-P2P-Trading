namespace QuasiTrade
{
    public enum RoomAccess
    {
        /// <summary>Only people who were invited.</summary>
        Private,
        /// <summary>Listed for everyone with the mod. Only if the player turned this on.</summary>
        Public
    }

    public enum JoinAnswer
    {
        Yes,
        NotInvited,
        Full,
        PublicRoomsOff
    }

    /// <summary>
    /// Who can join a trade room, and how many fit. Players see rooms as trade signals.
    /// Knows nothing about Steam or the game, so the tests can run without them.
    /// </summary>
    public static class RoomRules
    {
        // Steam allows 250, but a room needs a list people can read.
        public const int PrivatePlaces = 8;
        public const int PublicPlaces = 16;

        public static int PlacesIn(RoomAccess access)
        {
            return access == RoomAccess.Public ? PublicPlaces : PrivatePlaces;
        }

        /// <summary>
        /// Checked by the person joining. With public rooms off, an invite to one isn't enough,
        /// because strangers could be in it.
        /// </summary>
        public static JoinAnswer CanJoin(RoomAccess access, bool invited, int peopleInside, bool publicRoomsOn)
        {
            if (access == RoomAccess.Public && !publicRoomsOn) return JoinAnswer.PublicRoomsOff;
            if (access != RoomAccess.Public && !invited) return JoinAnswer.NotInvited;
            return peopleInside < PlacesIn(access) ? JoinAnswer.Yes : JoinAnswer.Full;
        }
    }
}
