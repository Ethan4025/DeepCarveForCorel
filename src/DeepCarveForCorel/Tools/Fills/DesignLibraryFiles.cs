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
    ///          the file in %LOCALAPPDATA%\Microsoft\Windows\Fonts ("DeepCarve &lt;full name&gt; &lt;file id&gt;.ttf"), registered under
    ///          HKCU\...\Windows NT\CurrentVersion\Fonts. A font already on the PC under the same full name that the sync
    ///          did not install (Windows' own, the shop's) is left as it is. A font the library changes gets the new file;
    ///          one it no longer lists is uninstalled. fonts.json lists what the sync installed.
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

        internal static async Task SyncFontsAsync(HttpClient http, JArray fonts, string folder, CancellationToken cancel)
        {
            var listFile = Path.Combine(folder, "fonts.json");
            var had = ReadList(listFile);
            var now = new JObject();
            var stale = new List<string>((had["~stale"] as JArray ?? new JArray()).Select(t => (string)t).Where(t => t != null));
            int added = 0, removed = 0;
            using (var key = Registry.CurrentUser.CreateSubKey(Key))
            {
                foreach (var f in fonts.OfType<JObject>())
                {
                    var id = (string)f["id"];
                    var url = (string)f["file"];
                    var full = FillsLibrary.Clean((string)f["fullName"]);
                    if (string.IsNullOrEmpty(id) || full.Length == 0 || !DesignLibrarySync.Https(url)) continue;
                    var old = had[id] as JObject;
                    if (old != null && (string)old["url"] == url && File.Exists((string)old["path"]) && (key.GetValue((string)old["value"]) as string) == (string)old["path"])
                    { now[id] = old; continue; }
                    try
                    {
                        var bytes = await DesignLibrarySync.GetAsync(http, url, cancel).ConfigureAwait(false);
                        var kind = FontKind(bytes);
                        if (kind == null) { Log.Write("library: font " + full + " is not a TrueType or OpenType file"); if (old != null) now[id] = old; continue; }
                        var value = full + (kind == ".otf" ? " (OpenType)" : " (TrueType)");
                        if (old == null && OnThisPcAlready(key, full))
                        { Log.Write("library: font " + full + " is already on this PC (not installed by DeepCarve): left as it is"); continue; }
                        var dir = FontsDir;
                        Directory.CreateDirectory(dir);
                        var fileId = url.Substring(url.LastIndexOf('/') + 1);
                        var dest = Path.Combine(dir, "DeepCarve " + SafeName(full) + " " + fileId.Substring(0, Math.Min(8, fileId.Length)) + kind);
                        WriteReplacing(dest, bytes);
                        if (old != null)
                        {
                            var oldValue = (string)old["value"];
                            var oldPath = (string)old["path"];
                            if (oldValue != null && oldValue != value) key.DeleteValue(oldValue, false);
                            if (oldPath != null && !string.Equals(oldPath, dest, StringComparison.OrdinalIgnoreCase)) { Unload(oldPath); if (!TryDelete(oldPath)) stale.Add(oldPath); }
                        }
                        key.SetValue(value, dest, RegistryValueKind.String);
                        Load(dest);
                        now[id] = new JObject { ["path"] = dest, ["value"] = value, ["url"] = url, ["fullName"] = full };
                        added++;
                    }
                    catch (Exception ex) { Log.Write("library: font " + full + " not installed: " + ex.Message); if (old != null) now[id] = old; }
                }
                foreach (var p in had.Properties().Where(p => p.Name != "~stale" && now[p.Name] == null))
                {
                    var path = (string)p.Value["path"];
                    var value = (string)p.Value["value"];
                    try
                    {
                        if (value != null && (key.GetValue(value) as string) == path) key.DeleteValue(value, false);
                        if (path != null) { Unload(path); if (!TryDelete(path)) stale.Add(path); }
                        removed++;
                    }
                    catch (Exception ex) { Log.Write("library: font " + (string)p.Value["fullName"] + " not removed: " + ex.Message); now[p.Name] = p.Value; }
                }
            }
            // files a running program still held last time
            stale = stale.Where(s => !TryDelete(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (stale.Count > 0) now["~stale"] = new JArray(stale);
            WriteList(listFile, now);
            if (added + removed > 0)
            {
                Log.Write("library: fonts: " + added + " installed or updated, " + removed + " removed (for this Windows user)");
                if (Live) Broadcast();
            }
        }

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
