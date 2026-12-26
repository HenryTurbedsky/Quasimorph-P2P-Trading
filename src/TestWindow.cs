using System;
using System.Collections.Generic;
using Steamworks;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>Plain test window. F8 opens and closes it. F9 opens the trade screen.</summary>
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
                _transport = new SteamTransport();
                _session = new HelloSession(_transport, Application.version,
                    () => Time.realtimeSinceStartup, SteamFriendList.NameOf, Report);
                Report("Ready. Signed in to Steam as " + SteamFriends.GetPersonaName() + ".");
            }
            catch (Exception e)
            {
                _transport = null;
                _session = null;
                if (_reportedNotReady) return;
                _reportedNotReady = true;
                Report("Waiting for Steam... (" + e.Message + ")");
            }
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
            else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F9)
            {
                e.Use();
                string problem = TradeScreen.Toggle();
                if (problem != null)
                {
                    Report(problem);
                    _open = true;
                }
            }
            if (_open) _rect = GUILayout.Window(WindowId, _rect, DrawWindow, "QuasiTrade connection test (F8)");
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
            if (Settings.TestMode)
                GUILayout.Label("TEST mode is on. On the ship, click Trade or press F9 to trade with a pretend friend.");
            foreach (string line in _lines) GUILayout.Label(line);
            GUI.DragWindow();
        }

        private void Report(string text)
        {
            Debug.Log("[QuasiTrade] " + text);
            _lines.Add(text);
            if (_lines.Count > MaxLines) _lines.RemoveAt(0);
        }

        private void OnDestroy()
        {
            if (_transport != null) _transport.Dispose();
        }
    }
}
