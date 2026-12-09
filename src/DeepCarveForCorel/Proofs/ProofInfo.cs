using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Corel.Interop.VGCore;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Models;
using DeepCarve.Corel.Tools;

namespace DeepCarve.Corel.Proofs
{
    /// <summary>What the proof info bar lists. Built by <see cref="ProofInfoBar.Gather"/>.</summary>
    public sealed class ProofInfo
    {
        public string OrderId;
        public string FamilyName;
        public string Organization;
        public int Version;
        public DateTime Date = DateTime.Now;
        public string Designer;                         // the signed-in user's name; null: left off
        public List<string> Granites = new List<string>();
        public List<string> Pieces = new List<string>();      // "1  Tablet  2'0" × 1'0" × 0'6"  ·  Polish"
        public List<string> Engraving = new List<string>();
        public List<string> Services = new List<string>();
        public string Notes;
        public string AddOnVersion;
        /// <summary>Proof versions of the order saved before this one (0 = this is the first design); -1 when not known.</summary>
        public int Revision = -1;
        /// <summary>Each granite piece measured in the drawing: "Tablet  3'0" × 0'6" × 2'0"" (width × thickness × height).</summary>
        public List<string> Sizes = new List<string>();
        public string SizesLabel = "Sizes · W × T × H";
        /// <summary>"4'2"": the overall rise of the stacked pieces, or null.</summary>
        public string Rise;
        /// <summary>Letters per piece: "Tablet 48" (only when the setting is on and a counter is built in).</summary>
        public List<string> Letters = new List<string>();
        /// <summary>
        /// The granite table the bar draws (owner, 2026-12-06): one row per granite piece, then a last "Whole order" row for
        /// what belongs to no one piece (engraving marked in artwork that is not on a piece) when there is more than one row.
        /// It replaces the granite, sizes, pieces, engraving and services lines above, which are still filled for other uses.
        /// </summary>
        public List<GraniteRow> Table = new List<GraniteRow>();
        /// <summary>The overall rise of stacked pieces in inches (with <see cref="Rise"/>), or null.</summary>
        public double? RiseInches;
        /// <summary>The pieces measured in the drawing, for the table.</summary>
        internal List<MeasuredPiece> Measured = new List<MeasuredPiece>();
    }

    /// <summary>One row of the proof info bar's granite table.</summary>
    public sealed class GraniteRow
    {
        /// <summary>"Jet Black", or null.</summary>
        public string Color;
        /// <summary>"24 × 8 × 24": width × thickness × height in inches (thickness left out when not known), or null.</summary>
        public string Size;
        /// <summary>"Tablet" (drawn bold under the size); "Whole order" for the last row.</summary>
        public string Item;
        /// <summary>The piece's finishes and services, one per line ("Serp Top – Polish (Top)", "Laser Etching – Corner Artwork").</summary>
        public List<string> Finishing = new List<string>();
        /// <summary>The "Whole order" row (not one piece).</summary>
        public bool WholeOrder;
    }

    /// <summary>A granite piece measured in the drawing (inches), with what is marked on it.</summary>
    internal sealed class MeasuredPiece
    {
        public string Label;                 // "Tablet", "Vase 1"
        public string Name;                  // the survey's name ("Tablet"), for matching the order's piece type
        public string Granite;
        public double W, H;
        public double? T;
        public List<string> Faces = new List<string>();       // Shape Builder finishes on this piece: "Polish (Top)", "Serp Top – Polish (Top)"
        public List<string> Engraving = new List<string>();   // engraving types, paints and finish swatches on the piece
    }
}
