using System;
using System.Collections.Generic;
using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// Keeps the open trade and invites going while the player does other things, and frames offered items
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

        private void Update()
        {
            TradeSession trade = TradeSession.Current;
            if (trade == null && !Invites.Any) return;
            try
            {
                // The game keeps the same cargo through missions, and replaces it when a save loads.
                MagnumCargo cargo = SingletonMonoBehaviour<UI>.Instance == null ? null : UI.Resolve<MagnumCargo>();
                if (trade != null)
                {
                    if (cargo == trade.MyCargo) trade.Tick();
                    else TradeSession.End();
                }
                if (Invites.Any) Invites.Tick(cargo);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                TradeSession.End(); // better no trade than one that doesn't follow the cargo
                Invites.Clear();
            }
        }

        private void LateUpdate()
        {
            if (SingletonMonoBehaviour<UI>.Instance == null) return;
            try
            {
                foreach (ScreenWithShipCargo gone in new List<ScreenWithShipCargo>(_frames.Keys))
                    if (gone == null) _frames.Remove(gone); // the game destroyed it, frames and all
                var views = (Dictionary<Type, object>)TradeScreenBuilder.Read(SingletonMonoBehaviour<UI>.Instance, "_instantiatedViews");
                foreach (object view in views.Values)
                {
                    var screen = view as ScreenWithShipCargo;
                    if (screen == null || screen is TradeScreen || !screen.isActiveAndEnabled) continue;
                    Frames frames;
                    if (!_frames.TryGetValue(screen, out frames))
                        _frames[screen] = frames = new Frames { Grid = (ItemGrid)TradeScreenBuilder.Read(screen, "_cargoItemGrid") };
                    frames.Markers.Show(frames.Grid, item => TradeSession.IsReserved(item) ? SlotMarkers.Offered : (Color?)null);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                enabled = false; // only the frames are lost; items stay reserved
            }
        }
    }
}
