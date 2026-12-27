using System;
using System.Collections.Generic;

namespace QuasiTrade
{
    /// <summary>
    /// Takes some items out of lists for a moment and puts them back where they were. What was removed
    /// from or added to the lists in between stays that way.
    /// Knows nothing about the game's items, so the tests can run without the game.
    /// </summary>
    public sealed class HiddenItems<T> where T : class
    {
        private struct Before
        {
            public List<T> List;
            public List<T> All;
            public HashSet<T> Hidden;
        }

        private List<Before> _before; // null while nothing is hidden

        /// <summary>True if the caller must call Restore. False if there's nothing to hide, or it's hidden already.</summary>
        public bool Hide(IEnumerable<List<T>> lists, Predicate<T> shouldHide)
        {
            if (_before != null) return false;
            var before = new List<Before>();
            foreach (List<T> list in lists)
            {
                var hidden = new HashSet<T>(list.FindAll(shouldHide));
                if (hidden.Count > 0) before.Add(new Before { List = list, All = new List<T>(list), Hidden = hidden });
            }
            if (before.Count == 0) return false;
            _before = before;
            foreach (Before entry in before) entry.List.RemoveAll(entry.Hidden.Contains);
            return true;
        }

        public void Restore()
        {
            if (_before == null) return;
            foreach (Before entry in _before)
            {
                var now = new HashSet<T>(entry.List);
                var known = new HashSet<T>(entry.All);
                List<T> added = entry.List.FindAll(item => !known.Contains(item));
                entry.List.Clear();
                entry.List.AddRange(entry.All.FindAll(item => entry.Hidden.Contains(item) || now.Contains(item)));
                entry.List.AddRange(added);
            }
            _before = null;
        }
    }
}
