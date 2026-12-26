using System;
using System.Collections.Generic;
using Steamworks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace QuasiTrade
{
    /// <summary>
    /// Steam profile pictures. Steam keeps friends' pictures on this PC, so this sends nothing.
    /// </summary>
    internal static class SteamPictures
    {
        private const uint MaxSize = 256; // the ones we ask for are 64

        private sealed class Picture
        {
            public int Handle; // Steam gives a new one when the picture changes
            public Texture2D Texture;
        }

        private static readonly Dictionary<ulong, Picture> Pictures = new Dictionary<ulong, Picture>();
        private static bool _warned;

        /// <summary>
        /// The player's picture, or null if Steam doesn't have it (yet). Ask again later.
        /// It's upside down, because Steam starts at the top and Unity at the bottom.
        /// </summary>
        public static Texture2D Of(ulong id)
        {
            try
            {
                Picture picture;
                Pictures.TryGetValue(id, out picture);
                int handle = SteamFriends.GetMediumFriendAvatar(new CSteamID(id));
                if (handle <= 0) return picture == null ? null : picture.Texture;
                if (picture != null && picture.Handle == handle && picture.Texture != null) return picture.Texture;

                Texture2D texture = Load(handle);
                if (texture == null) return picture == null ? null : picture.Texture;
                if (picture != null && picture.Texture != null) Object.Destroy(picture.Texture);
                Pictures[id] = new Picture { Handle = handle, Texture = texture };
                return texture;
            }
            catch (Exception e)
            {
                if (!_warned) Debug.LogWarning("[QuasiTrade] Couldn't load Steam pictures: " + e.Message);
                _warned = true;
                return null;
            }
        }

        /// <summary>Our own picture, which the pretend friend borrows.</summary>
        public static Texture2D Mine()
        {
            try
            {
                return Of(SteamUser.GetSteamID().m_SteamID);
            }
            catch (InvalidOperationException)
            {
                return null; // Steam isn't running
            }
        }

        private static Texture2D Load(int handle)
        {
            uint width, height;
            if (!SteamUtils.GetImageSize(handle, out width, out height)) return null;
            if (width == 0 || height == 0 || width > MaxSize || height > MaxSize) return null;
            var pixels = new byte[width * height * 4];
            if (!SteamUtils.GetImageRGBA(handle, pixels, pixels.Length)) return null;

            var texture = new Texture2D((int)width, (int)height, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.LoadRawTextureData(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
