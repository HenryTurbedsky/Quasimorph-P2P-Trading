using UnityEngine;
using UnityEngine.UI;

namespace QuasiTrade
{
    /// <summary>The star beside an offer: filled and yellow once that player accepted, only a dim outline until then.</summary>
    internal sealed class ReadyStar
    {
        private static readonly string[] Shape =
        {
            "......#......",
            "......#......",
            ".....###.....",
            ".....###.....",
            "#############",
            ".###########.",
            "..#########..",
            "...#######...",
            "...#######...",
            "..#########..",
            "..####.####..",
            ".###.....###.",
            ".#.........#."
        };
        private static readonly Color Ready = SlotMarkers.AskedFor, NotReady = new Color(0.25f, 0.48f, 0.42f);
        private static Sprite _filled, _outline;

        private readonly Image _image;

        public ReadyStar(TradeScreenBuilder builder, float x, float top, float size)
        {
            _image = builder.AddSmallIcon(x, top, size);
        }

        public void Show(bool visible, bool ready)
        {
            if (_filled == null) _filled = Draw(false);
            if (_outline == null) _outline = Draw(true);
            TradeScreenBuilder.SetIcon(_image, visible ? ready ? _filled : _outline : null);
            _image.color = ready ? Ready : NotReady;
        }

        private static Sprite Draw(bool outline)
        {
            int size = Shape.Length;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, // sharp pixels, like the game's own pictures
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            for (int row = 0; row < size; row++)
                for (int column = 0; column < size; column++)
                {
                    bool inside = Has(row - 1, column) && Has(row + 1, column) && Has(row, column - 1) && Has(row, column + 1);
                    bool on = Has(row, column) && !(outline && inside);
                    texture.SetPixel(column, size - 1 - row, on ? Color.white : Color.clear);
                }
            texture.Apply();
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static bool Has(int row, int column)
        {
            return row >= 0 && row < Shape.Length && column >= 0 && column < Shape.Length && Shape[row][column] == '#';
        }
    }
}
