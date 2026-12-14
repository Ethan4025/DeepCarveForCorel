using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DeepCarve.Corel.Tools;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel
{
    /// <summary>
    /// The Library tab of the DeepCarve Orders docker (round 3 of the templates build, owner 2026-12-09): the shop library's
    /// monument templates and emblems as cards, and the library tools run with the tab's own values. Actions (WebBridge):
    /// <list type="bullet">
    /// <item><c>library.list {kind}</c>: { folder, reachable, message, admin, folders[], items[] } (details only, no pictures)</item>
    /// <item><c>library.thumb {kind, folder, number}</c>: { png } as a data text, asked per card as it shows</item>
    /// <item><c>library.suggest {kind}</c>: { number, folder, shopOnly, selected } for the save form</item>
    /// <item><c>library.save {kind, number, name, folder, tags, replace?}</c>: { ok, message } or { ask } when the number is taken</item>
    /// <item><c>library.place {kind, folder, number, height?}</c>, <c>library.replaceEmblem {folder, number}</c>,
    /// <c>library.resize {width, height}</c>: { ok, message }</item>
    /// <item><c>library.delete {kind, folder, number}</c>: moves the design to Deleted (DeepCarve admins only)</item>
    /// <item><c>library.onlineList {kind, q, folder}</c>: the online library (<see cref="OnlineLibrary.List"/>): { linked, read,
    /// message, folder, folders[], items[], total }, from the kept catalogue only (no website call)</item>
    /// <item><c>library.onlinePlace {kind, id, height?}</c>: ONE listed online design fetched (or taken from the encrypted
    /// cache) and placed as library.place places a shop design: { ok, message }</item>
    /// </list>
    /// library.save also takes <c>online</c> (true: "Also put it in our online library") and <c>audience</c> ("org" or
    /// "children"): after a good save the design goes to <see cref="OnlineUpload.SendAsync"/> and its words are added.
    /// Save, place, replaceEmblem, resize, delete and onlinePlace need an active subscription, like Import Monu-Cad; list,
    /// thumb and online do not. The page can only name designs the library lists (<see cref="LibraryStore.Find"/>,
    /// <see cref="OnlineLibrary.Find"/>).
    /// </summary>
    internal static class LibraryBridge
    {
        internal const string List = "library.list", Thumb = "library.thumb", Suggest = "library.suggest", Save = "library.save",
                              Place = "library.place", ReplaceEmblem = "library.replaceEmblem", Resize = "library.resize", Delete = "library.delete",
                              Online = "library.onlineList", OnlinePlace = "library.onlinePlace";

        /// <summary>The actions answered here (Import Monu-Cad stays in WebBridge).</summary>
        internal static bool Handles(string action) =>
            action == List || action == Thumb || action == Suggest || action == Save || action == Place ||
            action == ReplaceEmblem || action == Resize || action == Delete || action == Online || action == OnlinePlace;

        /// <summary>The actions that need an active DeepCarve subscription (WebBridge.LockedAction).</summary>
        internal static bool Locked(string action) =>
            action == Save || action == Place || action == ReplaceEmblem || action == Resize || action == Delete || action == OnlinePlace;

        /// <summary>The actions that only read or move files: autosave does not wait for them.</summary>
        internal static bool FilesOnly(string action) => action == List || action == Thumb || action == Delete || action == Online;

        internal static async Task<object> RunAsync(string action, JObject payload)
        {
            payload = payload ?? new JObject();
            var kind = (string)payload["kind"] == LibraryItem.Emblem ? LibraryItem.Emblem : LibraryItem.Monument;
            switch (action)
            {
                case List: return await ListAsync(kind);
                case Thumb: return await ThumbAsync(kind, (string)payload["folder"], (string)payload["number"]);
                case Suggest:
                    if (ToolKit.Running || ToolCatalog.Active) return new { error = WindowBridge.BusyWords };
                    try { return LibrarySave.Suggest(kind); }
                    catch (ToolStop stop) { return new { error = stop.Message }; }
                case Save:
                {
                    var saved = RunTool(kind == LibraryItem.Emblem ? LibraryTools.SaveEmblemId : LibraryTools.SaveTemplateId, new Dictionary<string, object>
                    {
                        ["number"] = (string)payload["number"] ?? "", ["name"] = (string)payload["name"] ?? "",
                        ["folder"] = (string)payload["folder"] ?? "", ["tags"] = (string)payload["tags"] ?? "",
                        ["replace"] = Bool(payload["replace"])
                    });
                    if (!Bool(payload["online"]) || !(saved is ToolAnswer done) || done.cancelled) return saved;
                    return await SendOnlineAsync(kind, (string)payload["folder"], (string)payload["number"], (string)payload["audience"], done);
                }
                case Online:
                    return OnlineLibrary.List(kind, (string)payload["q"] ?? "", (string)payload["folder"] ?? "");
                case OnlinePlace:
                    return await OnlinePlaceAsync(kind, (string)payload["id"], Num(payload["height"]));
                case Place:
                {
                    var path = PathOf(kind, (string)payload["folder"], (string)payload["number"], out var why);
                    if (path == null) return new { error = why };
                    return RunTool(LibraryTools.PlaceId, new Dictionary<string, object> { ["path"] = path, ["height"] = Num(payload["height"]) });
                }
                case ReplaceEmblem:
                {
                    var path = PathOf(LibraryItem.Emblem, (string)payload["folder"], (string)payload["number"], out var why);
                    if (path == null) return new { error = why };
                    return RunTool(LibraryTools.ReplaceEmblemId, new Dictionary<string, object> { ["path"] = path });
                }
                case Resize:
                    return RunTool(LibraryTools.ResizeId, new Dictionary<string, object> { ["w"] = Num(payload["width"]), ["h"] = Num(payload["height"]) });
                case Delete:
                    return DeleteOne(kind, (string)payload["folder"], (string)payload["number"]);
                default:
                    return new { error = "Unknown action '" + action + "'" };
            }
        }

        // ------------------------------------------------------------------ reading the library (files only)

        private static async Task<object> ListAsync(string kind)
        {
            var root = LibraryStore.Root;          // the setting, read on CorelDRAW's thread
            bool admin = IsAdmin();
            bool linked = OnlineLibrary.Linked();   // the save form offers "Also put it in our online library" only then
            try { LibraryStore.MustReach(root); }
            catch (ToolStop stop)
            {
                return new { folder = root, reachable = false, message = stop.Message, admin, linked, folders = new string[0], items = new object[0] };
            }
            // the folder files off CorelDRAW's thread: a slow network share does not hold CorelDRAW
            return await Task.Run(() =>
            {
                try
                {
                    try { LibraryStore.EnsureStarting(root); } catch (Exception ex) { Log.Write("library: starting folders not made: " + ex.Message); }
                    var folders = LibraryStore.Folders(root, kind);
                    var items = LibraryStore.List(root, kind).Select(it => Card(root, it)).ToList();
                    // a .cdr put in a folder by hand, with no details file: listed by its file name (owner, 2026-12-09)
                    foreach (var f in folders)
                    {
                        var dir = LibraryStore.FolderDir(root, kind, f);
                        foreach (var cdr in Directory.GetFiles(dir, "*.cdr"))
                        {
                            var n = Path.GetFileNameWithoutExtension(cdr);
                            if (n.EndsWith(".saving", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Backup_of_", StringComparison.OrdinalIgnoreCase)) continue;
                            if (File.Exists(Path.ChangeExtension(cdr, ".json"))) continue;
                            var bare = LibraryStore.Find(root, kind, f, n);
                            if (bare != null) items.Add(Card(root, bare));
                        }
                    }
                    return (object)new { folder = root, reachable = true, admin, linked, folders, items };
                }
                catch (Exception ex)
                {
                    Log.Write("library: not listed: " + ex.Message);
                    return new { folder = root, reachable = false, message = LibraryStore.CantReach(root) + " (" + ex.Message + ")", admin, linked,
                                 folders = new string[0], items = new object[0] };
                }
            });
        }

        /// <summary>One card's details: no prices and no customer data are ever in a details file (owner, 2026-12-09).</summary>
        private static object Card(string root, LibraryItem it) => new
        {
            kind = it.Kind, number = it.Number, name = it.Name, folder = it.Folder, tags = it.Tags,
            width = it.Width, height = it.Height, main = it.Main == null ? null : new { w = it.Main.W, h = it.Main.H },
            pieces = it.Pieces, emblems = it.Emblems,
            lettering = (it.Letters ?? new List<LibraryItem.Lettering>()).Select(l => new { role = l.Role, words = l.Words }).ToList(),
            source = it.Source, sourceFile = it.SourceFile, shopOnly = it.ShopOnly, version = it.Version, saved = it.Saved,
            thumb = File.Exists(LibraryStore.FileOf(root, it, ".png"))
        };

        private static async Task<object> ThumbAsync(string kind, string folder, string number)
        {
            var root = LibraryStore.Root;
            return await Task.Run(() =>
            {
                var it = LibraryStore.Find(root, kind, folder, number);
                return (object)new { png = LibraryStore.ThumbData(root, it) };
            });
        }

        // ------------------------------------------------------------------ the tools, with the tab's values

        /// <summary>The .cdr of a listed design, or null with the words why.</summary>
        private static string PathOf(string kind, string folder, string number, out string why)
        {
            why = null;
            var root = LibraryStore.Root;
            try { LibraryStore.MustReach(root); } catch (ToolStop stop) { why = stop.Message; return null; }
            var it = LibraryStore.Find(root, kind, folder, number);
            var path = it == null ? null : LibraryStore.FileOf(root, it, ".cdr");
            if (path == null || !File.Exists(path))
            {
                why = "Design " + (number ?? "") + " is not in the shop library any more. The list is shown again.";
                return null;
            }
            return path;
        }

        /// <summary>Runs a Library tool as the DeepCarve window runs tools (subscription, one at a time), with the tab's
        /// values instead of its form, and answers with its note.</summary>
        private static object RunTool(string id, Dictionary<string, object> values)
        {
            // a DeepCarve tool waiting for clicks or a question (its undo step still open): never a second step inside it
            if (ToolKit.Running || ToolCatalog.Active) return new { error = WindowBridge.BusyWords };
            LibraryTools.ClearLast();
            try { ToolCatalog.RunForWindow(id, new ToolArgs { Values = values }); }
            catch (ToolStop stop) { return new { error = stop.Message }; }
            if (LibraryTools.LastAsk != null) return new { ask = LibraryTools.LastAsk };
            var note = LibraryTools.LastNote;
            return new ToolAnswer { message = note, cancelled = note == null };
        }

        /// <summary>A tool that ran: { ok, message, cancelled } (cancelled: it stopped without a note).</summary>
        private sealed class ToolAnswer
        {
            public bool ok = true;
            public string message;
            public bool cancelled;
        }

        // ------------------------------------------------------------------ the online library

        /// <summary>
        /// "Also put it in our online library": the design just saved goes to <see cref="OnlineUpload.SendAsync"/> with who
        /// sees it ("org" or "children"; never anything else). Its words are added to the save's note; the save itself
        /// stands either way. A shop-only design (Monu-Cad) is never sent.
        /// </summary>
        private static async Task<object> SendOnlineAsync(string kind, string folder, string number, string audience, ToolAnswer done)
        {
            string words;
            try
            {
                audience = audience == "children" ? "children" : "org";
                var root = LibraryStore.Root;
                var it = LibraryStore.Find(root, kind, folder, LibraryStore.SafeName(number));
                if (!OnlineLibrary.Linked()) words = "Not put in the online library: " + OnlineLibrary.NotLinkedWords;
                else if (it == null) words = "Not put in the online library: the saved design was not found in the shop library.";
                else if (!LibrarySync.MaySync(it)) words = "Not put in the online library: it is marked Shop only (Monu-Cad), so it stays in this shop.";
                else
                {
                    var r = await OnlineUpload.SendAsync(it, LibraryStore.FileOf(root, it, ".cdr"), LibraryStore.FileOf(root, it, ".png"), audience);
                    if (r != null && r.Ok)
                    {
                        words = "Put in your online library" + (audience == "children" ? " for your child accounts." : " for your organization.");
                        Log.Write("online library: sent " + it.Kind + " " + it.Number + " (" + audience + ")" + (string.IsNullOrEmpty(r.Id) ? "" : " as " + r.Id));
                    }
                    else
                    {
                        words = "Not put in the online library: " + (string.IsNullOrWhiteSpace(r?.Message) ? "it did not go." : r.Message.Trim().TrimEnd('.') + ".");
                        Log.Write("online library: " + it.Kind + " " + it.Number + " not sent: " + r?.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("online library: send failed: " + ex);
                words = "Not put in the online library (" + ex.Message + ").";
            }
            done.message = string.IsNullOrEmpty(done.message) ? words : done.message + "\n\n" + words;
            return done;
        }

        /// <summary>
        /// Place from the online library: the listed item (never another id), ONE file fetched or taken from the encrypted
        /// cache, decrypted to a temporary .cdr, placed as library.place places a shop design, the temporary file deleted.
        /// </summary>
        private static async Task<object> OnlinePlaceAsync(string kind, string id, double? height)
        {
            if (ToolKit.Running || ToolCatalog.Active) return new { error = WindowBridge.BusyWords };
            if (!OnlineLibrary.Linked(out var key, out var machine)) return new { error = OnlineLibrary.NotLinkedWords };
            var e = OnlineLibrary.Find(kind, id);
            if (e == null) return new { error = "This design is not in your online library any more. The list is shown again." };
            if (height != null && (height < 0 || height > 400)) return new { error = "Type a height from 0 to 400 in." };
            string temp;
            try { temp = await OnlineLibrary.TakeAsync(e, key, machine, System.Threading.CancellationToken.None); }
            catch (ToolStop stop) { return new { error = stop.Message }; }
            catch (Exception ex)
            {
                Log.Write("online library: " + id + " not brought in: " + ex);
                return new { error = "The design could not be brought in from the online library (" + ex.Message + ")." };
            }
            try
            {
                var values = new Dictionary<string, object> { ["path"] = temp, ["item"] = OnlineLibrary.AsItem(e) };
                if (e.Kind == LibraryItem.Emblem) values["height"] = height;
                return RunTool(LibraryTools.PlaceId, values);
            }
            finally { OnlineLibrary.DropTemp(temp); }
        }

        /// <summary>Delete: the design's files move to &lt;library&gt;\Deleted (nothing is erased). DeepCarve admins only.</summary>
        private static object DeleteOne(string kind, string folder, string number)
        {
            try { LibrarySave.MustBeAdmin(); } catch (ToolStop stop) { return new { error = stop.Message }; }
            var root = LibraryStore.Root;
            try { LibraryStore.MustReach(root); } catch (ToolStop stop) { return new { error = stop.Message }; }
            var it = LibraryStore.Find(root, kind, folder, number);
            if (it == null) return new { error = "Design " + (number ?? "") + " is not in the shop library any more." };
            try
            {
                var to = LibraryStore.Delete(root, it);
                if (to == null) return new { error = "Design " + it.Number + " has no files to move." };
                Log.Write("library: deleted " + it.Kind + " " + it.Number + " from " + it.Folder + " (moved to Deleted)");
                return new { ok = true, message = "Moved " + LibraryItem.KindWord(it.Kind) + " " + it.Number + " to " + Path.GetDirectoryName(to) + ". Move it back in Explorer to bring it back." };
            }
            catch (Exception ex)
            {
                Log.Write("library: delete failed: " + ex.Message);
                return new { error = "Design " + it.Number + " could not be moved to Deleted (" + ex.Message + ")." };
            }
        }

        private static bool IsAdmin()
        {
            try { return ShapeBuilder.ShapeBuilderTools.Admin; } catch { return false; }
        }

        private static bool Bool(JToken t)
        {
            try { return t != null && t.Type == JTokenType.Boolean && (bool)t; } catch { return false; }
        }

        private static double? Num(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return null;
            try
            {
                if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) return (double)t;
                if (double.TryParse((string)t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) return d;
            }
            catch { }
            return null;
        }
    }
}
