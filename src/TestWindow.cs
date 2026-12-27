using System;
using System.Collections.Generic;
using MGSC;
using Steamworks;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>Plain test window. F8 opens and closes it.</summary>
    public sealed class TestWindow : MonoBehaviour
    {
        private const int WindowId = 742101;
        private const int MaxLines = 12;
        private const float RetrySeconds = 5f;
        private const float RefreshSeconds = 5f;

        private readonly List<string> _lines = new List<string>();
        private List<SteamFriend> _friends = new List<SteamFriend>();
        private SteamTransport _transport;
        private HelloSession _session;
        private SteamCheck _check;
        private SteamLobbies _lobbies;
        private Rect _rect = new Rect(40, 40, 460, 420);
        private Vector2 _scroll;
        private bool _open;
        private float _nextTry;
        private float _nextRefresh;
        private bool _reportedNotReady;

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (_session == null)
            {
                if (now >= _nextTry)
                {
                    _nextTry = now + RetrySeconds;
                    TryStart();
                }
                return;
            }

            try
            {
                _transport.Poll();
                _session.Tick();
                _check.Tick();
                if (_open && now >= _nextRefresh)
                {
                    _nextRefresh = now + RefreshSeconds;
                    _friends = SteamFriendList.Playing();
                }
            }
            catch (Exception e)
            {
                Report("Stopped after an error. Restart the game to try again. " + e.Message);
                Debug.LogException(e);
                enabled = false;
            }
        }

        private void TryStart()
        {
            try
            {
                _transport = new SteamTransport(TradeNetwork.MayConnect, TradeNetwork.MayDeliver);
                _session = new HelloSession(_transport, Application.version,
                    () => Time.realtimeSinceStartup, NameOf, Report,
                    peer => peer == TradeNetwork.Me || SteamFriendList.IsFriend(peer));
                TradeNetwork.Start(_transport, SteamUser.GetSteamID().m_SteamID);
                _lobbies = new SteamLobbies();
                Signals.Connect(_lobbies);
                _check = new SteamCheck(_session, () => Time.realtimeSinceStartup, Report);
                Report("Ready. Signed in to Steam as " + SteamFriends.GetPersonaName() + ".");
            }
            catch (Exception e)
            {
                _transport = null;
                _session = null;
                _check = null;
                if (_reportedNotReady) return;
                _reportedNotReady = true;
                Report("Waiting for Steam... (" + e.Message + ")");
            }
        }

        private static string NameOf(ulong id)
        {
            // From SteamCheck. It mustn't look as if a friend answered.
            return id == SteamUser.GetSteamID().m_SteamID ? "your own game" : SteamFriendList.NameOf(id);
        }

        private void OnGUI()
        {
            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F8)
            {
                _open = !_open;
                _nextRefresh = 0;
                e.Use();
            }
            if (_open) _rect = GUILayout.Window(WindowId, _rect, DrawWindow, "Trade with Players: connection test (F8)");
        }

        private void DrawWindow(int id)
        {
            GUILayout.Label("Steam friends playing Quasimorph right now:");
            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(130));
            if (_friends.Count == 0) GUILayout.Label("None yet. This list updates every few seconds.");
            foreach (SteamFriend friend in _friends)
            {
                bool waiting = _session != null && _session.IsWaitingFor(friend.Id);
                GUI.enabled = _session != null && !waiting;
                if (GUILayout.Button(waiting ? "Waiting for " + friend.Name + "..." : "Say hello to " + friend.Name))
                    _session.SayHello(friend.Id);
                GUI.enabled = true;
            }
            GUILayout.EndScrollView();
            GUI.enabled = _check != null && !_check.Running;
            if (GUILayout.Button("Test Steam on my own (opens a public room for a few seconds)")) _check.Start();
            GUI.enabled = true;
            if (GUILayout.Button("Check which of my items can be traded (moves nothing)")) CheckItems();
            foreach (string line in _lines) GUILayout.Label(line);
            GUI.DragWindow();
        }

        /// <summary>Tries every stack in the ship cargo the way a real trade would. Load a save first.</summary>
        private void CheckItems()
        {
            try
            {
                var cargo = UI.Resolve<MagnumCargo>();
                if (cargo == null)
                {
                    Report("Load a save first.");
                    return;
                }
                int stacks = 0;
                var problems = new HashSet<string>();
                foreach (ItemStorage tab in new List<ItemStorage>(cargo.ShipCargo) { cargo.FridgeStorage })
                {
                    foreach (BasePickupItem item in tab.Items)
                    {
                        stacks++;
                        string problem = StackCodec.WhyNot(item, item.StackCount);
                        if (problem != null && problems.Add(item.Id + ": " + problem))
                            Debug.Log("[QuasiTrade] " + item.Id + ": " + problem);
                    }
                }
                Report("Checked " + stacks + " stacks. " + (problems.Count == 0
                    ? "All of them can be traded."
                    : problems.Count + " kinds can't be traded. The game log says why."));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Report("The check failed: " + e.Message);
            }
        }

        private void Report(string text)
        {
            Debug.Log("[QuasiTrade] " + text);
            _lines.Add(text);
            if (_lines.Count > MaxLines) _lines.RemoveAt(0);
        }

        private void OnDestroy()
        {
            if (_check != null) _check.Dispose();
            Signals.Leave();
            if (_lobbies != null) _lobbies.Dispose();
            if (_transport != null) _transport.Dispose();
        }
    }
}
