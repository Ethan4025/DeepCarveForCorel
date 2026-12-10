using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeepCarve.Corel;
using DeepCarve.Corel.Artboards;
using DeepCarve.Corel.Proofs;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace DeepCarve.Files
{
    /// <summary>
    /// The host side of the page for DeepCarve Files: the same { id, action, payload } messages as the
    /// docker's WebBridge, with files from Windows folders in place of the CorelDRAW selection.
    /// </summary>
    public sealed class FilesBridge
    {
        private static JsonSerializerSettings Json => WebBridge.Json;     // the same camelCase settings as the docker's
        // Open works for documents, pictures and artwork only; anything else (programs, scripts, installers,
        // shortcuts, unknown types) is reached with Show in folder: this program never starts one itself.
        private static readonly HashSet<string> Opened = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic", ".svg",
            ".dxf", ".dwg", ".plt", ".eps", ".ai", ".cdr", ".cdt", ".cmx", ".psd",
            ".txt", ".csv", ".rtf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods"
        };
        private const int MaxEntries = 2000, MaxOrderFiles = 400;

        private readonly DeepCarve.Corel.Connection.IDeepCarveClient _client;
        private readonly ProofService _proofs;
        private readonly FilesSettings _settings;
        private readonly Window _window;
        private readonly Action<string> _postToPage;
        private readonly Action _showPrintDialog;

        public FilesBridge(DeepCarve.Corel.Connection.IDeepCarveClient client, ProofService proofs, FilesSettings settings, Window window,
                           Action<string> postToPage, Action showPrintDialog)
        {
            _client = client; _proofs = proofs; _settings = settings; _window = window;
            _postToPage = postToPage; _showPrintDialog = showPrintDialog;
            // the subscription lock changed (shared license file, same check as in CorelDRAW): the page shows or hides its
            // note; notes from the sign-in checks (a shop setup updated, or why not) are shown on the page. Only the newest
            // bridge listens: one made before is unhooked.
            if (_lockHandler != null) DeepCarve.Corel.SubscriptionLock.Changed -= _lockHandler;
            if (_noticeHandler != null) DeepCarve.Shared.Subscription.Notice -= _noticeHandler;
            _lockHandler = () => _postToPage(WebBridge.SubscriptionEvent());
            _noticeHandler = (s, text) => { if (!string.IsNullOrWhiteSpace(text)) _postToPage(WebBridge.NoteEvent(text)); };
            DeepCarve.Corel.SubscriptionLock.Changed += _lockHandler;
            DeepCarve.Shared.Subscription.Notice += _noticeHandler;
        }

        private static Action _lockHandler;                          // the newest bridge's; replaced by the next one
        private static EventHandler<string> _noticeHandler;

        public async Task HandleMessageAsync(string json, string droppedPath)
        {
            JObject msg;
            try { msg = JObject.Parse(json); } catch { Log.Write("files bridge: message not JSON"); return; }
            var id = (string)msg["id"];
            var action = (string)msg["action"];
            var payload = msg["payload"] as JObject ?? new JObject();
            if (action == null) return;
            // the file a proof is made from, proofs, plot files and uploads need an active DeepCarve subscription
            // (sign in / out, the orders, the saved files and folders and the settings stay open)
            var locked = WebBridge.LockedReply(id, action);
            if (locked != null) { _postToPage(locked); return; }

            object result;
            try
            {
                switch (action)
                {
                    case "ready":
                        await _client.ConnectAsync();         // the sign-in kept by the browser has been read
                        result = new { connected = _client.IsConnected, account = WebBridge.AccountOf(_client), site = _client.Site,
                                       sample = !_client.IsConnected, standalone = true, keepOnTop = _settings.KeepOnTop };
                        break;
                    // ---- answered the same way by the Orders docker (Docker\OrderActions.cs in the add-on); orders read are not kept here
                    case "getAccount":
                    case "proofFooter":
                    case "signIn":
                    case "signOut":
                    case "searchOrders":
                    case "refreshOrders":
                    case "getOrder":
                    case "uploadProof":
                    case "uploadPlot":
                    case "listPlots":
                    case "listProofs":
                    case "revealFile":
                        result = await OrderActions.RunAsync(action, payload, _client, _proofs);
                        break;

                    // ---- the file a proof or plot job is made from ----
                    case "pickFile":              // the Windows Open dialog
                    {
                        var path = PickFile((string)payload["kind"]);
                        // a photo or other picture is asked about first (Ceramic, Etching or Other): the page sends it to
                        // checkPicture; "Other / just save it" brings it back here as useFile, the old way
                        result = path == null ? (object)new { cancelled = true }
                               : (bool?)payload["plain"] != true && PictureSlots.IsPicture(path) ? new { picked = path }
                               : (object)new { artwork = _proofs.CaptureFile(path, (string)payload["kind"]) };
                        break;
                    }
                    case "dropFile":              // a file dragged onto the page from a Windows folder
                        if (droppedPath == null)
                            throw new InvalidOperationException("Drag one file from a Windows folder, or press Choose file.");
                        result = new { artwork = _proofs.CaptureFile(droppedPath, (string)payload["kind"]) };
                        break;
                    case "useFile":               // a file picked on the Files tab
                        result = new { artwork = _proofs.CaptureFile((string)payload["path"], (string)payload["kind"]) };
                        break;
                    case "getArtwork":
                        throw new InvalidOperationException("Drag a file here, or press Choose file.");

                    case "submitProof":
                    {
                        var items = (payload["itemNumbers"] as JArray ?? new JArray()).Select(t => (int)t).ToList();
                        var proof = _proofs.Save(
                            (string)payload["orderId"], items, (bool?)payload["wholeOrder"] ?? true,
                            (int?)payload["version"] ?? 1, (string)payload["notes"],
                            (bool?)payload["send"] ?? true, (string)payload["format"],
                            sample: !_client.IsConnected);      // signed out: the order is a sample order
                        var order = await _client.RecordProofAsync(proof);
                        // The proof is saved. The upload (into the order's documents, Design Proof) comes after it and never undoes it.
                        var up = await ProofUploader.UploadAsync(_client, _proofs, proof);
                        result = new { proof = up.Proof, order, upload = OrderActions.UploadReply(up.Ok, up.Message, up.HereOnly) };
                        break;
                    }
                    case "submitPlot":
                    {
                        var plot = _proofs.SavePlot((string)payload["orderId"], (int?)payload["itemNumber"] ?? 0,
                                                    (int?)payload["slot"] ?? 1, (string)payload["notes"], (string)payload["format"],
                                                    sample: !_client.IsConnected);      // signed out: the order is a sample order
                        var order = await _client.RecordPlotAsync(plot);
                        // The plot file is saved. The upload (into the order's documents, Cut File) comes after it and never undoes it.
                        var up = await ProofUploader.UploadPlotAsync(_client, _proofs, plot);
                        result = new { plot = up.Plot ?? plot, order, upload = OrderActions.UploadReply(up.Ok, up.Message, up.HereOnly) };
                        break;
                    }
                    case "printProof":
                        _showPrintDialog();
                        result = new { ok = true };
                        break;
                    // ---- ceramic and etching pictures (Proofs\PictureService.cs): asked, saved, uploaded to the Documents
                    case "pictureSlots":
                    case "checkPicture":
                    case "pickPicture":
                    case "savePicture":
                    case "uploadPicture":
                    case "listPictures":
                        result = await PictureActions.RunAsync(action, payload, droppedPath, _client, PictureService.Default, _window);
                        break;

                    // ---- saved files and folders ----
                    case "openFile":              // a saved proof or plot file, in the program Windows uses for it
                    {
                        _proofs.FindFile((string)payload["kind"], (string)payload["id"], out _, out var file);
                        OpenPath(file);
                        result = new { ok = true };
                        break;
                    }
                    case "placeFile":
                        throw new InvalidOperationException("Placing a file on the artboard is done from the DeepCarve Orders docker in CorelDRAW.");
                    case "dragOut":               // a file dragged out of the window: { kind, id } (a piece's saved file) or { path }
                    {                             // (a file of the order's folder or the Files tab), onto CorelDRAW's drawing or any program
                        string dragged; bool downloaded = false;
                        var given = (string)payload["path"];
                        if ((string)payload["kind"] == "stagefile")       // a stage tab's file (owner, 2026-12-09), downloaded first
                        {
                            var sf = await DeepCarve.Corel.Production.StageBridge.FileAsync(payload);
                            dragged = sf.Item1; downloaded = sf.Item2;
                        }
                        else if (!string.IsNullOrEmpty(given))
                        {
                            if (!File.Exists(given)) throw new InvalidOperationException("The file is no longer there: " + given);
                            dragged = given;
                        }
                        else
                        {
                            var found = await LocalFiles.ResolveAsync(_proofs, (string)payload["kind"], (string)payload["id"]);
                            dragged = found.Path; downloaded = found.Downloaded;
                        }
                        // the Windows drag runs its own message loop: start it after WebView2's message event has
                        // returned (posted to the UI thread), never inside it
                        await Task.Yield();
                        var drag = FileDrag.Start(_window, dragged);
                        result = new { started = drag.Started, dropped = drag.Dropped, file = drag.File, downloaded, note = drag.Note };
                        break;
                    }
                    // ---- stage tabs (owner, 2026-12-09): the line items at a production step, with their files (add-on Production\StageBridge.cs)
                    case "getStageTabs":
                    case "setStageTabs":
                    case "stageSteps":
                    case "stageDocTypes":
                    case "stageList":
                    case "stageOpen":
                    case "stageUpload":           // a file dropped on a line item: into the tab's bucket of that order
                    case "stageAdvance":
                    case "stageSignIn":
                    case "stageSignOut":
                        result = await DeepCarve.Corel.Production.StageBridge.RunAsync(action, payload, droppedPath);
                        break;
                    case "openFolder":            // the order's folder, in Windows
                    {
                        var dir = OrderDir((string)payload["orderId"]);
                        Directory.CreateDirectory(dir);
                        Process.Start("explorer.exe", "\"" + dir + "\"");
                        result = new { ok = true, folder = dir };
                        break;
                    }
                    case "orderFiles":
                        result = OrderFiles((string)payload["orderId"]);
                        break;
                    case "listDir":
                        result = ListDir((string)payload["path"]);
                        break;
                    case "openPath":
                        OpenPath((string)payload["path"]);
                        result = new { ok = true };
                        break;
                    case "revealPath":
                        Reveal((string)payload["path"]);
                        result = new { ok = true };
                        break;

                    // ---- settings ----
                    case "getKeepOnTop":          // the pin at start-up: answers at once (no sign-in or network wait)
                        result = new { keepOnTop = _settings.KeepOnTop };
                        break;
                    case "getSettings":
                        result = new { settings = SettingsState(), plotRules = await _client.GetPlotRulesAsync() };
                        break;
                    case "chooseLocalFolder":     // the Windows folder dialog; answers { cancelled } or the saved setting
                    {
                        var chosen = PickFolder();
                        result = chosen == null ? (object)new { cancelled = true, settings = SettingsState() } : SetLocalFolder(chosen);
                        break;
                    }
                    case "openLocalFolder":       // the local documents folder, in Windows
                    {
                        var lf = LocalFiles.Folder;
                        var bad = LocalFiles.CheckWritable(lf);
                        if (bad != null && !Directory.Exists(lf)) throw new InvalidOperationException(bad);
                        Process.Start("explorer.exe", "\"" + lf + "\"");
                        result = new { ok = true, folder = lf };
                        break;
                    }
                    case "setSettings":
                    {
                        if (payload["localFolder"] != null) { result = SetLocalFolder((string)payload["localFolder"]); break; }
                        bool old = _settings.KeepOnTop;
                        _settings.KeepOnTop = (bool?)payload["keepOnTop"] ?? old;
                        try { _settings.Save(); }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                        {
                            // say what failed: the setting, not a folder or file the user opened
                            _settings.KeepOnTop = old;
                            Log.Write("files: keep on top not saved: " + ex.Message);
                            result = new { error = "Keep on top could not be saved, so it stays as it was. " +
                                (ex is UnauthorizedAccessException ? "Windows does not allow changing the settings file (is it read-only?): " : ex.Message + " ") +
                                FilesSettings.SettingsFile };
                            break;
                        }
                        catch { _settings.KeepOnTop = old; throw; }
                        _window.Topmost = _settings.KeepOnTop;
                        result = new { settings = SettingsState() };
                        break;
                    }
                    case "takeCommand":
                        result = new { };
                        break;

                    // ---- the page's own top bar (no Windows title bar): { do: drag | maximize | minimize | close } ----
                    case "window":
                        // moving runs Windows' own loop: start it after WebView2's message event has returned, like dragOut
                        await Task.Yield();
                        result = WindowFrame.Run(_window, (string)payload["do"]);
                        break;

                    // ---- More > Check order layout (OrderLayoutProbe.cs): one read-only GET, a layout with no order values ----
                    case "orderLayout":
                        result = await OrderLayoutProbe.RunAsync(_client, AddonRuntime.Session, (string)payload["orderNumber"]);
                        break;
                    case "openSupportFolder":
                        OrderLayoutProbe.OpenFolder();
                        result = new { ok = true, folder = OrderLayoutProbe.Folder };
                        break;
                    default:
                        result = new { error = "Not available in DeepCarve Files: '" + action + "'" };
                        break;
                }
            }
            catch (UnauthorizedAccessException)
            {
                result = new { error = "Windows does not allow this program to open that folder or file." };
            }
            catch (Exception ex)
            {
                result = new { error = ex.Message };
            }
            _postToPage(JsonConvert.SerializeObject(new { id, payload = result }, Json));
        }

        // ---- the local documents folder ---------------------------------------------

        /// <summary>The settings the page shows: keep on top, and the local documents folder (where it is, which setting
        /// chose it, and whether this program can save there).</summary>
        private object SettingsState()
        {
            var folder = LocalFiles.Folder;
            var own = (_settings.LocalFolder ?? "").Trim();
            var from = own.Length > 0 ? "files" : LocalFiles.AddonSetting.Length > 0 ? "corel" : "default";
            // a folder set here that cannot be used (not a whole name) falls back to the default: say so
            string problem = null;
            if (own.Length > 0 && LocalFiles.FullFolder(own, out var why) == null) problem = why + " The default folder is used.";
            if (problem == null) problem = LocalFiles.CheckWritable(folder);
            return new
            {
                keepOnTop = _settings.KeepOnTop,
                localFolder = folder,
                localFolderSet = own,
                localFolderFrom = from,
                localFolderDefault = LocalFiles.DefaultFolder,
                localFolderOk = problem == null,
                localFolderNote = problem
            };
        }

        /// <summary>Saves the local documents folder ("" = back to the default) after checking a file can be saved there.</summary>
        private object SetLocalFolder(string typed)
        {
            var old = _settings.LocalFolder;
            string value = null;
            if (!string.IsNullOrWhiteSpace(typed))
            {
                var full = LocalFiles.FullFolder(typed, out var problem);
                if (full == null) return new { error = problem, settings = SettingsState() };
                var bad = LocalFiles.CheckWritable(full);
                if (bad != null) return new { error = bad + " The folder stays as it was.", settings = SettingsState() };
                value = full;
            }
            _settings.LocalFolder = value;
            try { _settings.Save(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _settings.LocalFolder = old;
                Log.Write("files: local folder not saved: " + ex.Message);
                return new { error = "The folder could not be saved, so it stays as it was: " + FilesSettings.SettingsFile, settings = SettingsState() };
            }
            Log.Write("files: local documents folder " + (value == null ? "set back to the default" : "set"));
            return new { settings = SettingsState() };
        }

        private string PickFolder()
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Choose the folder to keep a copy of every proof and plot file in: on this PC, another drive or a network location.",
                ShowNewFolderButton = true
            })
            {
                try { var cur = LocalFiles.Folder; if (Directory.Exists(cur)) dlg.SelectedPath = cur; } catch { /* the dialog's own start */ }
                var owner = new OwnerWindow(new System.Windows.Interop.WindowInteropHelper(_window).Handle);
                return dlg.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK ? dlg.SelectedPath : null;
            }
        }

        private sealed class OwnerWindow : System.Windows.Forms.IWin32Window
        {
            public OwnerWindow(IntPtr h) { Handle = h; }
            public IntPtr Handle { get; }
        }

        // ---- choosing a file -------------------------------------------------------

        private string PickFile(string kind)
        {
            bool plot = kind == "plot";
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = plot ? "Choose the plot file" : "Choose the proof file",
                Filter = plot ? "Plot files (*.svg;*.pdf;*.dxf;*.plt;*.eps)|*.svg;*.pdf;*.dxf;*.plt;*.eps"
                              : "Proof files (*.pdf;*.png;*.jpg;*.jpeg)|*.pdf;*.png;*.jpg;*.jpeg",
                CheckFileExists = true,
                Multiselect = false
            };
            try { if (!string.IsNullOrEmpty(_settings.LastFolder) && Directory.Exists(_settings.LastFolder)) dlg.InitialDirectory = _settings.LastFolder; }
            catch { /* the dialog opens where Windows puts it */ }
            if (dlg.ShowDialog(_window) != true) return null;
            try { _settings.LastFolder = Path.GetDirectoryName(dlg.FileName); _settings.Save(); }
            catch (Exception ex) { Log.Write("files: last folder not saved: " + ex.Message); }
            return dlg.FileName;
        }

        // ---- folders ---------------------------------------------------------------

        private static string OrderDir(string orderId)
        {
            if (string.IsNullOrWhiteSpace(orderId)) throw new InvalidOperationException("No order was given.");
            var safe = ProofService.SafeName(orderId);
            // the folder that holds the order's drawing (it may be under a DeepCarve folder used before), else the one set now
            foreach (var d in ArtboardService.OrderFolders(orderId))
            {
                try { if (File.Exists(Path.Combine(d, safe + ".cdr"))) return d; } catch { }
            }
            return Path.Combine(ArtboardService.Root, safe);
        }

        private static bool Hidden(FileSystemInfo f)
            => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;

        private static bool Working(string name)      // files this program and CorelDRAW write while saving
            => name.IndexOf(".tmp-", StringComparison.OrdinalIgnoreCase) >= 0
               || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".preview.png", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".upload.png", StringComparison.OrdinalIgnoreCase);     // the picture once uploaded for a PDF proof (older proofs)

        private static object FileEntry(FileInfo f, string rel) => new
        {
            name = f.Name,
            path = f.FullName,
            rel,
            dir = false,
            size = f.Length,
            modified = f.LastWriteTime.ToString("yyyy-MM-ddTHH:mm:ss"),
            format = ProofService.FormatOf(f.Name),
            proof = ProofService.IsProofFormat(ProofService.FormatOf(f.Name)),
            plot = ProofService.IsPlotFormat(ProofService.FormatOf(f.Name)),
            // owner, 2026-12-10: "3d" for the order's 3D files (its 3D folder, or a .glb, .usdz, .step ... anywhere), else null
            kind = DeepCarve.Corel.Proof3D.Order3D.KindOf(rel, f.Name),
            picture = PictureSlots.IsPicture(f.Name)          // Use for order asks Ceramic or Etching first
        };

        /// <summary>Everything kept in the order's folders: the artboard, proofs, plot files, the 3D files (the order's 3D
        /// folder, where the Shape Builder's Export 3D and Save STEP save; each entry's kind is "3d") and anything added by hand.
        /// After the DeepCarve folder is changed, an order can have files in the folder set now and in one used before:
        /// both are listed (a file from another folder shows that folder).</summary>
        private static object OrderFiles(string orderId)
        {
            var dir = new DirectoryInfo(OrderDir(orderId));
            var dirs = new List<DirectoryInfo> { dir };
            foreach (var p in ArtboardService.OrderFolders(orderId))
                if (!string.Equals(p.TrimEnd('\\'), dir.FullName.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) dirs.Add(new DirectoryInfo(p));
            var files = new List<object>();
            int more = 0;
            bool any = false;
            foreach (var one in dirs)
            {
                if (!one.Exists) continue;
                any = true;
                bool main = ReferenceEquals(one, dir);
                var all = one.EnumerateFiles("*", SearchOption.AllDirectories)
                             .Where(f => !Hidden(f) && !Working(f.Name))
                             .OrderBy(f => f.DirectoryName, StringComparer.OrdinalIgnoreCase)
                             .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase);
                foreach (var f in all)
                {
                    if (files.Count >= MaxOrderFiles) { more++; continue; }
                    var rel = !main ? f.DirectoryName
                            : f.DirectoryName.Length > one.FullName.Length ? f.DirectoryName.Substring(one.FullName.Length).Trim('\\') : "";
                    files.Add(FileEntry(f, rel));
                }
            }
            return new { orderId, folder = dir.FullName, exists = any, files, more };
        }

        private const string ThisPc = "::pc";         // the list of drives, shown as a folder named This PC

        /// <summary>One folder for the Files tab. An empty path means the DeepCarve orders folder.</summary>
        private static object ListDir(string path)
        {
            var root = ArtboardService.Root;
            if (string.IsNullOrWhiteSpace(path)) { Directory.CreateDirectory(root); path = root; }
            if (path == ThisPc)
            {
                var drives = new List<object>();
                foreach (var d in DriveInfo.GetDrives())
                {
                    string label = "";
                    try { if (d.IsReady) label = d.VolumeLabel; } catch { /* a drive that does not answer is still listed */ }
                    drives.Add(new { name = d.Name.TrimEnd('\\') + (string.IsNullOrEmpty(label) ? "" : "  " + label), path = d.RootDirectory.FullName, dir = true, drive = true });
                }
                return new { path = ThisPc, name = "This PC", parent = (string)null, isOrders = false, isPc = true, places = Places(root), entries = drives, more = 0 };
            }
            var dir = new DirectoryInfo(path);
            if (!dir.Exists) throw new InvalidOperationException("The folder was not found: " + path);

            var entries = new List<object>();
            int more = 0;
            foreach (var d in dir.EnumerateDirectories().Where(d => !Hidden(d)).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (entries.Count >= MaxEntries) { more++; continue; }
                entries.Add(new { name = d.Name, path = d.FullName, dir = true, modified = d.LastWriteTime.ToString("yyyy-MM-ddTHH:mm:ss") });
            }
            foreach (var f in dir.EnumerateFiles().Where(f => !Hidden(f) && !Working(f.Name)).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (entries.Count >= MaxEntries) { more++; continue; }
                entries.Add(FileEntry(f, ""));
            }
            return new
            {
                path = dir.FullName,
                name = dir.Parent == null ? dir.FullName : dir.Name,
                parent = dir.Parent?.FullName ?? ThisPc,
                isOrders = string.Equals(dir.FullName.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase),
                places = Places(root),
                entries,
                more
            };
        }

        private static List<object> Places(string root)
        {
            var list = new List<object> { new { name = "Orders", path = root } };
            Action<string, string> add = (name, p) => { if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) list.Add(new { name, path = p }); };
            add("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            add("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            add("Downloads", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            list.Add(new { name = "This PC", path = ThisPc });      // every drive, network drives included
            return list;
        }

        private static void OpenPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("No file was given.");
            if (path == ThisPc) { Process.Start("explorer.exe", "shell:MyComputerFolder"); return; }
            if (Directory.Exists(path)) { Process.Start("explorer.exe", "\"" + path + "\""); return; }
            if (!File.Exists(path)) throw new InvalidOperationException("The file is no longer there: " + path);
            if (!Opened.Contains(Path.GetExtension(path) ?? ""))
                throw new InvalidOperationException("DeepCarve Files opens documents, pictures and artwork files only. Use Show in folder to find " + Path.GetFileName(path) + ".");
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception ex)
            {
                throw new InvalidOperationException("Windows could not open " + Path.GetFileName(path) + " (" + ex.Message.TrimEnd('.') + "). Use Show in folder.");
            }
        }

        private static void Reveal(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("No file was given.");
            if (!File.Exists(path) && !Directory.Exists(path)) throw new InvalidOperationException("It is no longer there: " + path);
            Process.Start("explorer.exe", "/select,\"" + path + "\"");
        }
    }
}
