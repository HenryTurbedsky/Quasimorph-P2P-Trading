using System;
using System.Collections.Generic;

namespace QuasiTrade
{
    /// <summary>
    /// What one player offers: which stacks, and how many from each. It only points at the items.
    /// They stay in the cargo, so losing the offer in a crash loses nothing.
    /// Knows nothing about the game's items, so the tests can run without the game.
    /// </summary>
    public sealed class TradeOffer<T> where T : class
    {
        /// <summary>Most stacks in one offer.</summary>
        public const int Limit = 20;

        private readonly List<T> _items = new List<T>();
        private readonly Dictionary<T, int> _counts = new Dictionary<T, int>();

        public bool Empty { get { return _items.Count == 0; } }
        public bool Full { get { return _items.Count >= Limit; } }

        /// <summary>In the order they were offered.</summary>
        public IReadOnlyList<T> Items { get { return _items; } }

        /// <summary>How many are offered from this stack.</summary>
        public int CountOf(T item)
        {
            int count;
            return _counts.TryGetValue(item, out count) ? count : 0;
        }

        /// <summary>Offers more from a stack that holds this many. Returns how many were added.</summary>
        public int Add(T item, int count, int stack)
        {
            int offered = CountOf(item);
            int added = Math.Min(count, stack - offered);
            if (added <= 0 || offered == 0 && Full) return 0;
            if (offered == 0) _items.Add(item);
            _counts[item] = offered + added;
            return added;
        }

        public void TakeBack(T item, int count)
        {
            int offered = CountOf(item);
            if (count <= 0 || offered == 0) return;
            if (count < offered)
            {
                _counts[item] = offered - count;
                return;
            }
            _counts.Remove(item);
            _items.Remove(item);
        }

        public void Clear()
        {
            _items.Clear();
            _counts.Clear();
        }

        /// <summary>
        /// Makes the offer match the cargo as it is now. If a stack shrank or is gone, for example
        /// because sorting joined it to another, the missing part comes from the other stacks given.
        /// What they can't cover is no longer offered. Returns true if the offer changed.
        /// </summary>
        /// <param name="stackNow">How many the stack holds now, or 0 if it can't be traded any more.</param>
        /// <param name="sameKind">Stacks in the cargo that are just as good as this one.</param>
        public bool Match(Func<T, int> stackNow, Func<T, IEnumerable<T>> sameKind)
        {
            bool changed = false;
            foreach (T item in _items.ToArray())
            {
                int missing = CountOf(item) - Math.Max(0, stackNow(item));
                if (missing <= 0) continue;
                changed = true;
                TakeBack(item, missing);
                foreach (T other in sameKind(item))
                {
                    if (missing == 0) break;
                    if (other != item) missing -= Add(other, missing, stackNow(other));
                }
            }
            return changed;
        }
    }
}
