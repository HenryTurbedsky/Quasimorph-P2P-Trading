using System;

namespace QuasiTrade
{
    /// <summary>
    /// Sends and receives raw messages. SteamTransport is the only one so far.
    /// </summary>
    public interface IPeerTransport
    {
        /// <summary>Raised once per received message: sender's SteamID, message bytes.</summary>
        event Action<ulong, byte[]> Received;

        /// <summary>Raised when Steam reports that the link to a player failed.</summary>
        event Action<ulong, string> Failed;

        /// <summary>Returns null if the message was queued, or the reason it was not.</summary>
        string Send(ulong peer, byte[] data);
    }
}
