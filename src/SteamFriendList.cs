using System.Collections.Generic;
using System.Linq;
using Steamworks;

namespace QuasiTrade
{
    internal struct SteamFriend
    {
        public ulong Id;
        public string Name;
        public bool Playing; // as far as Steam lets us see
        public bool Online;
    }

    internal static class SteamFriendList
    {
        /// <summary>Steam friends in Quasimorph right now, by name. Throws if Steam isn't ready.</summary>
        public static List<SteamFriend> Playing()
        {
            return All().FindAll(friend => friend.Playing);
        }

        /// <summary>
        /// Every Steam friend: first who's in Quasimorph, then who's online, each by name. Friends can
        /// hide their game or appear offline, and can still be invited. Throws if Steam isn't ready.
        /// </summary>
        public static List<SteamFriend> All()
        {
            var found = new List<SteamFriend>();
            AppId_t thisGame = SteamUtils.GetAppID();
            int count = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
            for (int i = 0; i < count; i++)
            {
                CSteamID id = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                FriendGameInfo_t game;
                found.Add(new SteamFriend
                {
                    Id = id.m_SteamID,
                    Name = NameOf(id.m_SteamID),
                    Playing = SteamFriends.GetFriendGamePlayed(id, out game) && game.m_gameID.AppID() == thisGame,
                    Online = SteamFriends.GetFriendPersonaState(id) != EPersonaState.k_EPersonaStateOffline
                });
            }
            return found.OrderByDescending(f => f.Playing).ThenByDescending(f => f.Online).ThenBy(f => f.Name).ToList();
        }

        public static string NameOf(ulong id)
        {
            return PlayerName.Clean(SteamFriends.GetFriendPersonaName(new CSteamID(id)));
        }
    }
}
