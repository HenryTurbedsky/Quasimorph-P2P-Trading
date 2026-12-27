using System;
using System.Runtime.InteropServices;
using Steamworks;

namespace QuasiTrade
{
    /// <summary>
    /// Sends messages through Steam's own peer-to-peer network, using the Steam
    /// connection the game already has open. Only lets through who TradeNetwork allows.
    /// </summary>
    public sealed class SteamTransport : IPeerTransport, IDisposable
    {
        private const int Channel = 7421; // any fixed number, the same for both players
        private const int BatchSize = 16;

        private readonly Func<ulong, bool> _mayConnect, _mayDeliver;
        private readonly IntPtr[] _inbox = new IntPtr[BatchSize];
        private readonly Callback<SteamNetworkingMessagesSessionRequest_t> _onRequest;
        private readonly Callback<SteamNetworkingMessagesSessionFailed_t> _onFailed;

        public event Action<ulong, byte[]> Received;
        public event Action<ulong, string> Failed;

        /// <summary>Throws InvalidOperationException if Steam isn't ready yet.</summary>
        /// <param name="mayConnect">Whether to accept a connection from this player.</param>
        /// <param name="mayDeliver">Asked once for each message.</param>
        public SteamTransport(Func<ulong, bool> mayConnect, Func<ulong, bool> mayDeliver)
        {
            _mayConnect = mayConnect;
            _mayDeliver = mayDeliver;
            // Starts finding Steam relays early, so the first connection is quicker.
            SteamNetworkingUtils.InitRelayNetworkAccess();
            _onRequest = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(OnSessionRequest);
            _onFailed = Callback<SteamNetworkingMessagesSessionFailed_t>.Create(OnSessionFailed);
        }

        public string Send(ulong peer, byte[] data)
        {
            if (data.Length > Message.MaxBytes) return "message too large";
            SteamNetworkingIdentity identity = IdentityOf(peer);
            GCHandle pinned = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                EResult result = SteamNetworkingMessages.SendMessageToUser(ref identity,
                    pinned.AddrOfPinnedObject(), (uint)data.Length,
                    Constants.k_nSteamNetworkingSend_Reliable
                        | Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession,
                    Channel);
                return result == EResult.k_EResultOK ? null : result.ToString();
            }
            finally
            {
                pinned.Free();
            }
        }

        public void Close(ulong peer)
        {
            SteamNetworkingIdentity identity = IdentityOf(peer);
            SteamNetworkingMessages.CloseSessionWithUser(ref identity);
        }

        /// <summary>Call once per frame to collect new messages.</summary>
        public void Poll()
        {
            int count = SteamNetworkingMessages.ReceiveMessagesOnChannel(Channel, _inbox, BatchSize);
            for (int i = 0; i < count; i++)
            {
                ulong sender;
                byte[] data = null;
                try
                {
                    var message = (SteamNetworkingMessage_t)Marshal.PtrToStructure(
                        _inbox[i], typeof(SteamNetworkingMessage_t));
                    sender = message.m_identityPeer.GetSteamID64();
                    if (message.m_cbSize > 0 && message.m_cbSize <= Message.MaxBytes)
                    {
                        data = new byte[message.m_cbSize];
                        Marshal.Copy(message.m_pData, data, 0, data.Length);
                    }
                }
                finally
                {
                    SteamNetworkingMessage_t.Release(_inbox[i]);
                    _inbox[i] = IntPtr.Zero;
                }

                if (data != null && _mayDeliver(sender) && Received != null) Received(sender, data);
            }
        }

        public void Dispose()
        {
            _onRequest.Dispose();
            _onFailed.Dispose();
        }

        private void OnSessionRequest(SteamNetworkingMessagesSessionRequest_t request)
        {
            SteamNetworkingIdentity identity = request.m_identityRemote;
            if (_mayConnect(identity.GetSteamID64()))
                SteamNetworkingMessages.AcceptSessionWithUser(ref identity);
            else
                SteamNetworkingMessages.CloseSessionWithUser(ref identity);
        }

        private void OnSessionFailed(SteamNetworkingMessagesSessionFailed_t failure)
        {
            SteamNetworkingIdentity identity = failure.m_info.m_identityRemote;
            if (Failed != null)
                Failed(identity.GetSteamID64(), "Steam code " + failure.m_info.m_eEndReason
                    + ", state " + failure.m_info.m_eState + ". " + failure.m_info.m_szEndDebug);
        }

        private static SteamNetworkingIdentity IdentityOf(ulong peer)
        {
            var identity = new SteamNetworkingIdentity();
            identity.SetSteamID64(peer);
            return identity;
        }
    }
}
