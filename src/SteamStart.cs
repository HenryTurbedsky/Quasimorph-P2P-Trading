using System;
using Steamworks;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Connects trades and trade signals to Steam as soon as the game has signed in, and
    /// collects new messages every frame.
    /// </summary>
    public sealed class SteamStart : MonoBehaviour
    {
        private const float RetrySeconds = 5f;

        private SteamTransport _transport;
        private SteamLobbies _lobbies;
        private float _nextTry;
        private bool _ready, _saidWaiting;

        private void Update()
        {
            if (!_ready)
            {
                if (Time.realtimeSinceStartup < _nextTry) return;
                _nextTry = Time.realtimeSinceStartup + RetrySeconds;
                TryStart();
                return;
            }
            try
            {
                _transport.Poll();
            }
            catch (Exception e)
            {
                Debug.LogError("[QuasiTrade] Trading stopped after an error. Restart the game to try again.");
                Debug.LogException(e);
                enabled = false;
            }
        }

        private void TryStart()
        {
            try
            {
                ulong me = SteamUser.GetSteamID().m_SteamID; // throws if Steam isn't ready
                if (_transport == null) _transport = new SteamTransport(TradeNetwork.MayConnect, TradeNetwork.MayDeliver);
                if (_lobbies == null) _lobbies = new SteamLobbies();
                TradeNetwork.Start(_transport, me);
                Signals.Connect(_lobbies);
                _ready = true;
                Debug.Log("[QuasiTrade] Connected to Steam.");
            }
            catch (Exception e)
            {
                if (_saidWaiting) return;
                _saidWaiting = true;
                Debug.Log("[QuasiTrade] Waiting for Steam... (" + e.Message + ")");
            }
        }

        private void OnDestroy()
        {
            Signals.Leave();
            if (_lobbies != null) _lobbies.Dispose();
            if (_transport != null) _transport.Dispose();
        }
    }
}
