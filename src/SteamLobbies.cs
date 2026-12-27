using System;
using System.Collections.Generic;
using Steamworks;

namespace QuasiTrade
{
    /// <summary>
    /// The only file that uses Steam lobbies for trade signals. Passes on what Steam says and decides
    /// nothing. Everything read from a lobby was written by some other player, so don't trust it.
    /// (SteamCheck makes a lobby of its own, only to test Steam.)
    /// </summary>
    internal sealed class SteamLobbies : IDisposable
    {
        private const int MaxResults = 50; // the most Steam gives

        private readonly CallResult<LobbyCreated_t> _created;
        private readonly CallResult<LobbyMatchList_t> _found;
        private readonly CallResult<LobbyEnter_t> _entered;
        private readonly Callback<LobbyInvite_t> _invited;
        private readonly Callback<GameLobbyJoinRequested_t> _joinRequested;
        private readonly Callback<LobbyDataUpdate_t> _dataChanged;
        private readonly Callback<LobbyChatUpdate_t> _peopleChanged;
        private Action<ulong, string> _whenMade, _whenJoined;
        private Action<List<ulong>> _whenFound;
        private ulong _joining;

        /// <summary>Who invited us, and to which lobby. Also when the player clicks a Steam invite.</summary>
        public event Action<ulong, ulong> Invited;
        /// <summary>This lobby's texts or people changed, or a Refresh is done. False if it's gone.</summary>
        public event Action<ulong, bool> Changed;

        public SteamLobbies()
        {
            _created = CallResult<LobbyCreated_t>.Create(OnCreated);
            _found = CallResult<LobbyMatchList_t>.Create(OnFound);
            _entered = CallResult<LobbyEnter_t>.Create(OnEntered);
            _invited = Callback<LobbyInvite_t>.Create(invite =>
            {
                if (new CGameID(invite.m_ulGameID).AppID() == SteamUtils.GetAppID()) Tell(invite.m_ulSteamIDUser, invite.m_ulSteamIDLobby);
            });
            _joinRequested = Callback<GameLobbyJoinRequested_t>.Create(
                request => Tell(request.m_steamIDFriend.m_SteamID, request.m_steamIDLobby.m_SteamID));
            _dataChanged = Callback<LobbyDataUpdate_t>.Create(update => TellChanged(update.m_ulSteamIDLobby, update.m_bSuccess != 0));
            _peopleChanged = Callback<LobbyChatUpdate_t>.Create(update => TellChanged(update.m_ulSteamIDLobby, true));
        }

        // Only one of each at a time. The answer is a problem, or null if it worked.

        public void Create(bool isPublic, int places, Action<ulong, string> whenMade)
        {
            _whenMade = whenMade;
            _created.Set(SteamMatchmaking.CreateLobby(
                isPublic ? ELobbyType.k_ELobbyTypePublic : ELobbyType.k_ELobbyTypePrivate, places));
        }

        /// <summary>Finds public lobbies with exactly these texts, anywhere in the world. Null if the search failed.</summary>
        public void Search(Dictionary<string, string> texts, Action<List<ulong>> whenFound)
        {
            _whenFound = whenFound;
            foreach (KeyValuePair<string, string> text in texts)
                SteamMatchmaking.AddRequestLobbyListStringFilter(text.Key, text.Value, ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            SteamMatchmaking.AddRequestLobbyListResultCountFilter(MaxResults);
            _found.Set(SteamMatchmaking.RequestLobbyList());
        }

        public void Join(ulong lobby, Action<ulong, string> whenJoined)
        {
            _joining = lobby;
            _whenJoined = whenJoined;
            _entered.Set(SteamMatchmaking.JoinLobby(new CSteamID(lobby)));
        }

        public void Leave(ulong lobby)
        {
            SteamMatchmaking.LeaveLobby(new CSteamID(lobby));
        }

        /// <summary>Asks for the texts of a lobby we aren't in. Changed says when they're here.</summary>
        public void Refresh(ulong lobby)
        {
            SteamMatchmaking.RequestLobbyData(new CSteamID(lobby));
        }

        public string Get(ulong lobby, string key)
        {
            return SteamMatchmaking.GetLobbyData(new CSteamID(lobby), key) ?? "";
        }

        /// <summary>Only the owner can.</summary>
        public bool Set(ulong lobby, string key, string text)
        {
            return SteamMatchmaking.SetLobbyData(new CSteamID(lobby), key, text);
        }

        /// <summary>A text from one of the people inside.</summary>
        public string GetFrom(ulong lobby, ulong person, string key)
        {
            return SteamMatchmaking.GetLobbyMemberData(new CSteamID(lobby), new CSteamID(person), key) ?? "";
        }

        public void SetMine(ulong lobby, string key, string text)
        {
            SteamMatchmaking.SetLobbyMemberData(new CSteamID(lobby), key, text);
        }

        /// <summary>How many are inside. Works for search results too, unlike PeopleIn.</summary>
        public int CountIn(ulong lobby)
        {
            return SteamMatchmaking.GetNumLobbyMembers(new CSteamID(lobby));
        }

        /// <summary>Everyone inside, by Steam's own word. Empty if we aren't.</summary>
        public List<ulong> PeopleIn(ulong lobby)
        {
            var people = new List<ulong>();
            int count = CountIn(lobby);
            for (int i = 0; i < count; i++)
            {
                ulong person = SteamMatchmaking.GetLobbyMemberByIndex(new CSteamID(lobby), i).m_SteamID;
                if (person != 0) people.Add(person);
            }
            return people;
        }

        /// <summary>By Steam's own word. 0 if we aren't inside.</summary>
        public ulong OwnerOf(ulong lobby)
        {
            return SteamMatchmaking.GetLobbyOwner(new CSteamID(lobby)).m_SteamID;
        }

        /// <summary>Steam tells the friend. False if we're offline.</summary>
        public bool Invite(ulong lobby, ulong friend)
        {
            return SteamMatchmaking.InviteUserToLobby(new CSteamID(lobby), new CSteamID(friend));
        }

        public void Dispose()
        {
            _created.Dispose();
            _found.Dispose();
            _entered.Dispose();
            _invited.Dispose();
            _joinRequested.Dispose();
            _dataChanged.Dispose();
            _peopleChanged.Dispose();
        }

        private void Tell(ulong friend, ulong lobby)
        {
            if (Invited != null) Invited(friend, lobby);
        }

        private void TellChanged(ulong lobby, bool exists)
        {
            if (Changed != null) Changed(lobby, exists);
        }

        private void OnCreated(LobbyCreated_t made, bool failed)
        {
            bool works = !failed && made.m_eResult == EResult.k_EResultOK;
            _whenMade(works ? made.m_ulSteamIDLobby : 0, works ? null : "Steam couldn't start the signal"
                + (failed ? "." : " (" + made.m_eResult + ")."));
        }

        private void OnFound(LobbyMatchList_t found, bool failed)
        {
            if (failed)
            {
                _whenFound(null);
                return;
            }
            var lobbies = new List<ulong>();
            for (int i = 0; i < found.m_nLobbiesMatching; i++) lobbies.Add(SteamMatchmaking.GetLobbyByIndex(i).m_SteamID);
            _whenFound(lobbies);
        }

        private void OnEntered(LobbyEnter_t entered, bool failed)
        {
            string problem = null;
            if (failed) problem = "Steam couldn't reach that signal.";
            else
            {
                switch ((EChatRoomEnterResponse)entered.m_EChatRoomEnterResponse)
                {
                    case EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess: break;
                    case EChatRoomEnterResponse.k_EChatRoomEnterResponseFull: problem = "That signal is full."; break;
                    case EChatRoomEnterResponse.k_EChatRoomEnterResponseDoesntExist: problem = "That signal has ended."; break;
                    default: problem = "You can't join that signal."; break;
                }
            }
            _whenJoined(_joining, problem);
        }
    }
}
