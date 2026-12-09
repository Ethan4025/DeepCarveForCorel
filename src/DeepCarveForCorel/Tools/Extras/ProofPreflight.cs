using System;
using System.Collections.Generic;
using System.Linq;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The checks a proof or plot file runs before it is made, without changing the drawing: lines too thin to blast,
    /// outlines too thin to blast and, for plot files, open shapes; for proofs also the layout balance
    /// (<see cref="LayoutCheck"/>), the panel check (<see cref="PanelsCheck"/>) and the lettering check
    /// (<see cref="LetteringCheck"/>), all called directly.
    /// </summary>
    public static class ProofPreflight
    {
        /// <summary>
        /// The problems found in <paramref name="shapes"/>, each one plain sentence for the person (empty when
        /// everything is fine). Never throws and never changes the drawing; a check that cannot run is logged
        /// and left out. <paramref name="forPlot"/> also reports open shapes (a cutter cannot follow them) and
        /// leaves out the design checks (layout, panels, lettering), which are about the proof.
        /// </summary>
        public static List<string> Check(ShapeRange shapes, bool forPlot = false)
        {
            var problems = new List<string>();
            if (shapes == null || shapes.Count == 0) return problems;
            Document doc = null;
            try { doc = shapes[1].Page.Parent.Parent; } catch { }
            if (doc == null) return problems;
            var unit = doc.Unit;
            try
            {
                doc.Unit = cdrUnit.cdrInch;
                try
                {
                    double min = Blastable.Min();
                    var leaves = LinesGeometry.Leaves(shapes);
                    var scan = Blastable.Find(leaves, min, false);
                    var w = ToolDialogs.Num(min) + " in";
                    if (scan.Areas > 0)
                        problems.Add(scan.Areas + (scan.Areas == 1 ? " part is" : " parts are") + " narrower than " + w + " and may not blast cleanly. Lines > Check for blastable lines shows where.");
                    if (scan.Outlines > 0)
                        problems.Add(scan.Outlines + (scan.Outlines == 1 ? " outline is" : " outlines are") + " thinner than " + w + ".");
                    if (forPlot)
                    {
                        int open = leaves.Sum(s => LinesGeometry.OpenPaths(s).Count);
                        if (open > 0) problems.Add(open + (open == 1 ? " shape is" : " shapes are") + " not closed. Lines > Mark open lines shows where.");
                    }
                }
                catch (Exception ex) { Log.Write("tools: preflight blast check failed: " + ex.Message); }

                if (!forPlot)
                {
                    if (LayoutCheck.Enabled)
                    {
                        try
                        {
                            string family = null;
                            try { family = LayoutCheck.FamilyNameOf(Proofs.ProofInfoBar.OrderOfDocument(doc)); } catch { }
                            foreach (var r in LayoutCheck.Check(LayoutCheck.Top(shapes), family, doc))
                                foreach (var p in r.Problems) problems.Add(r.Name + ": " + p);
                        }
                        catch (Exception ex) { Log.Write("tools: preflight layout check failed: " + ex.Message); }
                    }
                    // both are built in now: called directly (each never throws and never changes the drawing)
                    try { problems.AddRange(PanelsCheck.Messages(shapes)); }
                    catch (Exception ex) { Log.Write("tools: preflight panel check failed: " + ex.Message); }
                    try { problems.AddRange(LetteringCheck.Check(shapes, forPlot)); }
                    catch (Exception ex) { Log.Write("tools: preflight lettering check failed: " + ex.Message); }
                }
            }
            catch (Exception ex) { Log.Write("tools: preflight check failed: " + ex.Message); }
            finally { try { doc.Unit = unit; } catch { } }
            return problems;
        }
    }
}
