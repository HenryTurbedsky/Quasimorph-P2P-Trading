using System.Collections.Generic;

namespace QuasiTrade
{
    /// <summary>
    /// The same item can be offered in several trades, but only one may swap it. A trade claims all
    /// its items just before the swap, and holds them until the swap is made or called off.
    /// Knows nothing about the game's items, so the tests can run without the game.
    /// </summary>
    public sealed class ItemClaims<T> where T : class
    {
        private readonly Dictionary<T, object> _owners = new Dictionary<T, object>();

        /// <summary>
        /// Claims all of these, or none. What this trade had claimed before is let go first. False if
        /// another trade has one of them, which is then in "taken".
        /// </summary>
        public bool TryClaim(object trade, IEnumerable<T> items, out T taken)
        {
            Release(trade);
            taken = null;
            var wanted = new List<T>(items);
            foreach (T item in wanted)
            {
                if (!_owners.ContainsKey(item)) continue;
                taken = item;
                return false;
            }
            foreach (T item in wanted) _owners[item] = trade;
            return true;
        }

        public void Release(object trade)
        {
            foreach (T item in new List<T>(_owners.Keys))
                if (_owners[item] == trade) _owners.Remove(item);
        }

        /// <summary>The trade that's swapping this item, or null.</summary>
        public object OwnerOf(T item)
        {
            object owner;
            return _owners.TryGetValue(item, out owner) ? owner : null;
        }
    }
}
