using System.Collections.Generic;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The views the host posted lately (seq -> selection key), for the stale-edit guard: an edit typed for an older view
    /// is refused only when that view showed other shapes than the newest one. Pure.
    /// </summary>
    internal sealed class WindowSeqBook
    {
        private readonly Dictionary<long, string> _keys = new Dictionary<long, string>();
        private readonly Dictionary<long, string> _shapes = new Dictionary<long, string>();
        private readonly Queue<long> _order = new Queue<long>();
        public const int Keep = 64;

        public long Newest { get; private set; } = -1;
        public string NewestKey { get; private set; }

        public void Add(long seq, string key)
        {
            if (_keys.ContainsKey(seq)) { _keys[seq] = key; }
            else
            {
                _keys[seq] = key;
                _order.Enqueue(seq);
                while (_order.Count > Keep) { var old = _order.Dequeue(); _keys.Remove(old); _shapes.Remove(old); }
            }
            if (seq >= Newest) { Newest = seq; NewestKey = key; }
        }

        /// <summary>True when an edit sent for <paramref name="seq"/> must be refused ("Selection changed; not applied").</summary>
        public bool Stale(long? seq)
        {
            if (!seq.HasValue || Newest < 0) return false;
            if (!WindowSeq.Stale(seq, Newest)) return false;   // not older than the newest view
            return !_keys.TryGetValue(seq.Value, out var key) || key != NewestKey;
        }

        /// <summary>The shapes view <paramref name="seq"/> showed, as WindowRead.ShapesKey read them when it was made.</summary>
        public void AddShapes(long seq, string shapesKey)
        {
            if (_keys.ContainsKey(seq)) _shapes[seq] = shapesKey;
        }

        /// <summary>
        /// The guard checked against the drawing itself: true when an edit sent for <paramref name="seq"/> must be refused
        /// because the shapes selected NOW (<paramref name="liveShapesKey"/>) are not the ones that view showed. This
        /// catches a click on another shape that the window has not refreshed for yet (a box commits on blur, before the
        /// 120 ms refresh comes).
        /// </summary>
        public bool StaleLive(long? seq, string liveShapesKey)
        {
            if (Stale(seq)) return true;
            if (!seq.HasValue || Newest < 0 || liveShapesKey == null) return false;
            if (!_shapes.TryGetValue(seq.Value, out var then)) return !_keys.ContainsKey(seq.Value);
            return then != liveShapesKey;
        }
    }
}
