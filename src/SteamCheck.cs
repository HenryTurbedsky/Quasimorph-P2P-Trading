using System;
using Steamworks;

namespace QuasiTrade
{
    /// <summary>
    /// Tests as much of Steam as one player can: whether this game may use Steam's network, whether
    /// our messages survive a round trip to ourselves, and whether a public room can be made and
    /// found. It can't show that two players reach each other. That still needs two players.
    /// </summary>
    internal sealed class SteamCheck : IDisposable
    {
        private const string RoomKey = "quasitrade";
        private const int RoomPlaces = 2; // Steam doesn't list full rooms, so one more than us
        private const double GiveUpSeconds = 30;
        private const double SearchEverySeconds = 3; // Steam needs a moment to list a new room
        private const int MaxSearches = 4;

        private enum Step
        {
            Idle,
            Network,
            Hello,
            MakeRoom,
            FindRoom
        }

        private readonly HelloSession _hello;
        private readonly Func<double> _clock;
        private readonly Action<string> _report;
        private readonly CallResult<LobbyCreated_t> _onMade;
        private readonly CallResult<LobbyMatchList_t> _onFound;
        private readonly string _roomTag = "test " + Guid.NewGuid().ToString("N"); // so we only find our own
        private Step _step;
        private double _stepStarted, _nextSearch;
        private int _searches;
        private bool _searching;
        private CSteamID _room;

        public SteamCheck(HelloSession hello, Func<double> clock, Action<string> report)
        {
            _hello = hello;
            _clock = clock;
            _report = report;
            _onMade = CallResult<LobbyCreated_t>.Create(RoomMade);
            _onFound = CallResult<LobbyMatchList_t>.Create(RoomsFound);
        }

        public bool Running { get { return _step != Step.Idle; } }

        public void Start()
        {
            if (Running) return;
            _report("Test 1 of 3: Steam's network...");
            SteamNetworkingUtils.InitRelayNetworkAccess();
            SteamNetworkingSockets.InitAuthentication();
            Begin(Step.Network);
        }

        /// <summary>Call every frame.</summary>
        public void Tick()
        {
            switch (_step)
            {
                case Step.Network:
                    CheckNetwork();
                    break;
                case Step.Hello:
                    if (!_hello.IsWaitingFor(Me)) MakeRoom(); // it reports the result itself
                    break;
                case Step.MakeRoom:
                    if (TookTooLong) Finish("FAILED: Steam didn't answer when asked for a room.");
                    break;
                case Step.FindRoom:
                    if (TookTooLong) Finish("FAILED: Steam didn't answer the search.");
                    else if (!_searching && _clock() >= _nextSearch) Search();
                    break;
            }
        }

        private static ulong Me { get { return SteamUser.GetSteamID().m_SteamID; } }

        private bool TookTooLong { get { return _clock() - _stepStarted > GiveUpSeconds; } }

        private void Begin(Step step)
        {
            _step = step;
            _stepStarted = _clock();
        }

        private void CheckNetwork()
        {
            SteamNetAuthenticationStatus_t permission;
            SteamRelayNetworkStatus_t relays;
            ESteamNetworkingAvailability allowed = SteamNetworkingSockets.GetAuthenticationStatus(out permission);
            ESteamNetworkingAvailability reached = SteamNetworkingUtils.GetRelayNetworkStatus(out relays);
            bool bothAnswered = HasAnswer(allowed) && HasAnswer(reached);
            if (!bothAnswered && !TookTooLong) return;
            _report(Result(allowed, "Steam lets this game connect players", permission.m_debugMsg));
            _report(Result(reached, "Steam's relay servers can be reached", relays.m_debugMsg));

            _report("Test 2 of 3: sending a message to yourself...");
            Begin(Step.Hello);
            _hello.SayHello(Me);
        }

        private static bool HasAnswer(ESteamNetworkingAvailability status)
        {
            return status == ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Current
                || status == ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Failed
                || status == ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_CannotTry;
        }

        private static string Result(ESteamNetworkingAvailability status, string what, string details)
        {
            return status == ESteamNetworkingAvailability.k_ESteamNetworkingAvailability_Current
                ? "OK: " + what + "."
                : "FAILED: " + what + ". Steam says: " + details + " (" + (int)status + ")";
        }

        private void MakeRoom()
        {
            _report("Test 3 of 3: making a public room...");
            Begin(Step.MakeRoom);
            _onMade.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypePublic, RoomPlaces));
        }

        private void RoomMade(LobbyCreated_t made, bool failed)
        {
            bool works = !failed && made.m_eResult == EResult.k_EResultOK;
            var room = new CSteamID(made.m_ulSteamIDLobby);
            if (_step != Step.MakeRoom)
            {
                if (works) SteamMatchmaking.LeaveLobby(room); // came after we gave up
                return;
            }
            if (!works)
            {
                Finish("FAILED: Steam couldn't make a room: " + (failed ? "no connection" : made.m_eResult.ToString()));
                return;
            }
            _room = room;
            if (!SteamMatchmaking.SetLobbyData(_room, RoomKey, _roomTag))
            {
                Finish("FAILED: the room was made, but couldn't be labelled.");
                return;
            }
            _report("OK: made a public room. Searching for it...");
            _searches = 0;
            _nextSearch = _clock() + SearchEverySeconds;
            Begin(Step.FindRoom);
        }

        private void Search()
        {
            _searches++;
            _searching = true;
            _stepStarted = _clock(); // each search gets the full time
            SteamMatchmaking.AddRequestLobbyListStringFilter(RoomKey, _roomTag, ELobbyComparison.k_ELobbyComparisonEqual);
            _onFound.Set(SteamMatchmaking.RequestLobbyList());
        }

        private void RoomsFound(LobbyMatchList_t found, bool failed)
        {
            _searching = false;
            if (_step != Step.FindRoom) return;
            for (int i = 0; !failed && i < found.m_nLobbiesMatching; i++)
            {
                if (SteamMatchmaking.GetLobbyByIndex(i) != _room) continue;
                Finish("OK: Steam's public search found the room.");
                return;
            }
            _nextSearch = _clock() + SearchEverySeconds;
            if (_searches < MaxSearches) return;
            Finish(failed
                ? "FAILED: the search didn't work."
                : "NOT SURE: the search worked but didn't list our room. Steam may leave out your own.");
        }

        private void Finish(string result)
        {
            _report(result);
            LeaveRoom();
            _step = Step.Idle;
            _searching = false;
            _report("Done, and the room is closed. Reaching a friend still needs two players.");
        }

        private void LeaveRoom()
        {
            if (_room != CSteamID.Nil) SteamMatchmaking.LeaveLobby(_room);
            _room = CSteamID.Nil;
        }

        public void Dispose()
        {
            LeaveRoom();
            _onMade.Dispose();
            _onFound.Dispose();
        }
    }
}
