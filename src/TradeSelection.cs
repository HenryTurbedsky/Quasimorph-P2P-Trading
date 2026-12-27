using System.Collections.Generic;
using System.Linq;

namespace QuasiTrade
{
    /// <summary>
    /// The items a player has put up for trade, and where each sits in their small grid. The order
    /// matters, because friends see it. Like an offer, it only points at items, which stay in the cargo.
    /// Knows nothing about the game's items, so the tests can run without the game.
    /// </summary>
    public sealed class TradeSelection<T> where T : class
    {
        public readonly int Columns, Rows;

        private readonly T[] _cells; // an item two cells wide is in both

        public TradeSelection(int columns, int rows)
        {
            Columns = columns;
            Rows = rows;
            _cells = new T[columns * rows];
        }

        public int Cells { get { return _cells.Length; } }
        public int UsedCells { get { return _cells.Count(item => item != null); } }

        /// <summary>From top left to bottom right.</summary>
        public List<T> Items { get { return _cells.Where((item, cell) => item != null && CellOf(item) == cell).ToList(); } }

        /// <summary>The item's first cell, or -1.</summary>
        public int CellOf(T item)
        {
            // By identity: two equal stacks are still two stacks.
            for (int i = 0; i < _cells.Length && item != null; i++)
                if (ReferenceEquals(_cells[i], item)) return i;
            return -1;
        }

        public bool Contains(T item)
        {
            return CellOf(item) >= 0;
        }

        /// <summary>Puts an item in the first free place. False if it's already here or there's no room.</summary>
        public bool Add(T item, int width)
        {
            if (item == null || Contains(item)) return false;
            for (int cell = 0; cell < _cells.Length; cell++)
                if (AddAt(item, width, cell)) return true;
            return false;
        }

        /// <summary>Puts an item in this place, if that's free.</summary>
        public bool AddAt(T item, int width, int cell)
        {
            if (item == null || Contains(item) || !Fits(width, cell)) return false;
            for (int i = 0; i < width; i++)
                if (_cells[cell + i] != null) return false;
            for (int i = 0; i < width; i++) _cells[cell + i] = item;
            return true;
        }

        public bool Remove(T item)
        {
            if (!Contains(item)) return false;
            for (int i = 0; i < _cells.Length; i++)
                if (ReferenceEquals(_cells[i], item)) _cells[i] = null;
            return true;
        }

        public void Clear()
        {
            System.Array.Clear(_cells, 0, _cells.Length);
        }

        /// <summary>
        /// Moves an item to another place. Whatever was there goes where the item came from, or to
        /// the first free place if it doesn't fit there. If that isn't possible, nothing changes.
        /// </summary>
        public bool Move(T item, int cell)
        {
            int from = CellOf(item);
            if (from < 0) return false;
            int width = WidthOf(item);
            if (cell % Columns + width > Columns) cell--; // dropped on the last column, but two wide
            if (cell == from || !Fits(width, cell)) return false;

            var before = (T[])_cells.Clone();
            var inTheWay = new List<T>();
            for (int i = 0; i < width; i++)
            {
                T other = _cells[cell + i];
                if (other != null && other != item && !inTheWay.Contains(other)) inTheWay.Add(other);
            }
            var widths = inTheWay.ConvertAll(WidthOf);
            Remove(item);
            foreach (T other in inTheWay) Remove(other);
            bool done = AddAt(item, width, cell);
            int next = from;
            for (int i = 0; i < inTheWay.Count && done; i++)
            {
                if (AddAt(inTheWay[i], widths[i], next)) next += widths[i];
                else done = Add(inTheWay[i], widths[i]);
            }
            if (!done) before.CopyTo(_cells, 0);
            return done;
        }

        private int WidthOf(T item)
        {
            return _cells.Count(other => ReferenceEquals(other, item));
        }

        private bool Fits(int width, int cell)
        {
            return width > 0 && cell >= 0 && cell < _cells.Length && cell % Columns + width <= Columns;
        }
    }
}
