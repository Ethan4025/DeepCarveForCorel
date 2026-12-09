using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// The shop setup file (*.dcsetup): one file that holds a monument shop's DeepCarve setup (docs\ShopSetupFile.md).
//
// This code is in five source files, each compiled into two programs (linked by name in DeepCarveForCorel.csproj and
// DeepCarveSetup.csproj), so both behave the same: ShopSetupFile.cs (this one: which settings, saving, reading,
// comparing, helpers), ShopSetupTypes.cs (ShopSetup, IShopSetupStore, ShopSetupTargets), ShopSetupFileStore.cs (the
// plain file store), ShopSetupApply.cs (applying, backup and putting back) and ShopSetupSelfTest.cs. The two programs:
//  - the add-on (DeepCarve.dll): Settings docker > Shop > Save shop setup… / Load shop setup… / Put back the settings
//    from before (SettingsBridge, with the add-on's own stores: Tools\ShopSettings.cs, class ShopSetup);
//  - DeepCarveSetup.exe: after installing, a *.dcsetup beside setup (or given on its command line) is applied for the
//    Windows user who runs setup (ShopSetupStep.cs), with the plain file stores (ShopSetupFileStore.cs).
// No CorelDRAW and nothing else of the add-on is used here: only .NET and Newtonsoft.Json.
//
// Safety: a file bigger than 5 MB is not read; a file that is not JSON, has the wrong "type" or a newer "format" is
// refused with a plain message; names this code does not know are ignored; a setting name is only ever a key inside
// tools.json (never a file or folder name); only the DeepCarve settings files of the Windows user are written (and the
// four shop data files of the fixed list below, only where the shop has no copy yet). Nothing about the sign-in (token,
// cookies, email, user name), no window places, recent or last-chosen items, caches, logs or records is ever written
// into a file or taken from one.

namespace DeepCarve.Shared
{
    /// <summary>Save, read, check, compare, apply (with a backup first) and undo a shop setup file.</summary>
    public static partial class ShopSetupFile
    {
        public const string TypeName = "DeepCarve shop setup";
        public const int FormatVersion = 1;
        public const string Extension = ".dcsetup";
        public const string DefaultFileName = "DeepCarve shop setup.dcsetup";
        public const long MaxBytes = 5L * 1024 * 1024;
        /// <summary>The start of a backup folder's name (next to the settings): "Settings before shop setup 2026-12-06 15-04-05".</summary>
        public const string BackupPrefix = "Settings before shop setup ";
        private const string BackupInfoFile = "backup.json", BackupType = "DeepCarve settings backup";

        /// <summary>The order drawing autosave (settings.json).</summary>
        public static readonly string[] AddonNames = { "Autosave", "AutosaveMinutes" };
        /// <summary>The design time tracker (time.json "Settings" only; never the records).</summary>
        public static readonly string[] TimeNames = { "Enabled", "IdleMinutes" };
        /// <summary>DeepCarve Files' own settings (files.json; never its window place or last folder).</summary>
        public static readonly string[] FilesNames = { "KeepOnTop", "LocalFolder" };
        /// <summary>The only shop data files a shop setup can carry (paths under the shop settings folder, or the DeepCarve folder).</summary>
        public static readonly string[] ShopFileNames =
            { "Lettering/font-sets.json", "Lettering/font-groups.json", "Lettering/font-minimums.json", "Granite Fills/granite-colors.json" };

        private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

        // ---------------------------------------------------------------- which settings go into a shop setup

        // "group.name" (letters, digits, '-', '_', more dot parts allowed), as tools.json keys are
        private static readonly Regex KeyShape = new Regex(@"^[a-z][a-z0-9]*(\.[A-Za-z0-9][A-Za-z0-9_-]*)+$", RegexOptions.CultureInvariant);

        // remembered views and last choices of one person, old unused keys, and actions: never in a shop setup
        private static readonly HashSet<string> NotSetup = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "shop.copy-to-shop",
            "fills.favorites", "fills.thumb", "fills.open-colors", "fills.last", "fills.finish-last", "fills.paint-last", "fills.etch-last",
            "lettering.engrave-last", "lettering.font-set-last", "lettering.font-min-last", "lettering.lot-last",
            "text.cap-height", "lines.contour-last", "lines.contour-holes", "lines.contour-corner", "lines.contour-keep", "shapebuilder.last-sizes", "shapebuilder.placed", "paths.deepcarve-before",
            "lettering.count-spaces", "lettering.count-commas", "lettering.count-periods",
            // letter pricing was taken out (2026-12-06); price-family and price-names stay, they carry a shop's count choice over
            "lettering.price-free", "lettering.price-per-letter", "lettering.price-family-rate", "lettering.price-names-rate",
            // "Changed in DeepCarve": the orders THIS PC has opened and what it saw (2026-12-07); another PC keeps its own
            "orders.seen",
            // order change requests (round 7, batch cr): this PC's switch, the requests it sent and the order item of each
            // stone's piece; another PC keeps its own
            "orders.change-requests", "orders.requests", "shapebuilder.orderLines",
        };

        // a key naming one of these is about a person or a sign-in, a window, or a remembered list: never in a shop setup
        private static readonly string[] NotSetupWords =
        {
            "token", "cookie", "password", "secret", "email", "e-mail", "session", "signin", "sign-in", "login", "account",
            "username", "user-name", "window", "recent", "cache", "history",
        };

        private static readonly Regex EmailLike = new Regex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", RegexOptions.CultureInvariant);

        /// <summary>True for a tools.json key that belongs in a shop setup (a setting or a tool's starting value).</summary>
        public static bool IsSetupKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length > 100 || !KeyShape.IsMatch(key)) return false;
            if (NotSetup.Contains(key)) return false;
            var k = key.ToLowerInvariant();
            if (k.StartsWith("ui.") || k.EndsWith("-last") || k.EndsWith(".last") || k.Contains(".last-")) return false;
            foreach (var w in NotSetupWords) if (k.Contains(w)) return false;
            return true;
        }

        /// <summary>True when a value holds something like an email address anywhere (never written or read).</summary>
        private static bool HoldsEmail(JToken v)
        {
            if (v == null) return false;
            if (v.Type == JTokenType.String) return EmailLike.IsMatch((string)v ?? "");
            if (v is JContainer c) return c.Descendants().Any(d => d.Type == JTokenType.String && EmailLike.IsMatch((string)d ?? ""));
            return false;
        }

        /// <summary>True when a value holds a path inside the Windows profile folder given (C:\Users\name\...).</summary>
        public static bool HoldsProfilePath(JToken v, string profile) => HoldsProfilePath(v, new[] { profile });

        /// <summary>True when a value holds a path inside any of the person's own folders given (the profile, and
        /// Documents, Desktop or OneDrive when they were moved outside it).</summary>
        public static bool HoldsProfilePath(JToken v, IEnumerable<string> roots)
        {
            var list = (roots ?? Enumerable.Empty<string>()).Where(r => !string.IsNullOrWhiteSpace(r)).ToList();
            if (v == null || list.Count == 0) return false;
            if (v.Type == JTokenType.String) return list.Any(r => InProfile((string)v, r));
            if (v is JContainer c) return c.Descendants().Any(d => d.Type == JTokenType.String && list.Any(r => InProfile((string)d, r)));
            return false;
        }

        private static bool InProfile(string s, string profile)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim().Trim('"');
            if (s.IndexOf('%') >= 0)
            {
                if (s.IndexOf("%USERPROFILE%", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("%APPDATA%", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("%LOCALAPPDATA%", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("%HOMEPATH%", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
                try { s = Environment.ExpandEnvironmentVariables(s); } catch { }
            }
            if (!(s.Length >= 3 && char.IsLetter(s[0]) && s[1] == ':' && (s[2] == '\\' || s[2] == '/'))) return false;   // not a folder on a drive
            string full, root;
            try { full = System.IO.Path.GetFullPath(s).TrimEnd('\\', '/'); root = System.IO.Path.GetFullPath(profile).TrimEnd('\\', '/'); }
            catch { return false; }
            return full.Equals(root, StringComparison.OrdinalIgnoreCase) || full.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // ---------------------------------------------------------------- saving one

        /// <summary>What a shop setup is made from.</summary>
        public sealed class Source
        {
            /// <summary>Every setting and tool starting value, as in use now (the shop's value where the shop folder has one).</summary>
            public IDictionary<string, JToken> Settings;
            public IShopSetupStore Addon, TimeTracker, Files;
            /// <summary>Shop data file name -> the file to read it from (null or missing: left out).</summary>
            public Func<string, string> ShopFile;
            /// <summary>The Windows profile folder of the person saving it: folders inside it are left out.</summary>
            public string Profile;
            /// <summary>More folders of that person that may sit outside the profile (Documents or Desktop moved to
            /// another drive, OneDrive ...): folders inside them are left out too.</summary>
            public List<string> MoreProfileFolders = new List<string>();
            public string SavedWith;
            /// <summary>Optional: a setting's allowed range, { min, max } or { choices: [...] }, written beside the values
            /// so a program without its own checks (DeepCarveSetup.exe) can check them the same way.</summary>
            public Func<string, JToken> Ranges;
        }

        /// <summary>What was saved: how many values, and the settings left out because their folder is inside the profile.</summary>
        public sealed class Saved
        {
            public string Path;
            public int Count;
            /// <summary>Of <see cref="Count"/>: settings at their starting value here (JSON null in the file: the PC that
            /// loads it goes back to the starting value too).</summary>
            public int AtStart;
            public List<string> LeftOutFolders = new List<string>();
            public string Text;
        }

        /// <summary>Makes a shop setup (the file's JSON) from the stores. <paramref name="leftOut"/>: keys left out
        /// because they name a folder inside the profile.</summary>
        public static JObject Build(Source src, DateTime nowUtc, out List<string> leftOut, out int count) => Build(src, nowUtc, out leftOut, out count, out _);

        /// <summary>As above; <paramref name="atStart"/>: settings written as JSON null (at their starting value here).</summary>
        public static JObject Build(Source src, DateTime nowUtc, out List<string> leftOut, out int count, out int atStart)
        {
            leftOut = new List<string>();
            atStart = 0;
            var roots = new List<string> { src.Profile };
            if (src.MoreProfileFolders != null) roots.AddRange(src.MoreProfileFolders);
            var settings = new JObject();
            foreach (var kv in (src.Settings ?? new Dictionary<string, JToken>()).OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var v = kv.Value;
                if (v == null || v.Type == JTokenType.Undefined || !IsSetupKey(kv.Key)) continue;
                // JSON null: at its starting value on this PC, so the PC that loads it goes back to the starting value too
                if (v.Type == JTokenType.Null) { settings[kv.Key] = JValue.CreateNull(); atStart++; continue; }
                if (HoldsEmail(v)) continue;
                if (HoldsProfilePath(v, roots)) { leftOut.Add(kv.Key); continue; }
                settings[kv.Key] = v.DeepClone();
            }
            var file = new JObject
            {
                ["type"] = TypeName,
                ["format"] = FormatVersion,
                ["saved"] = nowUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
                ["savedWith"] = string.IsNullOrWhiteSpace(src.SavedWith) ? "DeepCarve for CorelDRAW" : src.SavedWith,
                ["settings"] = settings
            };
            if (src.Ranges != null)
            {
                var ranges = new JObject();
                foreach (var p in settings.Properties())
                {
                    JToken r = null;
                    try { r = src.Ranges(p.Name); } catch { r = null; }
                    if (r is JObject ro && ro.Count > 0) ranges[p.Name] = ro.DeepClone();
                }
                if (ranges.Count > 0) file["ranges"] = ranges;
            }
            count = settings.Count;
            count += AddPart(file, "addon", src.Addon, AddonNames, roots, leftOut);
            count += AddPart(file, "timeTracker", src.TimeTracker, TimeNames, roots, leftOut);
            count += AddPart(file, "files", src.Files, FilesNames, roots, leftOut);
            if (src.ShopFile != null)
            {
                var files = new JObject();
                foreach (var name in ShopFileNames)
                {
                    string p = null;
                    try { p = src.ShopFile(name); } catch { p = null; }
                    if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;
                    try
                    {
                        var info = new FileInfo(p);
                        if (info.Length > MaxBytes / 2) continue;
                        var data = ParseJson(File.ReadAllText(p));
                        if (data is JContainer && !HoldsEmail(data) && !HoldsProfilePath(data, roots)) files[name] = data;
                    }
                    catch { /* a shop file that can't be read is left out */ }
                }
                if (files.Count > 0) { file["shopFiles"] = files; count += files.Count; }
            }
            return file;
        }

        private static int AddPart(JObject file, string name, IShopSetupStore store, string[] names, List<string> profile, List<string> leftOut)
        {
            if (store == null) return 0;
            var o = new JObject();
            foreach (var n in names)
            {
                JToken v;
                try { v = store.Get(n); } catch { v = null; }
                if (v == null || v.Type == JTokenType.Null || HoldsEmail(v)) continue;
                if (HoldsProfilePath(v, profile)) { leftOut.Add(name + "." + n); continue; }
                if (v.Type == JTokenType.String && ((string)v ?? "").Trim().Length == 0) continue;
                o[n] = v.DeepClone();
            }
            if (o.Count > 0) file[name] = o;
            return o.Count;
        }

        /// <summary>Writes a shop setup file (whole: to a temp file beside it, then swapped in).</summary>
        public static Saved Save(Source src, string path, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new IOException("No file was given.");
            var file = Build(src, nowUtc, out var leftOut, out var count, out var atStart);
            var text = file.ToString(Formatting.Indented);
            if (Encoding.UTF8.GetByteCount(text) > MaxBytes) throw new IOException("The shop setup would be bigger than 5 MB, so it was not saved.");
            WriteText(path, text);
            var words = "The shop setup was saved: " + Plural(count, "value") + ".";
            if (leftOut.Count > 0)
                words += " " + Plural(leftOut.Count, "folder") + " inside your own Windows user folder " + (leftOut.Count == 1 ? "was" : "were") +
                         " left out, since " + (leftOut.Count == 1 ? "it" : "they") + " would be wrong on another PC.";
            return new Saved { Path = path, Count = count, AtStart = atStart, LeftOutFolders = leftOut, Text = words };
        }

        // ---------------------------------------------------------------- reading one (safe on any file)

        /// <summary>Reads and checks a shop setup file. Null when it can't be used; <paramref name="error"/> then says why in plain words.</summary>
        public static ShopSetup Read(string path, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) { error = "The file was not found."; return null; }
                var info = new FileInfo(path);
                if (info.Length > MaxBytes) { error = "The file is bigger than 5 MB, so it is not a DeepCarve shop setup."; return null; }
                if (info.Length == 0) { error = "The file is empty."; return null; }
                string text;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var r = new StreamReader(fs, Encoding.UTF8, true)) text = r.ReadToEnd();
                var s = Parse(text, out error);
                if (s != null) s.Path = path;
                return s;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                error = "The file could not be read: " + ex.Message;
                return null;
            }
        }

        /// <summary>Checks a shop setup's text. Null when it can't be used (<paramref name="error"/> says why).</summary>
        public static ShopSetup Parse(string text, out string error)
        {
            error = null;
            const string NotOne = "This is not a DeepCarve shop setup.";
            if (string.IsNullOrWhiteSpace(text)) { error = "The file is empty."; return null; }
            if (text.Length > MaxBytes) { error = "The file is bigger than 5 MB, so it is not a DeepCarve shop setup."; return null; }
            JObject root;
            try { root = ParseJson(text) as JObject; }
            catch (JsonException) { root = null; }
            if (root == null) { error = NotOne; return null; }
            if (!string.Equals(((string)(root["type"] as JValue))?.Trim(), TypeName, StringComparison.OrdinalIgnoreCase)) { error = NotOne; return null; }
            var f = root["format"];
            if (f == null || (f.Type != JTokenType.Integer && f.Type != JTokenType.Float)) { error = NotOne; return null; }
            double fv = (double)f;
            if (fv < 1 || fv != Math.Floor(fv)) { error = NotOne; return null; }
            if (fv > FormatVersion) { error = "This shop setup was made by a newer DeepCarve. Update DeepCarve first, then try again."; return null; }

            var s = new ShopSetup { Format = (int)fv, SavedWith = Short(root["savedWith"] as JValue, 120) };
            var saved = (root["saved"] as JValue)?.Value as string;
            if (saved != null && DateTime.TryParse(saved, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var when))
                s.Saved = DateTime.SpecifyKind(when, DateTimeKind.Utc);

            int ignored = 0;
            if (root["settings"] is JObject set)
            {
                foreach (var p in set.Properties())
                {
                    var v = p.Value;
                    if (!IsSetupKey(p.Name) || v == null || v.Type == JTokenType.Undefined || HoldsEmail(v) || !SaneValue(v)) { ignored++; continue; }
                    s.Settings[p.Name] = v.DeepClone();       // JSON null: back to the starting value
                }
            }
            else if (root["settings"] != null) ignored++;
            s.Addon = Part(root["addon"] as JObject, AddonNames, ref ignored);
            s.TimeTracker = Part(root["timeTracker"] as JObject, TimeNames, ref ignored);
            s.Files = Part(root["files"] as JObject, FilesNames, ref ignored);
            if (root["shopFiles"] is JObject sf)
            {
                foreach (var p in sf.Properties())
                {
                    var name = ShopFileNames.FirstOrDefault(n => string.Equals(n, (p.Name ?? "").Replace('\\', '/'), StringComparison.OrdinalIgnoreCase));
                    if (name == null || !(p.Value is JContainer) || HoldsEmail(p.Value)) { ignored++; continue; }
                    s.ShopFiles[name] = p.Value.DeepClone();
                }
            }
            if (root["ranges"] is JObject rg)
            {
                foreach (var p in rg.Properties())
                {
                    var r = SaneRange(p.Value);
                    if (r != null && s.Settings[p.Name] != null) s.Ranges[p.Name] = r;
                }
            }
            foreach (var p in root.Properties())
                if (!new[] { "type", "format", "saved", "savedWith", "settings", "ranges", "addon", "timeTracker", "files", "shopFiles" }.Contains(p.Name)) ignored++;
            s.Ignored = ignored;
            if (s.Count == 0) { error = "This shop setup holds no settings."; return null; }
            return s;
        }

        // { min, max } (two numbers, min not more than max) or { choices: [up to 200 short texts] }; anything else: null
        private static JObject SaneRange(JToken t)
        {
            if (!(t is JObject o)) return null;
            bool Num(JToken x) => x != null && (x.Type == JTokenType.Integer || x.Type == JTokenType.Float) && !double.IsNaN((double)x) && !double.IsInfinity((double)x);
            if (Num(o["min"]) && Num(o["max"]) && (double)o["min"] <= (double)o["max"])
                return new JObject { ["min"] = (double)o["min"], ["max"] = (double)o["max"] };
            if (o["choices"] is JArray ch && ch.Count > 0 && ch.Count <= 200 && ch.All(c => c.Type == JTokenType.String && ((string)c ?? "").Length <= 200))
                return new JObject { ["choices"] = new JArray(ch.Select(c => ((string)c).Trim())) };
            return null;
        }

        /// <summary>Checks a value against a range written in the file (null = fine, else the reason).</summary>
        private static string RangeCheck(string key, JToken range, JToken v)
        {
            if (!(range is JObject r) || v == null) return null;
            if ((v.Type == JTokenType.Integer || v.Type == JTokenType.Float) && r["min"] != null && r["max"] != null)
            {
                double n = (double)v;
                if (double.IsNaN(n) || n < (double)r["min"] || n > (double)r["max"]) return key + " must be from " + (double)r["min"] + " to " + (double)r["max"] + ".";
            }
            if (v.Type == JTokenType.String && r["choices"] is JArray ch &&
                !ch.Any(c => string.Equals(((string)c ?? "").Trim(), ((string)v ?? "").Trim(), StringComparison.OrdinalIgnoreCase)))
                return key + ": not one of the choices.";
            return null;
        }

        private static string Short(JValue v, int max)
        {
            var t = v?.Value as string;
            if (t == null) return null;
            t = t.Trim();
            return t.Length > max ? t.Substring(0, max) : t;
        }

        // a value of a reasonable size, with numbers that are numbers
        private static bool SaneValue(JToken v)
        {
            if (v.Type == JTokenType.Float && (double.IsNaN((double)v) || double.IsInfinity((double)v))) return false;
            if (v.Type == JTokenType.String && ((string)v ?? "").Length > 4000) return false;
            if (v is JContainer c)
            {
                if (c.Descendants().Count() > 20000) return false;
                if (c.Descendants().Any(d => d.Type == JTokenType.Float && (double.IsNaN((double)d) || double.IsInfinity((double)d)))) return false;
            }
            return true;
        }

        private static JObject Part(JObject o, string[] names, ref int ignored)
        {
            var r = new JObject();
            if (o == null) return r;
            foreach (var p in o.Properties())
            {
                var v = p.Value;
                bool ok = names.Contains(p.Name, StringComparer.Ordinal) && GoodPartValue(p.Name, v);
                if (!ok) { ignored++; continue; }
                r[p.Name] = v.DeepClone();
            }
            return r;
        }

        private static bool GoodPartValue(string name, JToken v)
        {
            switch (name)
            {
                case "Autosave":
                case "Enabled":
                case "KeepOnTop":
                    return v.Type == JTokenType.Boolean;
                case "AutosaveMinutes": return WholeIn(v, 1, 120);
                case "IdleMinutes": return WholeIn(v, 1, 60);
                case "LocalFolder":
                {
                    if (v.Type != JTokenType.String) return false;
                    var s = ((string)v ?? "").Trim();
                    if (s.Length == 0) return true;
                    if (s.Length > 260 || HoldsEmail(v)) return false;
                    return IsWholeFolderName(s);
                }
            }
            return false;
        }

        private static bool WholeIn(JToken v, int min, int max)
        {
            if (v.Type != JTokenType.Integer && v.Type != JTokenType.Float) return false;
            double d = (double)v;
            return d == Math.Floor(d) && d >= min && d <= max;
        }

        // ---------------------------------------------------------------- what it would change

        /// <summary>What applying a shop setup would change on this PC.</summary>
        public sealed class Preview
        {
            public int Total, Changes, Same, Refused, ShopFilesKept;
            /// <summary>Settings that the shop settings folder's own values still win over (when one is set).</summary>
            public int ShopWins;
            /// <summary>Shop files that will not be written: their folder can't be reached, or is not this PC's.</summary>
            public int ShopFilesNotWritten;
            /// <summary>Of <see cref="Changes"/>: settings that go back to their starting value (JSON null in the file).</summary>
            public int BackToStart;
            /// <summary>Parts left out because this PC's file for them can't be read ("the design time tracker" ...).</summary>
            public List<string> Skipped = new List<string>();
            public string SavedText;
            public string Text;
        }

        /// <summary>Compares a shop setup with this PC's settings. <paramref name="shopHas"/> (optional): true for a key
        /// the shop settings folder has its own value for, which stays in use.</summary>
        public static Preview Compare(ShopSetup s, ShopSetupTargets t, Func<string, bool> shopHas = null)
        {
            var plan = Plan(s, t);
            int same = s.Count - plan.Changes - plan.Refused.Count - plan.KeptShopFiles.Count - plan.NotWritten.Count - plan.SkippedCount;
            int wins = 0;
            if (shopHas != null) foreach (var kv in plan.Tools) { try { if (kv.Value != null && shopHas(kv.Key)) wins++; } catch { } }
            var p = new Preview
            {
                Total = s.Count, Changes = plan.Changes, Same = Math.Max(0, same), Refused = plan.Refused.Count,
                ShopFilesKept = plan.KeptShopFiles.Count, ShopWins = wins, SavedText = s.SavedText,
                ShopFilesNotWritten = plan.NotWritten.Count, BackToStart = plan.Tools.Count(kv => kv.Value == null),
                Skipped = plan.Skipped.Select(x => x.Key).ToList()
            };
            var w = new StringBuilder();
            w.Append(s.SavedText.Length > 0 ? "This shop setup was saved " + s.SavedText + ". " : "This shop setup does not say when it was saved. ");
            w.Append("It holds " + s.Summary + ". ");
            if (p.Changes == 0) w.Append("Nothing on this PC would change: every value is already the same.");
            else
            {
                w.Append(Plural(p.Changes, "value") + (p.Changes == 1 ? " changes" : " change") + " on this PC");
                w.Append(p.Same > 0 ? "; " + p.Same + " " + (p.Same == 1 ? "is" : "are") + " already the same." : ".");
                if (p.BackToStart > 0) w.Append(" " + Plural(p.BackToStart, "setting") + " " + (p.BackToStart == 1 ? "goes" : "go") + " back to the starting value, as on the PC that saved it.");
                w.Append(" Settings that are not in the file stay as they are.");
            }
            AppendLeftOut(w, plan);
            if (wins > 0)
                w.Append(" " + Plural(wins, "setting") + " also " + (wins == 1 ? "has" : "have") + " a value in the shop settings folder, which every PC of the shop still uses.");
            if (s.Ignored > 0)
                w.Append(" " + Plural(s.Ignored, "entry", "entries") + " DeepCarve does not use " + (s.Ignored == 1 ? "is" : "are") + " ignored.");
            p.Text = w.ToString();
            return p;
        }

        // the parts of a plan that are not applied, in plain words (shared by the preview and the result)
        private static void AppendLeftOut(StringBuilder w, Planned plan)
        {
            if (plan.KeptShopFiles.Count > 0)
                w.Append(" " + Plural(plan.KeptShopFiles.Count, "shop file") + " " + (plan.KeptShopFiles.Count == 1 ? "is" : "are") + " kept, since the shop settings folder already has " + (plan.KeptShopFiles.Count == 1 ? "its own copy." : "its own copies."));
            int far = plan.NotWritten.Count(x => x.Value == NotReached), notOurs = plan.NotWritten.Count - far;
            if (far > 0)
                w.Append(" " + Plural(far, "shop file") + " " + (far == 1 ? "is" : "are") + " not written: the shop folder can't be reached.");
            if (notOurs > 0)
                w.Append(" " + Plural(notOurs, "shop file") + " " + (notOurs == 1 ? "is" : "are") + " not written: the file names a DeepCarve folder this PC does not use yet.");
            foreach (var sk in plan.Skipped)
                w.Append(" " + Cap(sk.Key) + " " + (sk.Key.EndsWith("settings") ? "were" : "was") + " left out: " + sk.Value);
            if (plan.Refused.Count > 0)
                w.Append(" " + Plural(plan.Refused.Count, "value") + (plan.Refused.Count == 1 ? " is" : " are") + " out of range and left out.");
        }

        private static string Cap(string t) => string.IsNullOrEmpty(t) ? t : char.ToUpperInvariant(t[0]) + t.Substring(1);

        private const string NotReached = "can't be reached", NotOurFolder = "not this PC's folder";

        private sealed class Planned
        {
            public List<KeyValuePair<string, JToken>> Tools = new List<KeyValuePair<string, JToken>>(),
                Addon = new List<KeyValuePair<string, JToken>>(), Time = new List<KeyValuePair<string, JToken>>(),
                Files = new List<KeyValuePair<string, JToken>>();
            public List<KeyValuePair<string, JToken>> ShopFiles = new List<KeyValuePair<string, JToken>>();
            public Dictionary<string, ShopSetupDataTarget> ShopFileTargets = new Dictionary<string, ShopSetupDataTarget>();
            public List<string> KeptShopFiles = new List<string>();
            /// <summary>Shop files not written: name -> <see cref="NotReached"/> or <see cref="NotOurFolder"/>.</summary>
            public List<KeyValuePair<string, string>> NotWritten = new List<KeyValuePair<string, string>>();
            /// <summary>Parts left out because this PC's file for them can't be read: name -> why.</summary>
            public List<KeyValuePair<string, string>> Skipped = new List<KeyValuePair<string, string>>();
            public int SkippedCount;
            public List<string> Refused = new List<string>();
            public int Changes => Tools.Count + Addon.Count + Time.Count + Files.Count + ShopFiles.Count;
        }

        private static Planned Plan(ShopSetup s, ShopSetupTargets t)
        {
            var plan = new Planned();
            var check = t.CheckSetting ?? ((k, v) => RangeCheck(k, s.Ranges[k], v));
            foreach (var p in s.Settings.Properties())
            {
                var want = p.Value.Type == JTokenType.Null ? null : p.Value;
                if (want != null)
                {
                    string why = null;
                    try { why = check(p.Name, want); } catch { why = null; }
                    if (why != null) { plan.Refused.Add(p.Name); continue; }
                }
                // tools.json that can't be read stops it all (it is never written over)
                if (!SameValue(SafeGet(t.Tools, p.Name), want)) plan.Tools.Add(new KeyValuePair<string, JToken>(p.Name, want));
            }
            // another settings file that can't be read only leaves its own part out
            void Part(JObject want, IShopSetupStore store, List<KeyValuePair<string, JToken>> into, string name)
            {
                var found = new List<KeyValuePair<string, JToken>>();
                try { Diff(want, store, found); }
                catch (IOException ex)
                {
                    plan.Skipped.Add(new KeyValuePair<string, string>(name, ex.Message.TrimEnd('.') + "."));
                    plan.SkippedCount += want?.Count ?? 0;
                    return;
                }
                into.AddRange(found);
            }
            Part(s.Addon, t.Addon, plan.Addon, "saving order drawings automatically");
            Part(s.TimeTracker, t.TimeTracker, plan.Time, "the design time tracker settings");
            Part(s.Files, t.Files, plan.Files, "DeepCarve Files' settings");
            // a setting as it will be once applied: the file's value when it has one, else this PC's
            JToken After(string key)
            {
                var v = s.Settings[key];
                if (v != null && !plan.Refused.Contains(key)) return v.Type == JTokenType.Null ? null : v;
                try { return SafeGet(t.Tools, key); } catch { return null; }
            }
            // the DeepCarve folder this PC uses now (a shop file is only written under a folder this PC already uses)
            var deepcarveNow = SafeGetQuiet(t.Tools, "paths.deepcarve");
            foreach (var p in s.ShopFiles.Properties())
            {
                ShopSetupDataTarget where = null;
                try { where = t.ShopFile?.Invoke(p.Name, After); } catch { where = null; }
                if (where == null || string.IsNullOrEmpty(where.Path)) continue;
                if (where.CantReach || string.IsNullOrEmpty(where.Root) || (!where.MayMakeRoot && !RootThere(where.Root)))
                {
                    plan.NotWritten.Add(new KeyValuePair<string, string>(p.Name, NotReached));
                    continue;
                }
                // not the shop folder: only under the DeepCarve folder this PC uses now, never one the file names
                if (!where.Shared && s.Settings["paths.deepcarve"] != null && !SameValue(s.Settings["paths.deepcarve"], deepcarveNow))
                {
                    plan.NotWritten.Add(new KeyValuePair<string, string>(p.Name, NotOurFolder));
                    continue;
                }
                bool there = File.Exists(where.Path);
                if (there && where.Shared) { plan.KeptShopFiles.Add(p.Name); continue; }
                if (there)
                {
                    try { if (SameValue(ParseJson(File.ReadAllText(where.Path)), p.Value)) continue; } catch { /* unreadable: replaced */ }
                }
                plan.ShopFiles.Add(new KeyValuePair<string, JToken>(p.Name, p.Value));
                plan.ShopFileTargets[p.Name] = where;
            }
            return plan;
        }

        // the root folder is there (asked on another thread, at most 2 s: a share that went away can take much longer)
        private static bool RootThere(string root)
        {
            try
            {
                var look = System.Threading.Tasks.Task.Run(() => Directory.Exists(root));
                return look.Wait(2000) && look.Result;
            }
            catch { return false; }
        }

        private static JToken SafeGetQuiet(IShopSetupStore store, string name)
        {
            try { return SafeGet(store, name); } catch { return null; }
        }

        private static void Diff(JObject want, IShopSetupStore store, List<KeyValuePair<string, JToken>> into)
        {
            if (store == null || want == null) return;
            foreach (var p in want.Properties())
            {
                var v = p.Value.Type == JTokenType.Null ? null : p.Value;
                if (!SameValue(SafeGet(store, p.Name), v)) into.Add(new KeyValuePair<string, JToken>(p.Name, v));
            }
        }

        private static JToken SafeGet(IShopSetupStore store, string name)
        {
            if (store == null) return null;
            var v = store.Get(name);
            return v == null || v.Type == JTokenType.Null ? null : v;
        }

        /// <summary>Same JSON value (numbers compared as numbers: 1 and 1.0 are the same).</summary>
        public static bool SameValue(JToken a, JToken b)
        {
            bool an = a == null || a.Type == JTokenType.Null, bn = b == null || b.Type == JTokenType.Null;
            if (an || bn) return an && bn;
            bool anum = a.Type == JTokenType.Integer || a.Type == JTokenType.Float, bnum = b.Type == JTokenType.Integer || b.Type == JTokenType.Float;
            if (anum && bnum) return (double)a == (double)b;
            if (a.Type != b.Type) return false;
            if (a is JObject ao && b is JObject bo)
            {
                if (ao.Count != bo.Count) return false;
                foreach (var p in ao.Properties()) if (!bo.TryGetValue(p.Name, out var bv) || !SameValue(p.Value, bv)) return false;
                return true;
            }
            if (a is JArray aa && b is JArray ba)
            {
                if (aa.Count != ba.Count) return false;
                for (int i = 0; i < aa.Count; i++) if (!SameValue(aa[i], ba[i])) return false;
                return true;
            }
            return JToken.DeepEquals(a, b);
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>Where a shop data file goes for plain file stores (setup): under the shop settings folder when
        /// tools.json names one (shared), else under the DeepCarve folder (tools.json "paths.deepcarve", else
        /// Documents\DeepCarve).</summary>
        public static ShopSetupDataTarget DefaultShopFileTarget(string name, Func<string, JToken> setting, string documents)
        {
            name = ShopFileNames.FirstOrDefault(n => n == name);
            if (name == null || setting == null) return null;
            var rel = name.Replace('/', '\\');
            var shop = Folder((string)(setting("shop.folder") as JValue));
            if (shop != null) return new ShopSetupDataTarget { Path = System.IO.Path.Combine(shop, rel), Shared = true, Root = shop };
            var own = Folder((string)(setting("paths.deepcarve") as JValue));
            var root = own ?? (string.IsNullOrEmpty(documents) ? null : System.IO.Path.Combine(documents, "DeepCarve"));
            return root == null ? null : new ShopSetupDataTarget { Path = System.IO.Path.Combine(root, rel), Shared = false, Root = root, MayMakeRoot = own == null };
        }

        private static string Folder(string f)
        {
            f = (f ?? "").Trim().Trim('"');
            if (f.Length == 0) return null;
            try { f = Environment.ExpandEnvironmentVariables(f); } catch { }
            return IsWholeFolderName(f) ? f : null;
        }

        /// <summary>The one folder-name rule: a network location (\\server\share ...) or a folder on a drive (D:\ ...).
        /// Used by the add-on's folder settings too (LocalFiles.FullFolder).</summary>
        public static bool IsWholeFolderName(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            return s.StartsWith(@"\\") || (s.Length >= 3 && char.IsLetter(s[0]) && s[1] == ':' && (s[2] == '\\' || s[2] == '/'));
        }

        /// <summary>JSON text to a value, with dates left as text and a depth limit.</summary>
        public static JToken ParseJson(string text)
        {
            using (var r = new JsonTextReader(new StringReader(text ?? "")) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Double, MaxDepth = 64 })
            {
                var t = JToken.ReadFrom(r);
                while (r.Read()) { if (r.TokenType != JsonToken.Comment) throw new JsonReaderException("more after the end of the JSON"); }
                return t;
            }
        }

        /// <summary>Writes a text file whole (UTF-8 without BOM): to a temp file beside it, then swapped in.</summary>
        public static void WriteText(string path, string text)
        {
            var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                File.WriteAllText(tmp, text, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null, true); else File.Move(tmp, path);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
        }

        public static string DateWords(DateTime d) => d.ToString("MMMM d, yyyy", Us);

        public static string Plural(int n, string one, string many = null) => n.ToString(Us) + " " + (n == 1 ? one : many ?? one + "s");

        internal static string JoinWords(List<string> parts)
        {
            if (parts.Count <= 1) return parts.Count == 0 ? "" : parts[0];
            return string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }
    }
}
