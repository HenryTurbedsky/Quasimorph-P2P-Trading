using System.Collections.Generic;
using System.Linq;
using Steamworks;

namespace QuasiTrade
{
    internal struct SteamFriend
    {
        public ulong Id;
        public string Name;
    }

    internal static class SteamFriendList
    {
        /// <summary>Steam friends in Quasimorph right now, by name. Throws if Steam isn't ready.</summary>
        public static List<SteamFriend> Playing()
        {
            var found = new List<SteamFriend>();
            AppId_t thisGame = SteamUtils.GetAppID();
            int count = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
            for (int i = 0; i < count; i++)
            {
                CSteamID id = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                FriendGameInfo_t game;
                if (SteamFriends.GetFriendGamePlayed(id, out game) && game.m_gameID.AppID() == thisGame)
                    found.Add(new SteamFriend { Id = id.m_SteamID, Name = NameOf(id.m_SteamID) });
            }
            return found.OrderBy(f => f.Name).ToList();
        }

        public static string NameOf(ulong id)
        {
            return PlayerName.Clean(SteamFriends.GetFriendPersonaName(new CSteamID(id)));
        }
    }
}
