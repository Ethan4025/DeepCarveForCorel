using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The design library's art and fonts on this PC (owner, 2026-12-13: a shop or wholesaler uploads its fonts and art on
    /// deepcarve.design so every designer on its team has the same ones; DeepCarve keeps them up to date, and no
    /// administrator permission is needed to write them).
    ///   Art:   Documents\DeepCarve\Design Library\Art\&lt;group&gt;\&lt;name&gt;.svg|png|jpg|webp. Only files the sync wrote (listed in
    ///          art.json) are ever replaced or removed; a file of the same name it did not write is left and the library's
    ///          copy gets " (2)".
    ///   Fonts: installed for the signed-in Windows user, the way Windows' own "Install" (and DeepCarve's setup) does:
    ///          the file in %LOCALAPPDATA%\Microsoft\Windows\Fonts ("DeepCarve &lt;full name&gt; &lt;hash&gt;.ttf"), registered under
    ///          HKCU\...\Windows NT\CurrentVersion\Fonts, each against the font's install count on the website
    ///          (<see cref="SyncFontsAsync"/>). A font already on the PC under the same full name that the sync did not
    ///          install (Windows' own, the shop's) is left as it is and counts no install. A font the library changes gets
    ///          the new file; one it no longer lists (or whose install here the company freed) is uninstalled. fonts.json
    ///          lists what the sync installed. Art is never copied in bulk (owner, 2026-12-13): SyncArtAsync is not run.
    /// </summary>
    internal static class DesignLibraryFiles
    {
        private const string FontsKey = @"Software\Microsoft\Windows NT\CurrentVersion\Fonts";
        /// <summary>A temp folder and registry key instead of the real ones, and nothing loaded into Windows (the check run).</summary>
        internal static string FontsDirForTest, FontsKeyForTest;
        private static string FontsDir => FontsDirForTest ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts");
        private static string Key => FontsKeyForTest ?? FontsKey;
        private static bool Live => FontsKeyForTest == null;

        // ------------------------------------------------------------------ art

        internal static async Task SyncArtAsync(HttpClient http, JArray art, string folder, CancellationToken cancel)
        {
            var listFile = Path.Combine(folder, "art.json");
            var had = ReadList(listFile);
            var now = new JObject();
            var artRoot = Path.Combine(folder, "Art");
            int added = 0, removed = 0;
            foreach (var a in art.OfType<JObject>())
            {
                var id = (string)a["id"];
                var url = (string)a["file"];
                if (string.IsNullOrEmpty(id) || !DesignLibrarySync.Https(url)) continue;
                var old = had[id] as JObject;
                var oldPath = old == null ? null : Path.Combine(folder, (string)old["path"] ?? "");
                var group = SafeName(FillsLibrary.Clean((string)a["group"]));
                var name = SafeName(FillsLibrary.Clean((string)a["name"]));
                if (group.Length == 0) group = "Other";
                if (name.Length == 0) name = id;
                // same file and still where the library put it, under the same group and name: nothing to do
                if (old != null && (string)old["url"] == url && File.Exists(oldPath)
                    && string.Equals(Path.GetDirectoryName(oldPath), Path.Combine(artRoot, group), StringComparison.OrdinalIgnoreCase)
                    && Path.GetFileNameWithoutExtension(oldPath).StartsWith(name, StringComparison.OrdinalIgnoreCase))
                { now[id] = old; continue; }
                try
                {
                    var bytes = await DesignLibrarySync.GetAsync(http, url, cancel).ConfigureAwait(false);
                    var ext = ArtExtension(bytes);
                    if (ext == null) { Log.Write("library: art " + name + " is not a picture DeepCarve can use"); if (old != null) now[id] = old; continue; }
                    var dir = Path.Combine(artRoot, group);
                    Directory.CreateDirectory(dir);
                    var dest = Path.Combine(dir, name + ext);
                    for (int n = 2; File.Exists(dest) && !string.Equals(dest, oldPath, StringComparison.OrdinalIgnoreCase); n++) dest = Path.Combine(dir, name + " (" + n + ")" + ext);
                    WriteReplacing(dest, bytes);
                    if (oldPath != null && !string.Equals(oldPath, dest, StringComparison.OrdinalIgnoreCase)) TryDelete(oldPath);
                    now[id] = new JObject { ["path"] = RelativeTo(folder, dest), ["url"] = url };
                    added++;
                }
                catch (Exception ex) { Log.Write("library: art " + name + " not fetched: " + ex.Message); if (old != null) now[id] = old; }
            }
            foreach (var p in had.Properties().Where(p => now[p.Name] == null))
            {
                var path = Path.Combine(folder, (string)p.Value["path"] ?? "");
                if (TryDelete(path)) removed++;
            }
            WriteList(listFile, now);
            if (added + removed > 0) Log.Write("library: art: " + added + " added or changed, " + removed + " removed");
        }

        internal static string ArtExtension(byte[] b)
        {
            if (b == null || b.Length < 8) return null;
            if (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return ".png";
            if (b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ".jpg";
            if (b.Length > 12 && Encoding.ASCII.GetString(b, 0, 4) == "RIFF" && Encoding.ASCII.GetString(b, 8, 4) == "WEBP") return ".webp";
            var head = Encoding.UTF8.GetString(b, 0, Math.Min(b.Length, 4096)).TrimStart('﻿', ' ', '\r', '\n', '\t');
            if ((head.StartsWith("<?xml") || head.StartsWith("<svg") || head.StartsWith("<!--") || head.StartsWith("<!DOCTYPE svg")) && head.IndexOf("<svg", StringComparison.Ordinal) >= 0) return ".svg";
            return null;
        }

        // ------------------------------------------------------------------ fonts

        /// <summary>Days without a good catalogue answer for this company after which the library's fonts leave this PC.</summary>
        internal const int FontDays = 60;
        /// <summary>Where the font messages go (the add-in's log; the self-test keeps them).</summary>
        internal static Action<string> Say = Log.Write;
        /// <summary>The full names the check run says Windows' font list has (instead of reading the real one).</summary>
        internal static HashSet<string> FamiliesForTest;

        /// <summary>
        /// The company's library fonts on this PC, each against its install count (library-contract.md, owner 2026-12-13:
        /// "DeepCarve searches the computer's fonts for the ones it would install and skips the install if the computer
        /// already has it; if it doesn't, it logs the install in the web view and counts it against the license"). Only after
        /// a catalogue answer for this company (its key and PC id). For each font of the catalogue:
        ///   - already on this PC and not put there by the library (Windows' fonts, this user's fonts, or Windows' font list
        ///     by full name): POST addon/fonts/&lt;id&gt;/present once (no install counted) and leave it;
        ///   - else POST addon/fonts/&lt;id&gt;/install { machine: this computer's name }; 409 no_seats: not installed, said in
        ///     the log (tried again at the next start); granted: GET addon/fonts/&lt;id&gt; and installed for this Windows user;
        ///   - one the library installed is fetched again each time: a changed file is put in; an answer that it is not
        ///     granted any more (the company freed this PC's install) uninstalls it and it is not asked for again while the
        ///     library lists it.
        /// A font the library no longer lists is uninstalled and POST addon/fonts/&lt;id&gt;/uninstall gives its install back.
        /// fonts.json lists what the library installed ("~seen": this answer's time, for <see cref="ExpireFonts"/>).
        /// </summary>
        internal static async Task SyncFontsAsync(OnlineClient client, JArray fonts, string folder, CancellationToken cancel)
        {
            if (client == null || !client.HasIdentity) { Say("library: fonts: " + OnlineClient.NotLinked); return; }
            var listFile = Path.Combine(folder, "fonts.json");
            var had = ReadList(listFile);
            var now = new JObject();
            var stale = new List<string>((had["~stale"] as JArray ?? new JArray()).Select(t => (string)t).Where(t => t != null));
            var machineBody = new JObject { ["machine"] = Environment.MachineName };
            int added = 0, removed = 0;
            HashSet<string> families = null;
            using (var key = Registry.CurrentUser.CreateSubKey(Key))
            {
                bool OnPc(string full)
                {
                    if (OnThisPcAlready(key, full)) return true;
                    if (families == null) families = InstalledFullNames();
                    return families.Contains(full);
                }
                async Task GiveBack(string id, string full)
                {
                    var u = await client.PostJsonAsync("addon/fonts/" + id + "/uninstall", machineBody, cancel).ConfigureAwait(false);
                    if (!u.Ok) Say("library: font " + full + ": its install could not be given back (" + u.Message + ")");
                }

                foreach (var f in (fonts ?? new JArray()).OfType<JObject>())
                {
                    var id = OnlineClient.SafeId((string)f["id"]);
                    var full = FillsLibrary.Clean((string)f["fullName"]);
                    if (id == null || full.Length == 0) continue;
                    var old = had[id] as JObject;
                    if (old?["freed"] != null) { now[id] = old; continue; }   // freed for this PC on the website: not asked for again
                    bool ours = old?["path"] != null;
                    try
                    {
                        if (!ours)
                        {
                            if (OnPc(full))
                            {
                                if (old?["present"] == null)
                                {
                                    var p = await client.PostJsonAsync("addon/fonts/" + id + "/present", machineBody, cancel).ConfigureAwait(false);
                                    if (!p.Ok) { Say("library: font " + full + " is already on this PC; the online library was not told (" + p.Message + ")"); continue; }
                                    Say("library: font " + full + " is already on this PC: not installed, no install counted");
                                }
                                now[id] = new JObject { ["present"] = true, ["fullName"] = full };
                                continue;
                            }
                            var ins = await client.PostJsonAsync("addon/fonts/" + id + "/install", machineBody, cancel).ConfigureAwait(false);
                            if (ins.Status == 409 && ins.Error == "no_seats")
                            {
                                Say("library: font " + full + " not installed: all " + Count(ins.Json, "seats") + " of its installs are in use (" + Count(ins.Json, "used")
                                    + " used). Your company can free one in the Design Library on the website, or add installs to its license.");
                                continue;
                            }
                            if (!ins.Ok) { Say("library: font " + full + " not installed: " + ins.Message); continue; }
                        }
                        var get = await client.GetFileAsync("addon/fonts/" + id, cancel).ConfigureAwait(false);
                        if (!get.Ok)
                        {
                            if (ours && NotGranted(get.Status, get.Error))
                            {
                                if (RemoveInstalled(key, old, stale)) removed++;
                                await GiveBack(id, full).ConfigureAwait(false);
                                now[id] = new JObject { ["freed"] = DateTime.UtcNow.ToString("o"), ["fullName"] = full };
                                Say("library: font " + full + " is no longer installed on this PC by the online library (its install here was freed): uninstalled");
                                continue;
                            }
                            if (ours) now[id] = old;
                            else { await GiveBack(id, full).ConfigureAwait(false); Say("library: font " + full + " not installed: " + get.Message); }
                            continue;
                        }
                        var bytes = get.Bytes;
                        var kind = FontKind(bytes);
                        if (kind == null)
                        {
                            Say("library: font " + full + " is not a TrueType or OpenType file");
                            if (ours) now[id] = old; else await GiveBack(id, full).ConfigureAwait(false);
                            continue;
                        }
                        var hash = Sha(bytes);
                        if (ours && (string)old["hash"] == hash && File.Exists((string)old["path"]) && (key.GetValue((string)old["value"]) as string) == (string)old["path"])
                        { now[id] = old; continue; }
                        var value = full + (kind == ".otf" ? " (OpenType)" : " (TrueType)");
                        var dir = FontsDir;
                        Directory.CreateDirectory(dir);
                        var dest = Path.Combine(dir, "DeepCarve " + SafeName(full) + " " + hash.Substring(0, 8) + kind);
                        WriteReplacing(dest, bytes);
                        if (ours)
                        {
                            var oldValue = (string)old["value"];
                            var oldPath = (string)old["path"];
                            if (oldValue != null && oldValue != value && (key.GetValue(oldValue) as string) == oldPath) key.DeleteValue(oldValue, false);
                            if (oldPath != null && !string.Equals(oldPath, dest, StringComparison.OrdinalIgnoreCase)) { Unload(oldPath); if (!TryDelete(oldPath)) stale.Add(oldPath); }
                        }
                        key.SetValue(value, dest, RegistryValueKind.String);
                        Load(dest);
                        now[id] = new JObject { ["path"] = dest, ["value"] = value, ["fullName"] = full, ["hash"] = hash };
                        added++;
                        Say("library: font " + full + (ours ? " updated" : " installed (one install counted for this PC)"));
                    }
                    catch (Exception ex) { Say("library: font " + full + " not installed: " + ex.Message); if (old != null) now[id] = old; }
                }
                // fonts the library no longer lists: the ones it installed are uninstalled and their install given back
                foreach (var p in had.Properties().Where(p => !p.Name.StartsWith("~") && now[p.Name] == null))
                {
                    var o = p.Value as JObject;
                    if (o?["path"] == null) continue;   // a font that was on the PC already (or freed): nothing to do
                    var full = (string)o["fullName"];
                    try
                    {
                        if (RemoveInstalled(key, o, stale)) removed++;
                        var id = OnlineClient.SafeId(p.Name);
                        if (id != null) await GiveBack(id, full).ConfigureAwait(false);
                        Say("library: font " + full + " is no longer in the library: uninstalled");
                    }
                    catch (Exception ex) { Say("library: font " + full + " not removed: " + ex.Message); now[p.Name] = o; }
                }
            }
            stale = stale.Where(s => !TryDelete(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (stale.Count > 0) now["~stale"] = new JArray(stale);
            now["~seen"] = DateTime.UtcNow.ToString("o");
            WriteList(listFile, now);
            if (added + removed > 0)
            {
                Say("library: fonts: " + added + " installed or updated, " + removed + " removed (for this Windows user)");
                if (Live) Broadcast();
            }
        }

        /// <summary>
        /// The library's fonts leave this PC when the company's catalogue has not been answered for <see cref="FontDays"/>
        /// days (owner, 2026-12-13: "after 60 days of inactivity or failure to verify a license, the emblems and fonts are
        /// deleted"). Run after every sync try. A font list without a time gets this one. Never throws.
        /// </summary>
        internal static void ExpireFonts(string folder, DateTime utcNow)
        {
            try
            {
                var listFile = Path.Combine(folder, "fonts.json");
                if (!File.Exists(listFile)) return;
                var had = ReadList(listFile);
                var installed = had.Properties().Where(p => !p.Name.StartsWith("~") && p.Value is JObject o && o["path"] != null).ToList();
                if (installed.Count == 0) return;
                if (!DateTime.TryParse((string)had["~seen"], null, System.Globalization.DateTimeStyles.RoundtripKind, out var seen))
                {
                    had["~seen"] = utcNow.ToString("o");
                    WriteList(listFile, had);
                    return;
                }
                if ((utcNow - seen.ToUniversalTime()).TotalDays < FontDays) return;
                var stale = new List<string>((had["~stale"] as JArray ?? new JArray()).Select(t => (string)t).Where(t => t != null));
                var now = new JObject();
                int removed = 0;
                using (var key = Registry.CurrentUser.CreateSubKey(Key))
                {
                    foreach (var p in installed)
                    {
                        try { if (RemoveInstalled(key, (JObject)p.Value, stale)) removed++; }
                        catch (Exception ex) { Say("library: font " + (string)p.Value["fullName"] + " not removed: " + ex.Message); now[p.Name] = p.Value; }
                    }
                }
                stale = stale.Where(s => !TryDelete(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (stale.Count > 0) now["~stale"] = new JArray(stale);
                now["~seen"] = had["~seen"];
                WriteList(listFile, now);
                Say("library: " + removed + " font(s) from the online library removed from this PC: the library could not check this company's license for " + FontDays + " days");
                if (removed > 0 && Live) Broadcast();
            }
            catch (Exception ex) { Say("library: old library fonts not checked: " + ex.Message); }
        }

        /// <summary>The website's answer that this PC's install of a font is not granted (403 not_installed: the company freed it)
        /// or that the font is gone (404 not_found). Any other refusal (the key not accepted, no file for now) keeps the font.</summary>
        internal static bool NotGranted(int status, string error) => (status == 403 && error == "not_installed") || (status == 404 && error == "not_found");

        /// <summary>Uninstalls one font the library installed (its registry value only when it still points at its file).</summary>
        private static bool RemoveInstalled(RegistryKey key, JObject o, List<string> stale)
        {
            var path = (string)o["path"];
            var value = (string)o["value"];
            if (value != null && (key.GetValue(value) as string) == path) key.DeleteValue(value, false);
            if (path != null) { Unload(path); if (!TryDelete(path)) stale.Add(path); }
            return true;
        }

        private static string Count(JObject o, string name) => o?[name]?.Type == JTokenType.Integer ? ((int)o[name]).ToString() : "?";

        private static string Sha(byte[] b)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>The full names of the fonts in Windows' font list ("Arial Bold"; a regular face also as its family name).
        /// Empty when it cannot be read.</summary>
        private static HashSet<string> InstalledFullNames()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!Live) { if (FamiliesForTest != null) set.UnionWith(FamiliesForTest); return set; }
            try
            {
                foreach (var fam in System.Windows.Media.Fonts.SystemFontFamilies)
                {
                    try
                    {
                        foreach (var tf in fam.GetTypefaces())
                        {
                            if (!tf.TryGetGlyphTypeface(out var g)) continue;
                            var famNames = g.Win32FamilyNames.Values.Concat(g.FamilyNames.Values).Distinct().ToList();
                            var faceNames = g.Win32FaceNames.Values.Concat(g.FaceNames.Values).Distinct().ToList();
                            foreach (var fn in famNames)
                            {
                                foreach (var face in faceNames)
                                {
                                    set.Add((fn + " " + face).Trim());
                                    if (Regular(face)) set.Add(fn.Trim());
                                }
                            }
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Say("library: Windows' font list not read: " + ex.Message); }
            return set;
        }
        private static bool Regular(string face) => new[] { "regular", "normal", "book", "roman", "plain" }.Contains((face ?? "").Trim().ToLowerInvariant());

        internal static string FontKind(byte[] b)
        {
            if (b == null || b.Length < 12) return null;
            uint t = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
            if (t == 0x4F54544F) return ".otf";
            if (t == 0x00010000 || t == 0x74727565) return ".ttf";
            return null;
        }

        /// <summary>A font of that full name the sync did not install: Windows' own (HKLM) or this user's (HKCU).</summary>
        private static bool OnThisPcAlready(RegistryKey user, string full)
        {
            bool Has(RegistryKey k) => k != null && k.GetValueNames().Any(n => string.Equals(StripKind(n), full, StringComparison.OrdinalIgnoreCase)
                || n.Split(new[] { " & " }, StringSplitOptions.None).Any(x => string.Equals(StripKind(x), full, StringComparison.OrdinalIgnoreCase)));
            if (Has(user)) return true;
            if (!Live) return false;
            try { using (var m = Registry.LocalMachine.OpenSubKey(FontsKey)) return Has(m); } catch { return false; }
        }
        private static string StripKind(string n)
        {
            var p = n.LastIndexOf(" (", StringComparison.Ordinal);
            return (p > 0 && n.EndsWith(")") ? n.Substring(0, p) : n).Trim();
        }

        private static void Load(string path) { if (!Live) return; try { AddFontResourceW(path); } catch { } }
        private static void Unload(string path) { if (!Live) return; try { RemoveFontResourceW(path); } catch { } }
        private static void Broadcast()
        {
            try { SendMessageTimeoutW(new IntPtr(0xFFFF), 0x001D, IntPtr.Zero, IntPtr.Zero, 0x0002, 1000, out _); } catch { }   // WM_FONTCHANGE, abort if hung
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>A name Windows takes as a file or folder name (spaces kept), at most 80 characters.</summary>
        internal static string SafeName(string s)
        {
            var bad = Path.GetInvalidFileNameChars();
            var t = new string((s ?? "").Select(c => bad.Contains(c) || c < 32 ? ' ' : c).ToArray());
            t = System.Text.RegularExpressions.Regex.Replace(t, @"\s+", " ").Trim().TrimEnd('.');
            return t.Length > 80 ? t.Substring(0, 80).Trim() : t;
        }

        private static JObject ReadList(string path)
        {
            try { return File.Exists(path) ? JObject.Parse(File.ReadAllText(path, Encoding.UTF8)) : new JObject(); }
            catch { return new JObject(); }
        }
        private static void WriteList(string path, JObject o)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, o.ToString(), new UTF8Encoding(false));
        }
        private static void WriteReplacing(string dest, byte[] bytes)
        {
            var tmp = dest + ".part";
            File.WriteAllBytes(tmp, bytes);
            if (File.Exists(dest)) File.Replace(tmp, dest, null); else File.Move(tmp, dest);
        }
        private static bool TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); return true; } catch { return false; }
        }
        private static string RelativeTo(string folder, string path)
        {
            var f = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
            var p = Path.GetFullPath(path);
            return p.StartsWith(f, StringComparison.OrdinalIgnoreCase) ? p.Substring(f.Length) : p;
        }

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern int AddFontResourceW(string file);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern bool RemoveFontResourceW(string file);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    }
}
