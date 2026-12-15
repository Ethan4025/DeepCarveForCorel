using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Corel.Interop.VGCore;
using DeepCarve.Corel.ShapeBuilder;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Proof3D
{
    /// <summary>
    /// The 3D Proof page's calls ({type:"call", panel:"p3", action, args}; docs\Proof3D.md):
    ///   hello      -> { locked, settings }: the subscription lock and the Shape Builder's page settings (units, default
    ///                 granite), read only; the drawing is not touched.
    ///   sb         -> { action, args }: a call of the hidden Shape Builder engine the page lets through. Only
    ///                 store.list (read only here: <see cref="ListFolder"/>), granites and fills are answered; anything
    ///                 else is refused (<see cref="RelayAllowed"/>). No file is written; hello and store.list make no
    ///                 folder (<see cref="SharedFolder"/>), but the granite calls, and the docker's granite picture folder,
    ///                 may make the empty Granite Fills\Fills folder, as the Shape Builder docker does.
    ///   readStone  -> { stones: [...], notes, order, drawing }: every Shape Builder stone in the drawing (Proof3DStone),
    ///                 read only (ToolKit.Look, no undo step). Each stone lists its face pages: faces [{ key, label, w, h,
    ///                 design }] (design: the page has a design).
    ///   faceArt    -> { token: null, faces, notes }: each face page's design read as vectors (FaceVector: nothing made or
    ///                 exported; design 2026-12-09), on the user's click and after an edit.
    ///   faceArtPicture -> one face's picture the old way (Proof3DArt.Export, a temporary document), only on the click of
    ///                 "Make picture the old way" under the view.
    ///   chunk, savePicture, saveAr -> Save Picture (a new proof version, uploaded) and Make AR file (Proof3DSave, p3c).
    ///   displayKey, addToDisplay -> Add to Display (owner, 2026-12-12): whether a Virtual Display key is saved, and the
    ///                 .glb sent to the shop's Virtual Display library (DisplayLibrary), with its finishing details;
    ///                 displayPaint: the paint on each piece for those details.
    /// </summary>
    internal static class Proof3DHost
    {
        /// <summary>The Shape Builder engine calls C# answers for the 3D Proof. Everything else is refused or answered by the page.</summary>
        private static readonly string[] Relayed = { "store.list", "granites", "fills" };

        public const string OnlyShows = "The 3D Proof only shows the stone.";

        public static bool RelayAllowed(string action) => action != null && Relayed.Contains(action, StringComparer.Ordinal);

        /// <summary>The calls that wait for DeepCarve (Save Picture uploads): the docker awaits <see cref="CallAsync"/>.</summary>
        public static bool IsAsync(string action) => action == "savePicture" || action == "saveAr" || action == "addToDisplay" || action == "displayList";

        public static System.Threading.Tasks.Task<object> CallAsync(string action, JObject args)
        {
            if (action == "savePicture") return Proof3DSave.SavePictureAsync(args);
            if (action == "saveAr") return Proof3DSave.SaveArAsync(args);
            if (action == "addToDisplay") return DisplayLibrary.AddAsync(args);
            if (action == "displayList") return DisplayLibrary.ListDisplaysAsync();
            return System.Threading.Tasks.Task.FromResult(Call(action, args));
        }

        public static object Call(string action, JObject args)
        {
            switch (action)
            {
                case "hello": return Hello();
                case "sb": return Sb(args);
                case "readStone": return ReadStone();
                case "faceArt": return FaceArt(args);
                case "faceArtPicture": return FaceArtPicture(args);
                case "chunk": return Proof3DSave.Chunk(args);
                case "displayKey": return DisplayLibrary.KeyState();
                // the Settings docker's Virtual Display tab, opened from the page's "no key" note
                case "openDisplaySettings": SettingsDocker.Show("display/key"); return new { ok = true };
                // the paint on each piece, for Add to Display's finishing details (read only)
                case "displayPaint": return DisplayLibrary.Paint(args);
                // owner, 2026-12-10: why a design is shown flat is not said on the page any more: one line in the log
                case "log":
                {
                    var text = ShapeBuilder.SbHost.LogText((string)args?["text"]);
                    if (text.Length > 0) Log.Write("3d proof: " + text);
                    return new { };
                }
                default:
                    throw new ToolStop("The 3D Proof asked for something this add-on does not know (" + action + "). Install the latest DeepCarve add-on.");
            }
        }

        // the Shape Builder's page settings, as ShapeBuilderTools.PageSettings gives them, but with the shared folder chosen
        // by SharedFolder (no folder is made and no setting is written back)
        private static object Hello() => new
        {
            locked = !SubscriptionLock.IsOpen,
            settings = new
            {
                folder = ShapeFolder(), unit = ShapeBuilderTools.Unit, endView = ShapeBuilderTools.EndView,
                granite = ShapeBuilderTools.Granite, gap = ShapeBuilderTools.Gap, exact3d = Exact3D.On
            }
        };

        /// <summary>The Shape Builder's shared folder as the 3D Proof reads it: <see cref="SharedFolder"/> on this PC's setting.</summary>
        private static string ShapeFolder()
        {
            string set = null, fallback = null;
            try { set = ToolSettings.Text(ShapeBuilderTools.FolderKey); } catch { set = null; }
            try { fallback = ToolPaths.OwnPath("Shape Builder"); } catch { fallback = null; }
            return SharedFolder(set, fallback);
        }

        /// <summary>
        /// The shared folder chosen the way ShapeBuilderTools.Folder chooses it (the folder typed in Settings when it is a
        /// whole path that is there or could be made, else the default folder), but NOTHING is created: the typed folder
        /// is used when it is there or its parent folder is there (the Shape Builder would make it, empty); a blank, partial
        /// or unreachable one gives the default. Pure apart from the existence checks (Proof3DSelfTest).
        /// </summary>
        internal static string SharedFolder(string set, string fallback)
        {
            var s = (set ?? "").Trim().Trim('"');
            if (s.Length > 0)
            {
                try
                {
                    s = Environment.ExpandEnvironmentVariables(s);
                    if (Path.IsPathRooted(s))
                    {
                        var full = Path.GetFullPath(s);
                        var parent = Path.GetDirectoryName(full.TrimEnd('\\', '/'));
                        if (Directory.Exists(full) || (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))) return full;
                    }
                }
                catch (Exception ex) { Log.Write("3d proof: shared folder not usable, the default is read: " + ex.GetType().Name); }
            }
            return fallback ?? "";
        }

        private static object Sb(JObject args)
        {
            var action = (string)args?["action"];
            var a = args?["args"] as JObject ?? new JObject();
            if (!RelayAllowed(action)) throw new ToolStop(OnlyShows);
            switch (action)
            {
                case "store.list":
                    return ListFolder(ShapeFolder(), (string)a["coll"]);
                case "granites":
                    try { return SbGranites.BridgeList(); }
                    catch (Exception ex) { Log.Write("3d proof: granite library not read: " + ex.Message); return new { granites = new object[0] }; }
                default:   // fills
                    try { return SbGranites.BridgeFills(a); }
                    catch (Exception ex) { Log.Write("3d proof: granite pictures not read: " + ex.Message); return new { granite = (string)null, key = (string)null, name = (string)null, finishes = new JObject(), notes = new string[0] }; }
            }
        }

        // ------------------------------------------------------------------ the shared folder, read only

        private static readonly Dictionary<string, string> Folders = new Dictionary<string, string>
        {
            ["types"] = "Shapes", ["defs"] = "Lists", ["rules"] = "Rules"
        };
        private const long MaxRecordBytes = 8L * 1024 * 1024;

        /// <summary>
        /// store.list for the engine, READ ONLY (SbStore.List makes the folder and clears old .tmp files; the 3D Proof
        /// never writes): { folder, records } of &lt;root&gt;\Shapes|Lists|Rules\*.json. A missing folder gives no records
        /// and is not made. Each record gets its file name as id and "approved" when it has no status, as SbStore does.
        /// </summary>
        internal static object ListFolder(string root, string coll)
        {
            var c = (coll ?? "").Trim().ToLowerInvariant();
            if (!Folders.ContainsKey(c)) throw new ToolStop("There is no store called \"" + coll + "\".");
            var records = new List<JObject>();
            try
            {
                if (!string.IsNullOrWhiteSpace(root) && Path.IsPathRooted(root))
                {
                    var dir = Path.Combine(root, Folders[c]);
                    if (Directory.Exists(dir))
                        foreach (var f in Directory.GetFiles(dir, "*.json"))
                        {
                            try
                            {
                                var info = new FileInfo(f);
                                if (info.Length > MaxRecordBytes) continue;
                                if (!(JToken.Parse(File.ReadAllText(f, Encoding.UTF8)) is JObject data)) continue;
                                data["id"] = Path.GetFileNameWithoutExtension(f);
                                if (data["status"] == null) data["status"] = "approved";
                                records.Add(data);
                            }
                            catch (Exception ex) { Log.Write("3d proof: a shared record was skipped (" + Path.GetFileName(f) + "): " + ex.GetType().Name); }
                        }
                }
            }
            catch (Exception ex) { Log.Write("3d proof: the shared folder was not read: " + ex.GetType().Name); }
            return new { folder = root ?? "", records };
        }

        // ------------------------------------------------------------------ the stones

        private static object ReadStone()
        {
            Document doc;
            try { doc = ToolKit.Doc; } catch (ToolStop) { throw new ToolStop(Proof3DStone.NoDrawing); }
            if (doc == null) throw new ToolStop(Proof3DStone.NoDrawing);
            List<(Proof3DArt.FaceSeen Face, bool Design)> faces = null;
            string mark = null;
            var picked = ToolKit.Look(d =>
            {
                var p = Proof3DStone.Pick(Proof3DStone.Read(d));
                if (p.Refusal == null)
                {
                    // the stones' face pages and whether each has a design (read only; the pictures are made by faceArt). Round
                    // 14 review: each face page's design is read once, for both its "has a design" and the drawing mark
                    List<Proof3DStone.FaceMark> marks = null;
                    try
                    {
                        marks = Proof3DStone.FaceMarks(d, p.Stones.Select(s => s.Stone).ToList());
                        faces = marks.Select(x => (x.Face, x.HasDesign)).ToList();
                    }
                    catch (Exception ex) { Log.Write("3d proof: face pages not read: " + ex.Message); faces = null; marks = null; }
                    try { mark = Proof3DStone.DrawingMark(d, p.Stones, marks); } catch { mark = null; }
                }
                return p;
            });
            if (picked.Refusal != null) throw new ToolStop(picked.Refusal);
            faces = faces ?? new List<(Proof3DArt.FaceSeen, bool)>();
            string order = null;
            try { order = SbFaces.OrderOf(doc).Order; } catch { }
            Log.Write("3d proof: " + picked.Stones.Count + " stone(s) read" + (picked.Legacy > 0 ? ", " + picked.Legacy + " old Shapes-tab stone(s) left out" : ""));
            return new
            {
                stones = picked.Stones.Select(s => new
                {
                    stone = s.Stone, name = s.Name, itemType = s.ItemType, piece = s.Piece, types = s.Types,
                    granite = s.Granite, tier = s.Tier, roles = s.Roles,
                    faces = faces.Where(f => f.Face.Stone == s.Stone).Select(f => new
                    {
                        key = f.Face.Key, label = f.Face.Label,
                        w = double.IsNaN(f.Face.W) ? (double?)null : f.Face.W, h = double.IsNaN(f.Face.H) ? (double?)null : f.Face.H,
                        design = f.Design
                    }).ToList()
                }).ToList(),
                notes = picked.Notes,
                order,
                drawing = mark
            };
        }

        public const string DrawingChanged = "The drawing in front changed. Click Load Again.";

        /// <summary>Save Picture and Make AR file: the stones or face designs changed after the page read them.</summary>
        public const string ChangedSinceShown = "The drawing changed since it was shown. Click Load Again.";

        /// <summary>
        /// faceArt { drawing, stones: [id], fresh }: a picture of each face page's design of those stones (Proof3DArt.Export).
        /// Refused when the drawing in front is not the one readStone read (its mark changed). fresh (round 14 review): the
        /// user's own click (Load Again, DeepCarve &gt; 3D Proof, the page opening) makes every picture again; only the
        /// automatic reload after an edit keeps the pictures of faces whose mark did not change.
        /// </summary>
        private static object FaceArt(JObject args)
        {
            Document doc;
            try { doc = ToolKit.Doc; } catch (ToolStop) { throw new ToolStop(Proof3DStone.NoDrawing); }
            if (doc == null) throw new ToolStop(Proof3DStone.NoDrawing);
            var wanted = (args?["stones"] as JArray)?.Select(t => ((string)t ?? "").Trim()).Where(s => s.Length > 0).Distinct(StringComparer.Ordinal).ToList()
                         ?? new List<string>();
            if (wanted.Count == 0) return new { token = (string)null, faces = new object[0], notes = new string[0] };
            var drawing = (string)args?["drawing"];
            bool fresh = args?["fresh"] != null && args["fresh"].Type == JTokenType.Boolean && (bool)args["fresh"];
            // review 2026-12-09 (owner: CorelDRAW closed right after a face link copy): an automatic reload waits like the
            // Shape Builder's (Proof3DSteps.RunGate: nothing of ours at work, no typing or drag, no tool but Pick, Zoom or Pan,
            // 1500 ms after an edit or a face link copy), with the changed-drawing words the page already retries on; the
            // user's own click goes on (it waits only while something is at work)
            var gate = Proof3DSteps.GateNow(fresh);
            if (gate != null) throw new ToolStop(DrawingChanged);
            Proof3DSteps.CheckLastRun();
            // CorelDRAW closed while reading the face designs: not read on this PC (the note says where to turn it back on)
            if (!Proof3DSteps.On(Proof3DSteps.SafeVector))
                return new { token = (string)null, faces = new object[0], notes = Proof3DSteps.Notes().ToArray() };
            // crash review 2026-12-09: ONE marker (method vec-auto or vec-user) round everything of the drawing this does: the
            // unit change of ToolKit.Look and its undoing (vec-unit), the stones' and face pages' read (vec-read: Read, Pick,
            // FaceMarks, DrawingMark) and the designs (FaceVector's own vec-* steps). A crash anywhere in it turns the vector
            // reading off on this PC
            Proof3DSteps.Begin(fresh ? "vec-user" : "vec-auto");
            try
            {
                Proof3DSteps.Mark("vec-unit", "");
                return ToolKit.Look<object>(d =>
                {
                    Proof3DSteps.Mark("vec-read", "");
                    var p = Proof3DStone.Pick(Proof3DStone.Read(d));
                    string now = null;
                    List<Proof3DStone.FaceMark> marks = null;
                    // round 14 review: the face pages' designs are read once here, for the mark and for the pictures (a marked
                    // step: a crash in it turns the vector reading off, Proof3DSteps.SwitchOf)
                    if (p.Refusal == null)
                    {
                        try { marks = Proof3DStone.FaceMarks(d, p.Stones.Select(s => s.Stone).ToList()); }
                        catch { marks = null; }
                    }
                    try { now = Proof3DStone.DrawingMark(d, p.Stones, marks); } catch { }
                    if (p.Refusal != null || string.IsNullOrEmpty(drawing) || now != drawing) throw new ToolStop(DrawingChanged);
                    var known = new HashSet<string>(p.Stones.Select(s => s.Stone), StringComparer.Ordinal);
                    var take = new HashSet<string>(wanted.Where(known.Contains), StringComparer.Ordinal);
                    // round 14 review: an automatic reload (not fresh) can get here after the owner started typing or dragging,
                    // since the docker's timer fired. Making the pictures activates other documents and pages, so it is refused
                    // with the changed-drawing words the page already retries on; the docker says "changed" again once the
                    // owner is done
                    if (!fresh && Proof3DDocker.OwnerAtWork(d)) throw new ToolStop(DrawingChanged);
                    // crash review 2026-12-09: never nested in another export (the page retries on these words)
                    if (Proof3DArt.Exporting) throw new ToolStop(DrawingChanged);
                    // design 2026-12-09 (crash at 21:02 right after a temporary copy of the design): read as vectors in place
                    return FaceVector.Faces(d, marks?.Where(m => take.Contains(m.Face.Stone)).ToList() ?? new List<Proof3DStone.FaceMark>(), "p3", fresh, owned: true);
                });
            }
            finally { Proof3DSteps.End(); }
        }

        /// <summary>
        /// faceArtPicture { drawing, stone, key }: one face design's picture the old way (Proof3DArt.Export: a temporary document
        /// and ExportBitmap) for a face the vector reading could not read, only on the click of "Make picture the old way"
        /// (the page warned first). Refused when the drawing changed since it was read; off on a PC where it closed CorelDRAW.
        /// </summary>
        private static object FaceArtPicture(JObject args)
        {
            Document doc;
            try { doc = ToolKit.Doc; } catch (ToolStop) { throw new ToolStop(Proof3DStone.NoDrawing); }
            if (doc == null) throw new ToolStop(Proof3DStone.NoDrawing);
            var stone = ((string)args?["stone"] ?? "").Trim();
            var key = ((string)args?["key"] ?? "").Trim();
            if (stone.Length == 0 || key.Length == 0) throw new ToolStop("No face was named for the picture.");
            var drawing = (string)args?["drawing"];
            if (Proof3DSteps.GateNow(true) != null) throw new ToolStop("CorelDRAW is busy. Try again in a moment.");
            Proof3DSteps.CheckLastRun();
            if (!Proof3DSteps.On(Proof3DSteps.SafeArt))
                return new { token = (string)null, faces = new object[0], notes = Proof3DSteps.Notes().ToArray() };
            return ToolKit.Look(d =>
            {
                var p = Proof3DStone.Pick(Proof3DStone.Read(d));
                if (p.Refusal != null) throw new ToolStop(DrawingChanged);
                List<Proof3DStone.FaceMark> marks = null;
                Proof3DSteps.Begin("p3-picture");
                // crash review 2026-12-09: its own step name (pic-read), so a crash here turns this button off
                try { Proof3DSteps.Mark("pic-read", stone); marks = Proof3DStone.FaceMarks(d, p.Stones.Select(s => s.Stone).ToList()); }
                finally { Proof3DSteps.End(); }
                string now = null;
                try { now = Proof3DStone.DrawingMark(d, p.Stones, marks); } catch { }
                if (string.IsNullOrEmpty(drawing) || now != drawing) throw new ToolStop(DrawingChanged);
                var one = marks.Where(m => m.Face.Stone == stone && m.Face.Key == key).ToList();
                if (one.Count == 0) throw new ToolStop("That face page was not found in this drawing.");
                if (Proof3DArt.Exporting) throw new ToolStop(DrawingChanged);
                Log.Write("3d proof: picture the old way asked for " + key);
                return Proof3DArt.Export(d, new List<string> { stone }, true, one, Proof3DArt.ForProof, "picture");
            });
        }
    }
}
