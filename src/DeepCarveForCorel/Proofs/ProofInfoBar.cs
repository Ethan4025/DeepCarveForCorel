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
    /// <summary>
    /// The frame and info bar around a whole proof: order number, family name, organization, proof version, date,
    /// designer, the granite table (color, size and piece, finishes and services, one row per piece), letter counts,
    /// notes, the shop's customer approval block (<see cref="ProofInfoBarSettings"/>) and
    /// "DeepCarve for CorelDRAW &lt;version&gt;". It is drawn on its own layer ("DeepCarve proof info"), every shape
    /// tagged DeepCarveProofInfo, in navy and grays, with Geist (Arial when Geist is not installed).
    ///
    /// Proofs add it while they are exported and take it away afterwards (<see cref="ProofService"/>): the drawing is
    /// left as it was. <see cref="Preview"/> / <see cref="Remove"/> show it on screen. Plot pages must leave it out:
    /// <see cref="IsInfoBar"/>.
    ///
    /// Order data comes from the orders the docker has read (<see cref="Remember(OrderSummary)"/>) or an order passed
    /// in; the designer from the DeepCarve sign-in (<see cref="Connect"/>).
    /// </summary>
    // Split in parts: ProofInfoBar.cs (data, preview, remove), ProofInfoBar.Table.cs (the granite table),
    // ProofInfoBar.Measure.cs (sizes from the drawing), ProofInfoBar.Draw.cs (drawing); what it lists is in ProofInfo.cs.
    public static partial class ProofInfoBar
    {
        public const string LayerName = "DeepCarve proof info";
        public const string Tag = "DeepCarveProofInfo";
        public const string SettingKey = "proofs.info-bar";
        /// <summary>Setting (on/off, on): sizes of each piece measured from the drawing, and the overall rise.</summary>
        public const string SizesKey = "proofs.info-sizes";
        /// <summary>Setting (on/off, off): the letter count of each piece.</summary>
        public const string CharsKey = "proofs.info-chars";

        /// <summary>
        /// The letter counter for the info bar: (piece, the shapes riding on it) → letters on it, or null when it cannot
        /// tell. The lettering tools set it (counting spaces, commas and periods the way their settings say); until then
        /// <see cref="LetteringCount.ForPiece"/> is used.
        /// </summary>
        public static Func<Shape, IList<Shape>, int?> LetterCounter;

        // design-system colours (RGB)
        private static readonly int[] Navy = { 23, 60, 121 };
        private static readonly int[] Ink = { 31, 41, 55 };
        private static readonly int[] Muted = { 107, 114, 128 };
        private static readonly int[] Rule = { 209, 213, 219 };
        private static readonly int[] Paper = { 246, 247, 249 };

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, OrderSummary> Orders = new Dictionary<string, OrderSummary>(StringComparer.OrdinalIgnoreCase);
        private static IDeepCarveClient _client;

        // ------------------------------------------------------------ settings and data sources

        /// <summary>Setting "Add info bar to proofs" (on unless turned off).</summary>
        public static bool Enabled
        {
            get => ToolSettings.Flag(SettingKey, true);
            set => ToolSettings.SetFlag(SettingKey, value);
        }

        /// <summary>The DeepCarve connection, for the designer's name (the signed-in user). Call once at start.</summary>
        public static void Connect(IDeepCarveClient client) { _client = client; }

        /// <summary>Keeps an order the docker has read, so proofs and the preview can list its details.</summary>
        public static void Remember(OrderSummary order)
        {
            if (order == null || string.IsNullOrEmpty(order.OrderId)) return;
            lock (Gate) Orders[order.OrderId] = order;
        }

        /// <summary>Keeps every order of a list the docker has read.</summary>
        public static void Remember(IEnumerable<OrderSummary> orders)
        {
            if (orders == null) return;
            foreach (var o in orders) Remember(o);
        }

        /// <summary>An order remembered from the docker, or null.</summary>
        public static OrderSummary Known(string orderId)
        {
            if (string.IsNullOrEmpty(orderId)) return null;
            lock (Gate) return Orders.TryGetValue(orderId, out var o) ? o : null;
        }

        private static string DesignerName()
        {
            try
            {
                var c = _client;
                if (c == null || !c.IsConnected) return null;
                var n = c.Account?.Name;
                // a name only: never an e-mail address
                return string.IsNullOrWhiteSpace(n) || n.Contains("@") ? null : n.Trim();
            }
            catch { return null; }
        }

        /// <summary>"0.1.0": the add-on's version.</summary>
        public static string AddOnVersion()
        {
            try
            {
                var asm = typeof(ProofInfoBar).Assembly;
                var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
                if (!string.IsNullOrWhiteSpace(info)) return info.Split('+')[0];
                var v = asm.GetName().Version;
                return v == null ? "" : v.Major + "." + v.Minor + "." + v.Build;
            }
            catch { return ""; }
        }

        // ------------------------------------------------------------ what the bar lists

        /// <summary>
        /// Collects what the bar lists. <paramref name="order"/> may be null: the remembered order is used, and
        /// without one only the order number is shown. <paramref name="itemNumbers"/> null or <paramref name="wholeOrder"/>:
        /// every piece of the order. Engraving types come from the tags on <paramref name="art"/> and from order
        /// services named like an engraving type.
        /// </summary>
        public static ProofInfo Gather(string orderId, int version, IEnumerable<int> itemNumbers, bool wholeOrder, string notes,
                                       IEnumerable<Shape> art, OrderSummary order = null)
        {
            order = order ?? Known(orderId);
            var info = new ProofInfo
            {
                OrderId = string.IsNullOrWhiteSpace(orderId) ? order?.OrderId : orderId,
                FamilyName = ProofInfoBarSettings.Clean(order?.FamilyLastName),
                Organization = ProofInfoBarSettings.Clean(order?.Organization),
                Version = version,
                Designer = DesignerName(),
                Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
                AddOnVersion = AddOnVersion()
            };
            var artList = (art ?? Enumerable.Empty<Shape>()).Where(s => s != null && !IsInfoBar(s)).ToList();
            try { info.Revision = RevisionsBefore(info.OrderId, version); } catch { }
            try { Measure(info, artList); } catch (Exception ex) { Log.Write("proof info: piece sizes not read: " + ex.Message); }

            var wanted = itemNumbers == null ? null : new HashSet<int>(itemNumbers);
            var items = (order?.Items ?? new List<LineItem>())
                .Where(i => i != null && (wholeOrder || wanted == null || wanted.Count == 0 || wanted.Contains(i.ItemNumber)))
                .OrderBy(i => i.ItemNumber).ToList();
            foreach (var it in items)
            {
                var g = ProofInfoBarSettings.Clean(it.Granite);
                if (g != null && !info.Granites.Contains(g, StringComparer.OrdinalIgnoreCase)) info.Granites.Add(g);
                var parts = new List<string> { it.ItemNumber + ".", ProofInfoBarSettings.Clean(it.PieceType) ?? "Piece" };
                // the order's own sizes only when the drawing gave none (the measured ones are listed on their own)
                var size = info.Sizes.Count > 0 ? null : Size(it.WidthInches, it.HeightInches, it.ThicknessInches);
                if (size != null) parts.Add(size);
                var line = string.Join(" ", parts);
                var finish = ProofInfoBarSettings.Clean(it.Finishing);
                if (finish != null) line += "  ·  " + finish;
                if (items.Select(x => ProofInfoBarSettings.Clean(x.Granite)).Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1 && g != null)
                    line += "  ·  " + g;
                info.Pieces.Add(line);
                foreach (var s in it.Services ?? new List<string>())
                {
                    var sv = ProofInfoBarSettings.Clean(s);
                    if (sv != null && !info.Services.Contains(sv, StringComparer.OrdinalIgnoreCase)) info.Services.Add(sv);
                }
            }
            info.Engraving.AddRange(EngravingOf(artList));
            try
            {
                var serviceTypes = EngravingTypes.Known.Concat(EngravingTypes.Extras).ToList();
                foreach (var s in info.Services)
                {
                    // an order service with an old cut-type name (Frost edge, Sandblast sunk...) counts as the type it became
                    var now = EngravingTypes.Current(s);
                    var match = serviceTypes.FirstOrDefault(t => Same(t, s) || Same(t, now));
                    if (match != null && !info.Engraving.Contains(match, StringComparer.OrdinalIgnoreCase)) info.Engraving.Add(match);
                }
            }
            catch (Exception ex) { Log.Write("proof info: engraving types of services not read: " + ex.Message); }
            try { BuildTable(info, items); } catch (Exception ex) { Log.Write("proof info: granite table not built: " + ex.Message); }
            return info;
        }

        /// <summary>
        /// The engraving types marked in these shapes, paints with their colors ("Lithichrome paint: Blue, Gold") in place of
        /// the plain paint type names, and finish swatches (blued frost, stippled ...). Never throws.
        /// </summary>
        private static List<string> EngravingOf(IEnumerable<Shape> shapes)
        {
            var list = new List<string>();
            var some = (shapes ?? Enumerable.Empty<Shape>()).Where(s => s != null).ToList();
            if (some.Count == 0) return list;
            try { list.AddRange(EngravingTypes.In(some)); } catch (Exception ex) { Log.Write("proof info: engraving types not read: " + ex.Message); }
            try
            {
                foreach (var line in EngravingTypes.PaintsIn(some))
                {
                    var type = line.Split(':')[0].Trim();
                    int at = list.FindIndex(e => e.Equals(type, StringComparison.OrdinalIgnoreCase));
                    if (at >= 0) list[at] = line; else list.Add(line);
                }
            }
            catch (Exception ex) { Log.Write("proof info: paints not read: " + ex.Message); }
            try
            {
                foreach (var f in FillsFinishes.In(some))
                    if (!list.Contains(f, StringComparer.OrdinalIgnoreCase)) list.Add(f);
            }
            catch (Exception ex) { Log.Write("proof info: finish swatches not read: " + ex.Message); }
            // emblem plan 9.7 (round 5, 2026-12-09): "Emblem finish: Jet Black, polished" for the granite inside emblems
            try
            {
                foreach (var f in Tools.EmblemColours.FinishLines(some))
                    if (!list.Contains(f, StringComparer.OrdinalIgnoreCase)) list.Add(f);
            }
            catch (Exception ex) { Log.Write("proof info: emblem finish not read: " + ex.Message); }
            return list;
        }

        private static bool On(string key, bool fallback) => ToolSettings.Switch(key, fallback);

        /// <summary>Proof versions of the order saved before <paramref name="version"/> (this one left out), or -1.</summary>
        private static int RevisionsBefore(string orderId, int version)
        {
            if (string.IsNullOrWhiteSpace(orderId)) return -1;
            var versions = new ProofService(null).List(orderId).Where(p => !p.Sample && p.Version < version).Select(p => p.Version).Distinct().Count();
            return Math.Max(versions, version - 1);      // version 3 follows two proofs, even when one was made elsewhere
        }

        // ------------------------------------------------------------ is it part of the bar?

        /// <summary>True for any shape of a proof info bar (the shape or a group it is in is tagged). Only the tag
        /// counts, not the layer, so the designer's own shapes are never taken for the bar. Plot pages and design
        /// tools leave these out (every bar shape is also tagged DeepCarvePlot = "omit").</summary>
        public static bool IsInfoBar(Shape s)
        {
            if (s == null) return false;
            var at = s;
            for (int depth = 0; at != null && depth < 50; depth++)
            {
                try { if (at.Properties.Exists(Tag, 1)) return true; } catch { return false; }
                try { at = at.ParentGroup; } catch { at = null; }
            }
            return false;
        }

        /// <summary>True when a proof info bar is on any page of the drawing (the active one when null).</summary>
        public static bool IsShowing(Document doc = null)
        {
            doc = doc ?? ActiveDoc();
            if (doc == null) return false;
            try
            {
                foreach (Page p in doc.Pages)
                    foreach (Layer l in p.Layers)
                        if (l.Name == LayerName && BarShapes(l).Count > 0) return true;
            }
            catch { }
            return false;
        }

        private static Document ActiveDoc()
        {
            try { return ToolKit.App?.ActiveDocument; } catch { return null; }
        }

        // ------------------------------------------------------------ preview (on screen)

        /// <summary>
        /// Draws the info bar around the selected artwork (nothing selected: everything on the active page), replacing
        /// an earlier preview, as one undo step. <paramref name="orderId"/> null: the order of the open artboard.
        /// <paramref name="version"/> null: the next proof version. Returns a note for the user, or null.
        /// </summary>
        public static string Preview(string orderId = null, int? version = null, string notes = null)
        {
            var doc = ToolKit.Doc;
            orderId = string.IsNullOrWhiteSpace(orderId) ? OrderOfDocument(doc) : orderId;
            string note = null;
            ToolKit.Run("Preview proof info bar", d =>
            {
                RemoveFrom(d);
                var art = ArtOf(d);
                if (art.Count == 0) throw new ToolStop("There is no artwork on this page to frame.");
                int v = version ?? NextVersion(orderId);
                var info = Gather(orderId, v, null, true, notes, Each(art));
                var bar = Draw(d.Application, d, art, info);
                // locked between previews, so nothing of the designer's is drawn on the bar's layer by mistake
                try { var bl = bar?.Layer; if (bl != null && bl.Name == LayerName) bl.Editable = false; } catch { }
                try { art.CreateSelection(); } catch { }
                if (string.IsNullOrEmpty(orderId))
                    note = "This drawing is not an order drawing, so the bar has no order details. Open the order drawing from the DeepCarve Orders docker to see them.";
                else if (Known(orderId) == null)
                    note = "The details of order " + orderId + " are not loaded yet. Open the Orders tab of the DeepCarve Orders docker, then preview again.";
            });
            return note;
        }

        /// <summary>The preview tool: hides the bar when it is showing, else shows it. Returns a note, or null.</summary>
        public static string TogglePreview()
        {
            var doc = ToolKit.Doc;
            if (IsShowing(doc)) { Remove(doc); return null; }
            return Preview();
        }

        /// <summary>Takes every proof info bar out of the drawing (the active one when null), as one undo step. Returns how many shapes went.</summary>
        public static int Remove(Document doc = null)
        {
            doc = doc ?? ActiveDoc();
            if (doc == null || !IsShowing(doc)) return 0;
            int n = 0;
            doc.BeginCommandGroup("Hide proof info bar");
            try { n = RemoveFrom(doc); }
            finally { try { doc.EndCommandGroup(); } catch { } ToolKit.Redraw(); }
            return n;
        }

        /// <summary>Deletes the bar shapes (tagged DeepCarveProofInfo) from the bar layers of every page, then each bar
        /// layer that is empty afterwards. Anything else on those layers is left alone (inside the caller's undo step).</summary>
        internal static int RemoveFrom(Document doc)
        {
            int n = 0;
            var layers = new List<Layer>();
            try
            {
                foreach (Page p in doc.Pages)
                    foreach (Layer l in p.Layers)
                        if (l.Name == LayerName) layers.Add(l);
            }
            catch (Exception ex) { Log.Write("proof info: layers not read: " + ex.Message); }
            foreach (var l in layers)
            {
                try { l.Editable = true; } catch { }
                foreach (var s in BarShapes(l))
                {
                    try { s.Delete(); n++; } catch (Exception ex) { Log.Write("proof info: a bar shape was not removed: " + ex.Message); }
                }
                try { if (l.Shapes.Count == 0) l.Delete(); } catch { }
            }
            return n;
        }

        /// <summary>The top-level shapes of a layer that belong to the bar (tagged).</summary>
        private static List<Shape> BarShapes(Layer l)
        {
            var list = new List<Shape>();
            try
            {
                foreach (Shape s in l.Shapes)
                {
                    bool bar = false;
                    try { bar = s.Properties.Exists(Tag, 1); } catch { }
                    if (bar) list.Add(s);
                }
            }
            catch { }
            return list;
        }

        /// <summary>Unlocks the bar layers (a preview locks them) so a proof export can draw on them. Returns the layers
        /// it unlocked, for <see cref="Relock"/>.</summary>
        internal static List<Layer> UnlockLayers(Document doc)
        {
            var unlocked = new List<Layer>();
            try
            {
                foreach (Page p in doc.Pages)
                    foreach (Layer l in p.Layers)
                        if (l.Name == LayerName) { try { if (!l.Editable) { l.Editable = true; unlocked.Add(l); } } catch { } }
            }
            catch { }
            return unlocked;
        }

        /// <summary>Locks again the bar layers <see cref="UnlockLayers"/> unlocked (those still there).</summary>
        internal static void Relock(IEnumerable<Layer> layers)
        {
            if (layers == null) return;
            foreach (var l in layers) { try { l.Editable = false; } catch { } }
        }

        /// <summary>Deletes one drawn bar, and its layer when nothing else is on it (inside the caller's undo step).</summary>
        internal static void RemoveBar(Shape bar)
        {
            if (bar == null) return;
            Layer layer = null;
            try { layer = bar.Layer; } catch { }
            try { bar.Delete(); } catch (Exception ex) { Log.Write("proof info: bar not removed: " + ex.Message); }
            try { if (layer != null && layer.Name == LayerName && layer.Shapes.Count == 0) layer.Delete(); } catch { }
        }

        private static ShapeRange ArtOf(Document d)
        {
            var app = d.Application;
            var art = app.CreateShapeRange();
            ShapeRange sel = null;
            try { sel = d.SelectionRange; } catch { }
            if (sel != null && sel.Count > 0)
            {
                foreach (Shape s in sel) if (!IsInfoBar(s)) art.Add(s);
                if (art.Count > 0) return art;
            }
            foreach (Layer l in d.ActivePage.Layers)
            {
                bool usable = true;
                try { usable = l.Visible && l.Printable && l.Name != LayerName; } catch { }
                if (!usable) continue;
                foreach (Shape s in l.Shapes) art.Add(s);
            }
            return art;
        }

        private static IEnumerable<Shape> Each(ShapeRange r)
        {
            var list = new List<Shape>();
            foreach (Shape s in r) list.Add(s);
            return list;
        }

        private static int NextVersion(string orderId)
        {
            if (string.IsNullOrEmpty(orderId)) return 1;
            int saved = 0;
            try { ProofService.SavedVersions().TryGetValue(orderId, out saved); } catch { }
            int known = Known(orderId)?.ProofVersion ?? 0;
            int count = 0;
            try { count = DeepCarve.Corel.Orders.ProofRevisions.ProofCount(orderId); } catch { }   // proof versions saved on this PC
            return Math.Max(Math.Max(saved, known), count) + 1;
        }

        /// <summary>The order a drawing is the artboard of (Documents\DeepCarve\Orders\&lt;order&gt;\&lt;order&gt;.cdr), or null.</summary>
        public static string OrderOfDocument(Document doc)
        {
            try
            {
                return Artboards.ArtboardService.OrderOfFile(doc?.FullFileName);
            }
            catch { return null; }
        }
    }
}
