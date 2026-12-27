namespace QuasiTrade
{
    /// <summary>
    /// Stand-ins for real friends in TEST mode. Each answers an invite in its own way.
    /// Real Steam ids are far bigger numbers, so the two can't be mixed up.
    /// </summary>
    internal static class PretendFriends
    {
        public const ulong First = 1;
        public const ulong Last = 4;

        public static bool Has(ulong id)
        {
            return id >= First && id <= Last;
        }

        public static string NameOf(ulong id)
        {
            return id == First ? "Pretend friend" : "Pretend friend " + id;
        }

        /// <summary>True for yes, false for no, null while there's no answer. The last one never answers.</summary>
        public static bool? Answer(ulong id, double secondsWaited)
        {
            switch (id)
            {
                case First: return secondsWaited >= 3 ? true : (bool?)null;
                case 2: return secondsWaited >= 20 ? true : (bool?)null;
                case 3: return secondsWaited >= 8 ? false : (bool?)null;
                default: return null;
            }
        }
    }
}
