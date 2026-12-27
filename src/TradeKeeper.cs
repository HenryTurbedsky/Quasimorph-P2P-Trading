using System;
using System.Collections.Generic;
using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Keeps items for trade, open trades, invites and the trade signal going while the player does other things, and frames items for trade
    /// on the game's own cargo screens, so it's clear why they can't be used there.
    /// </summary>
    public sealed class TradeKeeper : MonoBehaviour
    {
        private sealed class Frames
        {
            public ItemGrid Grid;
            public readonly SlotMarkers Markers = new SlotMarkers();
        }

        private readonly Dictionary<ScreenWithShipCargo, Frames> _frames = new Dictionary<ScreenWithShipCargo, Frames>();

        private const int GoodbyeMilliseconds = 300;

        private int _swapsDrawn;
        private bool _cantFrame;
        private bool _keepsRunning, _ranInBackground;

        private void Awake()
        {
            Application.wantsToQuit += SayGoodbye;
        }

        private void OnDestroy()
        {
            Application.wantsToQuit -= SayGoodbye;
        }

        /// <summary>
        /// Tells everyone we're leaving, so their trades close right away. By the time of
        /// OnApplicationQuit the game may have shut down Steam already.
        /// </summary>
        private static bool SayGoodbye()
        {
            try
            {
                if (TradeSession.Any || Invites.Any)
                {
                    TradeSession.EndAll();
                    Invites.Clear();
                    System.Threading.Thread.Sleep(GoodbyeMilliseconds); // Steam sends in the background
                }
                Signals.Leave();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            return true; // never keep the game from closing
        }

        /// <summary>A minimised game may stand still, which looks to the others as if it closed.</summary>
        private void KeepRunning(bool needed)
        {
            if (needed == _keepsRunning) return;
            _keepsRunning = needed;
            if (needed) _ranInBackground = Application.runInBackground;
            Application.runInBackground = needed || _ranInBackground;
        }

        private static bool _inMenu;

        /// <summary>The player is on a mission. Stays the same while the game loads.</summary>
        public static bool OnMission { get; private set; }

        /// <summary>On the ship, and not on the way to or from a mission.</summary>
        public static bool OnShip
        {
            get
            {
                return SingletonMonoBehaviour<SpaceGameMode>.Instance != null && SingletonMonoBehaviour<DungeonGameMode>.Instance == null;
            }
        }

        /// <summary>The cargo of the save that's open. Null in the main menu, where the game still holds on to the last one.</summary>
        public static MagnumCargo Cargo
        {
            get { return _inMenu || SingletonMonoBehaviour<UI>.Instance == null ? null : UI.Resolve<MagnumCargo>(); }
        }

        /// <summary>Between the ship and a mission the game has neither for a while, so that isn't the main menu yet.</summary>
        private static bool Look()
        {
            bool ship = SingletonMonoBehaviour<SpaceGameMode>.Instance != null, mission = SingletonMonoBehaviour<DungeonGameMode>.Instance != null;
            if (ship || mission) OnMission = mission;
            if (ship || mission) _inMenu = false;
            else if (SingletonMonoBehaviour<UI>.Instance != null && UI.IsShowing<MainMenuScreen>())
            {
                _inMenu = true;
                OnMission = false;
            }
            return ship || mission;
        }

        /// <summary>The player closed their save, so there's nothing left to trade.</summary>
        private static void CloseEverything()
        {
            TradeSession.EndAll();
            Invites.Clear();
            Signals.Leave();
        }

        private void Update()
        {
            KeepRunning(TradeSession.Any || Invites.Any || Signals.Active);
            bool playing = Look();
            if (!playing && !TradeSession.Any && !Invites.Any && !Signals.Active && !Signals.Searching) return; // in the main menu, or still loading
            try
            {
                // The game keeps the same cargo through missions, and replaces it when a save loads.
                MagnumCargo cargo = Cargo;
                if (_inMenu && (TradeSession.Any || Invites.Any || Signals.Active)) CloseEverything();
                TradeNetwork.TellStatus(OnMission);
                if (playing) FollowPickups(cargo);
                if (playing) TradeItems.Tick(cargo);
                foreach (TradeSession trade in TradeSession.All) Follow(trade, cargo);
                if (Invites.Any) Invites.Tick(cargo);
                FollowSignal(cargo);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                TradeSession.EndAll(); // better no trade than one that doesn't follow the cargo
                Invites.Clear();
                Signals.Leave();
            }
        }

        /// <summary>A problem with an earlier trade must not end the open ones.</summary>
        private static void FollowPickups(MagnumCargo cargo)
        {
            try
            {
                Pickups.Tick(cargo);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        /// <summary>The same for the trade signal.</summary>
        private static void FollowSignal(MagnumCargo cargo)
        {
            try
            {
                Signals.Tick(cargo);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Signals.Leave();
            }
        }

        /// <summary>A problem in one trade must not end the others.</summary>
        private static void Follow(TradeSession trade, MagnumCargo cargo)
        {
            try
            {
                if (cargo == trade.MyCargo) trade.Tick();
                else trade.End();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                trade.End();
            }
        }

        private void LateUpdate()
        {
            if (_cantFrame || SingletonMonoBehaviour<UI>.Instance == null) return;
            try
            {
                foreach (ScreenWithShipCargo gone in new List<ScreenWithShipCargo>(_frames.Keys))
                    if (gone == null) _frames.Remove(gone); // the game destroyed it, frames and all
                var views = (Dictionary<Type, object>)TradeScreenBuilder.Read(SingletonMonoBehaviour<UI>.Instance, "_instantiatedViews");
                bool swapped = _swapsDrawn != TradeSession.Swaps && !UI.Drag.IsDragging;
                if (swapped) _swapsDrawn = TradeSession.Swaps;
                foreach (object view in views.Values)
                {
                    var screen = view as ScreenWithShipCargo;
                    if (screen == null || screen is TradeScreen || !screen.isActiveAndEnabled) continue;
                    if (swapped) screen.RefreshView(); // the cargo changed while it was open
                    Frames frames;
                    if (!_frames.TryGetValue(screen, out frames))
                        _frames[screen] = frames = new Frames { Grid = (ItemGrid)TradeScreenBuilder.Read(screen, "_cargoItemGrid") };
                    frames.Markers.Show(frames.Grid, item => TradeItems.IsLocked(item) ? SlotMarkers.Offered : (Color?)null);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                _cantFrame = true; // only the frames are lost. Items stay locked and trades go on
            }
        }
    }
}
