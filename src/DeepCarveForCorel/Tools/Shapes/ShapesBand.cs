namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// What is left of the old band builder ("Band section box" and "Build band", 2026-12-04 to 2026-12-14). It was
    /// retired by docs\BandBuilder-Plan.md (B1 and B5 step 10, 2026-12-14): it never drew a sunk strip, PowerClipped its
    /// tiles (so the 3D proof never saw them), left seams and kinks, and linked its box by StaticID. Bands are made in the
    /// Band window now (Tools\Bands: BandWindow, BandDraw).
    ///
    /// Kept: the tag names, so an old band in a drawing is still known (it is never taken for a stone or section art, its
    /// tag is still left out where tags are copied, FillsRelief and ToolKit, and picking it with Band says
    /// <see cref="BandWindow.OldBandWords"/>), and the "Band sections" layer's name (PlotDraw leaves the layer off every
    /// plot; the new section frames live on it too).
    /// </summary>
    internal static class ShapesBand
    {
        /// <summary>An old band section box ("1").</summary>
        public const string BoxTag = "DeepCarveBandBox";
        /// <summary>An old band (a PowerClip of tiles; JSON options).</summary>
        public const string BandTag = "DeepCarveBand";

        /// <summary>The layer section frames and the sections drawn in them are kept on: seen and edited on screen, never
        /// printed (so not on proofs). The shapes are also tagged "omit" so plot pages and cut files leave them out.</summary>
        public const string SectionsLayerName = "Band sections";
    }
}
