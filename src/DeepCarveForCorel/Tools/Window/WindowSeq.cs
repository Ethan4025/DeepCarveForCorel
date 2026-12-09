namespace DeepCarve.Corel.Tools
{
    /// <summary>The stale-edit guard: an edit typed for an older view never lands on what is selected now.</summary>
    internal static class WindowSeq
    {
        public const string StaleWords = "Selection changed; not applied";

        /// <summary>True when an edit sent with <paramref name="editSeq"/> is older than the newest view.</summary>
        public static bool Stale(long? editSeq, long viewSeq) => editSeq.HasValue && editSeq.Value < viewSeq;
    }
}
