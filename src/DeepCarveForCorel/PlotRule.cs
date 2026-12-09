namespace DeepCarve.Corel
{
    /// <summary>
    /// A rule set in DeepCarve: a service on an item type that needs more than one plot file.
    /// Arrives with the order data; the add-on only shows it.
    /// </summary>
    public sealed class PlotRule
    {
        public string PieceType { get; set; }
        public string Service { get; set; }
        public int PlotFiles { get; set; }
    }
}
