using System;

namespace QuasiTrade
{
    /// <summary>
    /// Sends and receives raw messages. The game uses SteamTransport;
    /// tests use a fake one, so the logic can be checked without Steam.
    /// </summary>
    public interface IPeerTransport
    {
        /// <summary>Raised once per received message: sender's SteamID, message bytes.</summary>
        event Action<ulong, byte[]> Received;

        /// <summary>Raised when Steam reports that the link to a player failed.</summary>
        event Action<ulong, string> Failed;

        /// <summary>Returns null if the message was queued, or the reason it was not.</summary>
        string Send(ulong peer, byte[] data);

        void Close(ulong peer);
    }
}
