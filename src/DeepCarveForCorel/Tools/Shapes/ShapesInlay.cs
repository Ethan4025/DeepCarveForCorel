using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// "Insert in another granite…": an insert (inlay) piece in a different granite, set into a stone of another color
    /// or into rough rock (for example an absolute black etched panel). Select the stone, or the stone and a shape
    /// already drawn for the insert. The insert gets the piece type Insert and its own "DeepCarveInsert" tag (granite
    /// name, recess gap, the stone it is set in) for the quote; a recessed outline (the pocket cut into the stone, a
    /// little larger than the insert) is drawn around it as a cut (K100). The insert's granite can then be put on with
    /// the Granite tools; until then it shows dark.
    /// </summary>
    internal static class ShapesInlay
    {
        internal const string GapKey = "shapes.insert-gap";
        public const string PartTag = "DeepCarveInsertPart";
        private static readonly string[] Kinds = { "Rectangle", "Rounded rectangle", "Oval", "Arch top" };

        internal static void Tool(ToolArgs a)
        {
            var sel = ToolKit.Selection(1, "Select the stone the insert goes in (and the insert's shape, if you drew one).");
            Shape host = null, given = null;
            ToolKit.Look(d =>
            {
                var list = new List<(Shape S, double Area)>();
                foreach (Shape s in sel)
                {
                    try
                    {
                        if (s.Type == cdrShapeType.cdrTextShape || s.Type == cdrShapeType.cdrGuidelineShape || Pieces.IsJoint(s)) continue;
                        var b = ShapesDraw.Box(s);
                        list.Add((s, b.W * b.H));
                    }
                    catch { }
                }
                if (list.Count == 0) throw new ToolStop("Select the stone the insert goes in (not text).");
                if (list.Count > 2) throw new ToolStop("Select the stone, or the stone and the insert's shape: two shapes at most.");
                list.Sort((p, q) => q.Area.CompareTo(p.Area));
                host = list[0].S;
                if (list.Count == 2)
                {
                    given = list[1].S;
                    var line = ShapesLine.FromShape(given);
                    if (line == null || !line.Closed) throw new ToolStop("The insert's shape must be a closed shape (a rectangle, oval or closed curve), not a group or text.");
                }
                return 0;
            });

            var hb = ToolKit.Look(d => ShapesDraw.Box(host));
            var fields = new List<FormField>
            {
                new FormField { Key = "granite", Label = "Insert granite", Kind = "text", Value = ToolSettings.Text("shapes.insert-granite", "Absolute Black"),
                                Help = "For the quote, e.g. Absolute Black. Put the granite fill on with the Granite tools." },
                new FormField { Key = "gap", Label = "Recess gap round the insert", Kind = "length", Value = ToolSettings.Number(GapKey, 0.06), Min = 0, Max = 2 },
            };
            if (given == null)
            {
                fields.Insert(0, new FormField { Key = "shape", Label = "Shape", Kind = "choice", Options = Kinds, Value = 0 });
                fields.Insert(1, new FormField { Key = "w", Label = "Width", Kind = "length", Value = Math.Round(Math.Min(hb.W * 0.5, 18), 2), Min = 0.5, Max = 240 });
                fields.Insert(2, new FormField { Key = "h", Label = "Height", Kind = "length", Value = Math.Round(Math.Min(hb.H * 0.4, 12), 2), Min = 0.5, Max = 240 });
            }
            var f = ToolDialogs.Form("Insert in another granite", given == null ? "Sets a new insert in the middle of the selected stone." : "Makes the smaller shape an insert set into the larger one.", fields.ToArray());
            if (f == null) return;
            string granite = ((string)f["granite"] ?? "").Trim();
            double gap = Convert.ToDouble(f["gap"], CultureInfo.InvariantCulture);
            ToolSettings.RememberText("shapes.insert-granite", granite);
            ToolSettings.RememberNumber(GapKey, gap);
            int kind = given == null ? Convert.ToInt32(f["shape"]) : -1;
            double w = given == null ? Convert.ToDouble(f["w"], CultureInfo.InvariantCulture) : 0;
            double h = given == null ? Convert.ToDouble(f["h"], CultureInfo.InvariantCulture) : 0;
            if (given == null && (w + 2 * gap > hb.W || h + 2 * gap > hb.H)) throw new ToolStop("The insert is bigger than the stone.");

            ToolKit.Run("Insert in another granite", d =>
            {
                Shape insert = given;
                var layer = ShapesDraw.Editable(host) ? host.Layer : ShapesDraw.Layer(d);
                if (insert == null)
                {
                    double cx = hb.X + hb.W / 2, cy = hb.Y + hb.H * 0.55;
                    cy = Math.Min(cy, hb.Y + hb.H - h / 2 - gap - 0.25);
                    cy = Math.Max(cy, hb.Y + h / 2 + gap + 0.25);
                    var s = ShapesSketch.At(cx - w / 2, cy - h / 2, 1);
                    s.Use("Insert", 85, 0.006);
                    double r = Math.Min(w, h) * 0.15;
                    switch (kind)
                    {
                        case 1: s.M(r, 0).L(w - r, 0).A(w - r + r * 0.7071, r - r * 0.7071, w, r).L(w, h - r).A(w - r + r * 0.7071, h - r + r * 0.7071, w - r, h)
                                 .L(r, h).A(r - r * 0.7071, h - r + r * 0.7071, 0, h - r).L(0, r).A(r - r * 0.7071, r - r * 0.7071, r, 0).Z(); break;
                        case 2: s.Oval(w / 2, h / 2, w / 2, h / 2); break;
                        case 3:
                            double rise = Math.Min(w / 2, h * 0.5);
                            s.M(0, 0).L(w, 0).L(w, h - rise).A(w / 2, h, 0, h - rise).Z(); break;
                        default: s.Rect(0, 0, w, h); break;
                    }
                    insert = s.Draw(d, layer)[0];
                    insert.Name = "Insert";
                }
                else if (!ShapesDraw.Editable(insert)) throw new ToolStop("The insert's shape is locked. Unlock it first.");
                else if (ToolKit.GetTag(insert, FillsGranite.TagName) == null)
                {
                    try { insert.Fill.ApplyUniformFill(ToolKit.Gray(85)); } catch { }
                }

                // the recess: a ring from the insert's edge out to the gap, cut into the stone
                Shape ring = null;
                if (gap > 0.001)
                {
                    var line = ShapesLine.FromShape(insert)?.Ccw();
                    if (line != null && line.Closed)
                    {
                        var outer = line.Offset(-gap);
                        var path = new ShapesPath();
                        Ring(path, outer.P);
                        Ring(path, line.Reversed().P);
                        ring = layer.CreateCurve(path.ToCurve(d));
                        ring.Fill.ApplyUniformFill(ToolKit.Gray(100));
                        try { ring.Outline.SetNoOutline(); } catch { }
                        ring.Name = "Insert recess";
                        ToolKit.SetTag(ring, PartTag, "recess");
                        ToolKit.SetTag(ring, Pieces.PieceTag, "0");
                    }
                }
                PieceRoles.Set(insert, PieceRoles.Find("insert"), null);
                ToolKit.SetTag(insert, PieceRoles.InsertTag, new JObject
                {
                    ["granite"] = granite, ["gap"] = Math.Round(gap, 4), ["host"] = host.StaticID
                }.ToString(Newtonsoft.Json.Formatting.None));
                ToolKit.SetTag(insert, PartTag, "insert");
                try { insert.OrderFrontOf(host); } catch { }
                if (ring != null) { try { ring.OrderBackOf(insert); } catch { } }
                ShapesDraw.Select(d, ring == null ? new[] { insert } : new[] { insert, ring });
            });
        }

        private static void Ring(ShapesPath path, List<(double X, double Y)> pts)
        {
            if (pts.Count < 3) return;
            path.MoveTo(pts[0].X, pts[0].Y);
            for (int i = 1; i < pts.Count; i++) path.LineTo(pts[i].X, pts[i].Y);
            path.Close();
        }
    }
}
