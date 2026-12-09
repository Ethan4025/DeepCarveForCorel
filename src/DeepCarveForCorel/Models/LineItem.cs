namespace DeepCarve.Corel.Models
{
    /// <summary>
    /// A single piece of an order (tablet, base, granite vase, ...). Each piece has its own spec.
    /// Identity = Order-ID + item number, e.g. "0002-26-0052-2".
    /// </summary>
    public class LineItem
    {
        public string OrderId { get; set; }            // "0002-26-0052"
        public int ItemNumber { get; set; }            // 1, 2, 3 ...
        public string ItemId => $"{OrderId}-{ItemNumber}";

        public string PieceType { get; set; }          // "Tablet", "Base", "Granite Vase" ...

        // Each piece carries its own spec.
        public double WidthInches { get; set; }
        public double HeightInches { get; set; }
        public double ThicknessInches { get; set; }
        public string Granite { get; set; }            // e.g. "Blue Pearl"
        public string Finishing { get; set; }          // e.g. "Polish", "Sanded", "Rock Pitching"

        // Services ordered for this piece, and how many plot files it needs. Both come from DeepCarve
        // (the rule "service X on item type Y needs a second plot file" is set there).
        public System.Collections.Generic.List<string> Services { get; set; }
        public int PlotFilesRequired { get; set; } = 1;

        // Production / proof state for this piece.
        public string ProductionStage { get; set; }    // e.g. "Plotting"
        public string ProofStatus { get; set; }        // Draft / Pending / Approved ...
    }
}
