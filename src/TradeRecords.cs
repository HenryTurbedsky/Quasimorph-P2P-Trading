using System;
using System.IO;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// A text file with every trade we made, for players to read if something goes wrong. The mod
    /// itself never reads it.
    /// </summary>
    internal static class TradeRecords
    {
        private static string FilePath
        {
            get { return Path.Combine(Settings.Folder, "trades.txt"); }
        }

        public static void Add(string tradeId, string friend, string gave, string got)
        {
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  with " + friend
                    + "\r\n  gave: " + gave + "\r\n  got:  " + got + "\r\n  id:   " + tradeId + "\r\n");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't write down the trade: " + e.Message);
            }
        }
    }
}
