using System;
using System.Collections.Generic;

namespace QuasiTrade
{
    /// <summary>
    /// The stacks one player has asked for from the other's cargo. Asking moves nothing: only
    /// the owner can add an item to the trade. Works only while the owner shares their cargo.
    /// Knows nothing about the game's items, so the tests can run without the game.
    /// </summary>
    public sealed class TradeRequests<T> where T : class
    {
        /// <summary>Stops the other player from flooding the owner with requests.</summary>
        public const int Limit = 20;

        private readonly List<T> _items = new List<T>();

        public bool Shared { get; private set; }
        public int Count { get { return _items.Count; } }
        public bool Full { get { return _items.Count >= Limit; } }
        public IReadOnlyList<T> Items { get { return _items; } }

        /// <summary>Off until the owner turns it on. Turning it off forgets every request.</summary>
        public void Share(bool shared)
        {
            Shared = shared;
            if (!shared) _items.Clear();
        }

        public bool Ask(T item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            if (!Shared || Full || _items.Contains(item)) return false;
            _items.Add(item);
            return true;
        }

        /// <summary>Returns true if the item had been asked for.</summary>
        public bool Remove(T item)
        {
            return _items.Remove(item);
        }

        public bool Contains(T item)
        {
            return _items.Contains(item);
        }

        /// <summary>The stack asked for became part of another one, for example after sorting.</summary>
        public void Replace(T old, T replacement)
        {
            int index = _items.IndexOf(old);
            if (index < 0) return;
            if (replacement == null || _items.Contains(replacement)) _items.RemoveAt(index);
            else _items[index] = replacement;
        }
    }
}
