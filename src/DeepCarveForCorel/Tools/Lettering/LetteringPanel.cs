using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Corel.Interop.VGCore;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The lettering panel of the DeepCarve Tools docker (ui\tools\lettering.js): size lettering by cap height
    /// from a remembered size list, and quick edit, which lists the lines of an inscription column so each can be
    /// retyped in place (each edit one undo step, the line keeping its font, size, centre and baseline).
    /// </summary>
    internal sealed class LetteringPanel : IToolPanel
    {
        /// <summary>The drawing the quick-edit lines were last found in.</summary>
        private static Document _linesDoc;

        public string Name => "lettering";

        public object Handle(string action, JObject args)
        {
            switch (action)
            {
                case "state": return State();
                case "sizes": return SaveSizes(args["sizes"] as JArray);
                case "measure": return Measure();
                case "apply": return Apply(args);
                case "find": return Lines(Seed());
                case "refresh": return Refresh(args["ids"] as JArray);
                case "set": return SetLine((int?)args["id"] ?? 0, (string)args["text"] ?? "");
                // Lettering styles (round 11, 2026-12-08: LetteringStyleTools)
                case "styles": return LetteringStyleTools.List();
                case "style-save": { var name = LetteringStyleTools.Save(); return new { saved = name, list = LetteringStyleTools.List() }; }
                case "style-apply": return new { note = LetteringStyleTools.ApplyNamed((string)args["name"] ?? "") };
                case "style-rename": return LetteringStyleTools.Rename((string)args["name"] ?? "", (string)args["to"] ?? "");
                case "style-delete": return new { list = LetteringStyleTools.Delete((string)args["name"] ?? "") };
                case "style-check": return new { note = LetteringStyleTools.Check() };
                default: throw new ToolStop("Unknown action " + action + ".");
            }
        }

        private static object State() => new { sizes = TextGeometry.Sizes(), size = TextGeometry.LastSize(), key = TextGeometry.KeyChar() };

        // sizes come as text ("0.75", "1.5"): anything that is not a number above 0 is refused (LengthText, owner Q4 / B36)
        private static object SaveSizes(JArray sizes)
        {
            var list = new List<double>();
            foreach (var t in sizes ?? new JArray())
            {
                var v = ToolDialogs.ParseLength(t.ToString());
                if (v == null) throw new ToolStop("\"" + t + "\" is not a size. " + LengthText.Refusal);
                if (v <= 0) throw new ToolStop("A letter size must be more than 0.");
                list.Add(v.Value);
            }
            if (list.Count == 0) throw new ToolStop("Keep at least one size in the list.");
            TextGeometry.SetSizes(list);
            return State();
        }

        /// <summary>What is selected and how tall its capitals are now (an estimate from the font; nothing changes).</summary>
        private static object Measure()
        {
            ShapeRange sel;
            try { sel = ToolKit.Selection(0); } catch (ToolStop) { return new { kind = "none" }; }
            if (sel == null || sel.Count == 0) return new { kind = "none" };
            var key = TextGeometry.KeyChar();
            return ToolKit.Look(d =>
            {
                var texts = TextGeometry.Texts(sel).ToList();
                if (texts.Count == 0)
                {
                    double x = 0, y = 0, w = 0, h = 0;
                    sel.GetBoundingBox(out x, out y, out w, out h);
                    return (object)new { kind = "curves", height = h };
                }
                var caps = texts.Select(t => TextGeometry.EstimateCap(t, key)).ToList();
                var known = caps.Where(c => c != null).Select(c => c.Value).ToList();
                bool same = known.Count == caps.Count && known.Count > 0 && known.Max() - known.Min() < 0.005;
                return new { kind = "text", count = texts.Count, cap = same ? known[0] : (double?)null, mixed = known.Count > 1 && !same, key };
            });
        }

        private static object Apply(JObject args)
        {
            var size = ToolDialogs.ParseLength((string)args["size"] ?? "");
            if (size == null) throw new ToolStop("Letter Size: " + LengthText.Refusal);
            if (size <= 0) throw new ToolStop("A letter size must be more than 0.");
            var key = (string)args["key"] ?? "H";
            TextGeometry.SetKeyChar(key);
            var sel = ToolKit.Selection(1, "Select the lettering first.");
            var done = TextGeometry.SizeSelection(sel, size.Value, TextGeometry.KeyChar(), (bool?)args["curves"] ?? false);
            var note = done.Message ?? "Sized " + done.Sized + (done.Sized == 1 ? " object" : " objects") + " to " + ToolDialogs.Num(size.Value) + " in capitals.";
            return new { note, size = size.Value };
        }

        // ------------------------------------------------------------ quick edit

        private static Shape Seed()
        {
            var sel = ToolKit.Selection(1, "Select one line of the inscription first.");
            var texts = TextGeometry.Texts(sel).ToList();
            if (texts.Count != 1) throw new ToolStop("Select one line of the inscription (one text object), then click Find lines.");
            if (TextGeometry.Linked(texts[0])) throw new ToolStop("This text flows through linked frames. Edit it in CorelDRAW, or select a line of plain text.");
            return texts[0];
        }

        private static object Lines(Shape seed)
        {
            return ToolKit.Look(d =>
            {
                _linesDoc = d;
                var page = seed.Page ?? d.ActivePage;
                var column = TextGeometry.Column(page, seed);
                Log.Write("tools: quick edit found " + column.Count + " lines");
                return column.Select(s => new { id = s.StaticID, text = TextGeometry.Words(s), font = Font(s) }).ToList();
            });
        }

        // re-reads the column from the first listed line that still exists, else from the selection
        // (in another drawing, always from the selection)
        private static object Refresh(JArray ids)
        {
            if (_linesDoc != null && !SameDoc(ToolKit.Doc, _linesDoc)) return Lines(Seed());
            foreach (var t in ids ?? new JArray())
            {
                var s = Find((int)t);
                if (s != null) return Lines(s);
            }
            return Lines(Seed());
        }

        private static object SetLine(int id, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new ToolStop("A line cannot be empty. To remove it, delete it in the drawing.");
            var line = Find(id);
            if (line == null) throw new ToolStop("That line is no longer in the drawing. Click Refresh.");
            bool locked;
            try { locked = line.Locked; } catch { locked = false; }
            if (locked) throw new ToolStop("That line is locked. Unlock it in CorelDRAW to edit it here.");
            ToolKit.Run("Edit lettering line", d => TextGeometry.SetWords(line, text));
            return new { id, text };
        }

        /// <summary>A listed line, looked up in the drawing the lines were found in (shape ids are per drawing:
        /// in another drawing the same id is a different object, so that is refused).</summary>
        private static Shape Find(int id)
        {
            if (id == 0) return null;
            var doc = ToolKit.Doc;
            if (_linesDoc != null && !SameDoc(doc, _linesDoc))
                throw new ToolStop("These lines are from another drawing. Click Find lines again.");
            try { return doc.ActivePage.FindShape(Type: cdrShapeType.cdrTextShape, StaticID: id); } catch { return null; }
        }

        // the same CorelDRAW drawing (compared by COM identity)
        private static bool SameDoc(Document a, Document b)
        {
            if (ReferenceEquals(a, b)) return true;
            IntPtr pa = IntPtr.Zero, pb = IntPtr.Zero;
            try
            {
                pa = Marshal.GetIUnknownForObject(a);
                pb = Marshal.GetIUnknownForObject(b);
                return pa == pb;
            }
            catch { return false; }
            finally
            {
                if (pa != IntPtr.Zero) Marshal.Release(pa);
                if (pb != IntPtr.Zero) Marshal.Release(pb);
            }
        }

        private static string Font(Shape s)
        {
            try
            {
                var story = s.Text.Story;
                return story.Font + " " + ToolDialogs.Num(System.Math.Round(story.Size, 1)) + " pt";
            }
            catch { return ""; }
        }
    }
}
