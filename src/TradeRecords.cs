using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// A text file with every real trade we made. If the other game asks what happened to a trade
    /// after ours was closed, the answer is in here. Players can read it too, if something goes wrong.
    /// </summary>
    internal static class TradeRecords
    {
        private static readonly HashSet<string> _made = new HashSet<string>(); // in case the file can't be written

        private static string FilePath
        {
            get { return Path.Combine(Settings.Folder, "trades.txt"); }
        }

        public static void Add(string tradeId, string friend, string gave, string got)
        {
            _made.Add(tradeId);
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

        public static bool Contains(string tradeId)
        {
            if (_made.Contains(tradeId)) return true;
            try
            {
                return File.Exists(FilePath) && File.ReadAllText(FilePath).Contains(tradeId);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuasiTrade] Couldn't read the trade records: " + e.Message);
                return false;
            }
        }
    }
}
