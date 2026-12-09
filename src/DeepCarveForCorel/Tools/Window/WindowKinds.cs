using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// One selected shape as plain facts (no COM): what the DeepCarve window needs to decide which view to show. Built by
    /// WindowRead from the drawing; built by hand in the self-test.
    /// </summary>
    internal sealed class ShapeFacts
    {
        /// <summary>"curve", "rect", "ellipse", "polygon", "text", "group", "bitmap", "powerclip", "ole", "other".</summary>
        public string Type = "curve";
        /// <summary>A granite piece (piece tag, piece type, or a stone part with granite or a finish shade).</summary>
        public bool Piece;
        /// <summary>A panel shape, or a ring or cutting outline the Panels tools built.</summary>
        public bool Panel;
        /// <summary>Lettering in curves: a letter role tag or a lettering engraving type on a shape that is not text.</summary>
        public bool Lettering;
        /// <summary>For a group: what it holds, "piece" (only pieces), "lines" (only plain shapes) or "mixed".</summary>
        public string Holds;
        /// <summary>The shape, or its layer, is locked.</summary>
        public bool Locked;
        /// <summary>An emblem: marked "Mark as emblem", a compounded piece, or a part of one (emblem plan 5.2 and 11.6; round
        /// 4, 2026-12-09). A panel built with the Panels tools stays a Panel (owner Q2: it counts as an emblem and stays a panel).</summary>
        public bool Emblem;
        /// <summary>A compounded emblem piece (or its hidden originals left loose by a hand Ungroup).</summary>
        public bool EmblemPiece;
        /// <summary>A made part of a compounded piece left loose by a hand Ungroup: not a piece by itself (review 2026-12-09).</summary>
        public bool EmblemLoose;
        /// <summary>Letters in a text (the shop's count rule).</summary>
        public int Letters;

        public ShapeFacts() { }
        public ShapeFacts(string type) { Type = type; }
    }

    /// <summary>
    /// The DeepCarve window's views and footer words. Pure: the self-test (WindowSelfTest) runs it without CorelDRAW.
    /// Order of precedence: piece, then emblem, then panel, then text, then lines. A picture, PowerClip or OLE object makes the view mixed.
    /// </summary>
    internal static class WindowKinds
    {
        public const string NoDoc = "nodoc", None = "none", Piece = "piece", Text = "text", Panel = "panel", Lines = "lines", Mixed = "mixed", Many = "many";
        /// <summary>Emblems, or a compounded piece, alone or with panels (emblem plan 5.2; round 4, 2026-12-09).</summary>
        public const string Emblem = "emblem";

        /// <summary>More selected shapes than this: the "many" view (size and position only, no tag reads).</summary>
        public const int ManyAt = 200;

        /// <summary>Every kind the page knows.</summary>
        public static readonly string[] All = { NoDoc, None, Piece, Text, Panel, Lines, Mixed, Many, Emblem };

        /// <summary>What one shape counts as: "piece", "panel", "text", "lines" or "other" (picture, PowerClip, OLE).</summary>
        public static string Part(ShapeFacts f)
        {
            if (f == null) return "other";
            if (f.Piece) return Piece;   // a shape tagged both piece and panel is a piece
            // after piece, before panel (emblem plan 5.2, 2026-12-09). A panel marked as an emblem stays a Panel (its Panel part
            // has an Emblem tab and its size keeps the line width; review 2026-12-09); a compounded piece is always an emblem.
            if (f.Emblem && (f.EmblemPiece || f.EmblemLoose)) return Emblem;
            if (f.Panel) return Panel;
            if (f.Emblem) return Emblem;
            switch (f.Type)
            {
                case "text": return Text;
                case "bitmap": case "powerclip": case "ole": return "other";
                case "group":
                    if (f.Holds == "piece") return Piece;
                    return Lines;   // a group of plain shapes, or a mixed group (node and contour controls grayed)
                default:
                    return f.Lettering ? Text : Lines;
            }
        }

        /// <summary>The view for a selection: <paramref name="count"/> is the number of selected shapes (it can be more than
        /// <paramref name="facts"/> holds: above <see cref="ManyAt"/> no facts are read).</summary>
        public static string Classify(bool hasDoc, int count, IReadOnlyList<ShapeFacts> facts)
        {
            if (!hasDoc) return NoDoc;
            if (count <= 0) return None;
            if (count > ManyAt) return Many;
            if (facts == null || facts.Count == 0) return None;
            var parts = facts.Select(Part).ToList();
            if (parts.Contains("other")) return Mixed;
            if (parts.Contains(Piece)) return parts.All(p => p == Piece) ? Piece : Mixed;
            // emblem plan 5.2 (owner, revision 4, 2026-12-08): emblems alone or with panels show the Emblem part; with
            // lettering or plain lines it is a mix (Size only)
            if (parts.Contains(Emblem)) return parts.All(p => p == Emblem || p == Panel) ? Emblem : Mixed;
            if (parts.Contains(Panel)) return parts.All(p => p == Panel || p == Text) ? Panel : Mixed;
            if (parts.All(p => p == Text)) return Text;
            if (parts.All(p => p == Lines)) return Lines;
            return Mixed;
        }

        /// <summary>True when the lines view must gray its Node and Contour controls ("Ungroup first").</summary>
        public static bool UngroupFirst(IReadOnlyList<ShapeFacts> facts) => facts != null && facts.Any(f => f.Type == "group");

        // ------------------------------------------------------------------ footer words

        /// <summary>"1 shape", "2 shapes" (the plural adds s unless given).</summary>
        public static string Count(int n, string one, string many = null) =>
            n.ToString("#,0", CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many ?? one + "s");

        /// <summary>The footer's left side for a view.</summary>
        public static string Foot(string kind, int count, IReadOnlyList<ShapeFacts> facts)
        {
            facts = facts ?? new List<ShapeFacts>();
            switch (kind)
            {
                case NoDoc: return "";
                case None: return "Nothing selected";
                case Many: return "Many shapes: " + count.ToString("#,0", CultureInfo.InvariantCulture);
                case Piece: return Count(count, "granite piece");
                case Text:
                    {
                        int letters = facts.Sum(f => f.Letters);
                        int texts = facts.Count(f => f.Type == "text");
                        var head = texts > 0 ? Count(texts, "text object") : Count(facts.Count, "lettering shape");
                        if (texts < facts.Count && texts > 0) head += ", " + Count(facts.Count - texts, "lettering shape");
                        return texts > 0 ? head + " · " + Count(letters, "letter") : head;
                    }
                case Panel:
                    {
                        int panels = facts.Count(f => Part(f) == Panel), texts = facts.Count - panels;
                        return Count(panels, "panel") + (texts > 0 ? " · " + Count(texts, "text object") : "");
                    }
                case Emblem:
                    {
                        // emblem plan 5.2 (round 4, 2026-12-09): "2 emblems", "1 compounded piece", "1 emblem · 1 panel";
                        // a loose made part is "part of a compounded piece" (review 2026-12-09)
                        int pieces = facts.Count(f => Part(f) == Emblem && f.EmblemPiece);
                        int loose = facts.Count(f => Part(f) == Emblem && !f.EmblemPiece && f.EmblemLoose);
                        int emblems = facts.Count(f => Part(f) == Emblem) - pieces - loose, panels = facts.Count(f => Part(f) == Panel);
                        var bits = new List<string>();
                        if (emblems > 0) bits.Add(Count(emblems, "emblem"));
                        if (pieces > 0) bits.Add(Count(pieces, "compounded piece"));
                        if (loose > 0) bits.Add(Count(loose, "part of a compounded piece", "parts of a compounded piece"));
                        if (panels > 0) bits.Add(Count(panels, "panel"));
                        return string.Join(" · ", bits);
                    }
                case Lines:
                    {
                        int groups = facts.Count(f => f.Type == "group");
                        int shapes = facts.Count - groups;
                        var bits = new List<string>();
                        if (shapes > 0) bits.Add(Count(shapes, "shape"));
                        if (groups > 0) bits.Add(Count(groups, "group"));
                        return string.Join(", ", bits);
                    }
                default:
                    return "Mixed: " + MixedParts(facts);
            }
        }

        /// <summary>"3 shapes, 2 text" for a mixed selection (pictures and PowerClips named; a single picture: "1 picture").</summary>
        public static string MixedParts(IReadOnlyList<ShapeFacts> facts)
        {
            int shapes = 0, text = 0, pieces = 0, panels = 0, emblems = 0, pictures = 0, clips = 0, other = 0;
            foreach (var f in facts)
            {
                var p = Part(f);
                if (p == Piece) pieces++;
                else if (p == Panel) panels++;
                else if (p == Emblem) emblems++;
                else if (p == Text) text++;
                else if (p == Lines) shapes++;
                else if (f.Type == "bitmap") pictures++;
                else if (f.Type == "powerclip") clips++;
                else other++;
            }
            var bits = new List<string>();
            if (shapes > 0) bits.Add(Count(shapes, "shape"));
            if (text > 0) bits.Add(text.ToString(CultureInfo.InvariantCulture) + " text");
            if (pieces > 0) bits.Add(Count(pieces, "granite piece"));
            if (panels > 0) bits.Add(Count(panels, "panel"));
            if (emblems > 0) bits.Add(Count(emblems, "emblem"));
            if (pictures > 0) bits.Add(Count(pictures, "picture"));
            if (clips > 0) bits.Add(Count(clips, "PowerClip"));
            if (other > 0) bits.Add(Count(other, "other object"));
            return string.Join(", ", bits);
        }

        /// <summary>"2 of 3 changed" when only some selected shapes could take the change; "" when all did.</summary>
        public static string Changed(int done, int total) =>
            total <= 0 || done >= total ? "" : done.ToString(CultureInfo.InvariantCulture) + " of " + total.ToString(CultureInfo.InvariantCulture) + " changed";

        /// <summary>The tabs of each view, in order, and the tab a view opens on when nothing is remembered. tools\check-build.ps1 (page step) checks ui\window\views\*.js has the same tabs in the same order.</summary>
        public static string[] Tabs(string kind)
        {
            switch (kind)
            {
                case None: return new[] { "page", "order" };
                case Piece: return new[] { "granite", "size", "piece" };
                case Text: return new[] { "font", "cut", "space", "role", "size" };
                // emblem plan 5.2 (round 4, 2026-12-09): panels get an Emblem tab (Compound), emblems their own part
                case Panel: return new[] { "panel", "size", "finish", "emblem" };
                case Emblem: return new[] { "emblem", "size" };
                case Lines: return new[] { "stroke", "contour", "nodes", "size" };
                case Mixed: case Many: return new[] { "size" };
                default: return new string[0];
            }
        }

        /// <summary>The tab to show: the remembered one when this view has it, else the first.</summary>
        public static string TabFor(string kind, string remembered)
        {
            var tabs = Tabs(kind);
            if (tabs.Length == 0) return null;
            return remembered != null && tabs.Contains(remembered) ? remembered : tabs[0];
        }
    }
}
