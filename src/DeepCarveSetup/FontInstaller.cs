using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace DeepCarve.Setup
{
    /// <summary>
    /// Installs the fonts carried in the payload for the signed-in Windows user, without administrator rights:
    /// the MLC monument fonts (DeepCarve/Fonts/MLC/*.ttf|otf, when the shop chooses them) and the Geist fonts
    /// the proofs use (DeepCarve/Fonts/Geist/*.ttf, always). The file goes to
    /// %LOCALAPPDATA%\Microsoft\Windows\Fonts and is registered under
    /// HKCU\Software\Microsoft\Windows NT\CurrentVersion\Fonts, the way Windows' own "Install" does.
    /// One font that fails never stops the others. Fonts are never removed by setup.
    /// </summary>
    internal static class FontInstaller
    {
        public const string PayloadFolder = Installer.AddonFolder + "/Fonts/MLC/";
        /// <summary>Geist (vercel/geist-font v1.9.2, SIL Open Font License; OFL.txt beside the fonts).</summary>
        public const string GeistFolder = Installer.AddonFolder + "/Fonts/Geist/";
        private const string FontsKey = @"Software\Microsoft\Windows NT\CurrentVersion\Fonts";

        public sealed class Result
        {
            public string Label = "Fonts";
            public int Installed, Skipped, Failed;
            public readonly List<string> Problems = new List<string>();
            public override string ToString()
                => Label + ": " + Installed + " installed, " + Skipped + " already on this PC" + (Failed > 0 ? ", " + Failed + " not installed" : "") + ".";
        }

        public static string UserFontsDir()
            => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts");

        public static bool IsFont(string name)
        {
            var ext = Path.GetExtension(name ?? "").ToLowerInvariant();
            return ext == ".ttf" || ext == ".otf";
        }

        /// <summary>How many fonts this setup program carries (0 when it was built without them).</summary>
        public static int CountInPayload() => CountInPayload(PayloadFolder);

        /// <summary>How many fonts this setup program carries in one payload folder (<see cref="PayloadFolder"/> or <see cref="GeistFolder"/>).</summary>
        public static int CountInPayload(string folder)
        {
            try
            {
                using (var zip = Installer.OpenPayload())
                    return zip.Entries.Count(e => IsPayloadFont(e, folder));
            }
            catch { return 0; }
        }

        private static bool IsPayloadFont(ZipArchiveEntry e, string folder)
        {
            var name = e.FullName.Replace('\\', '/');
            if (!name.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return false;
            var rest = name.Substring(folder.Length);
            return rest.Length > 0 && rest.IndexOf('/') < 0 && IsFont(rest);
        }

        /// <summary>Installs every MLC font in the payload. <paramref name="say"/> gets one line per problem.</summary>
        public static Result InstallFromPayload(Action<string> say) => InstallFromPayload(PayloadFolder, "Fonts", say);

        /// <summary>Installs every font in one payload folder. <paramref name="say"/> gets one line per problem.</summary>
        public static Result InstallFromPayload(string folder, string label, Action<string> say)
        {
            var r = new Result { Label = label };
            using (var zip = Installer.OpenPayload())
            {
                var fonts = zip.Entries.Where(e => IsPayloadFont(e, folder)).ToList();
                if (fonts.Count == 0) return r;
                var known = KnownFonts();
                bool any = false;
                foreach (var e in fonts)
                {
                    var file = Path.GetFileName(e.FullName.Replace('/', '\\'));
                    try
                    {
                        byte[] data;
                        using (var s = e.Open())
                        using (var ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            data = ms.ToArray();
                        }
                        switch (InstallOne(file, data, known))
                        {
                            case Outcome.Installed: r.Installed++; any = true; break;
                            default: r.Skipped++; break;
                        }
                    }
                    catch (Exception ex)
                    {
                        r.Failed++;
                        var line = file + ": " + ex.Message;
                        r.Problems.Add(line);
                        say?.Invoke("Font not installed: " + line);
                    }
                }
                if (any) BroadcastFontChange();
            }
            return r;
        }

        private enum Outcome { Installed, Skipped }

        /// <summary>The full names (without " (TrueType)") and file names of fonts already registered for
        /// the machine and for this user.</summary>
        private sealed class Known
        {
            public readonly HashSet<string> SystemNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, string> UserNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            /// <summary>File name -> (value name, full path) of every HKCU font value, whatever the value is called
            /// (other tools name them by file stem, Windows by full name).</summary>
            public readonly Dictionary<string, Tuple<string, string>> UserFiles = new Dictionary<string, Tuple<string, string>>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>A registered font path as a full path (bare file names live in the user's fonts folder).</summary>
        private static string FullUserPath(string registered)
        {
            var p = (registered ?? "").Trim().Trim('"');
            if (p.Length == 0) return "";
            try { return Path.GetFullPath(p.IndexOf('\\') >= 0 || p.IndexOf('/') >= 0 ? p : Path.Combine(UserFontsDir(), p)); }
            catch { return p; }
        }

        private static Known KnownFonts()
        {
            var k = new Known();
            try
            {
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var key = hklm.OpenSubKey(FontsKey))
                    if (key != null) foreach (var v in key.GetValueNames()) foreach (var n in SplitNames(v)) k.SystemNames.Add(n);
            }
            catch { /* treat as nothing installed for the machine */ }
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(FontsKey))
                    if (key != null)
                        foreach (var v in key.GetValueNames())
                        {
                            var path = key.GetValue(v) as string ?? "";
                            foreach (var n in SplitNames(v)) k.UserNames[n] = path;
                            var full = FullUserPath(path);
                            if (full.Length > 0)
                            {
                                var fn = Path.GetFileName(full);
                                if (fn.Length > 0 && !k.UserFiles.ContainsKey(fn)) k.UserFiles[fn] = Tuple.Create(v, full);
                            }
                        }
            }
            catch { /* treat as nothing installed for the user */ }
            return k;
        }

        /// <summary>"Name (TrueType)" or "A &amp; B (TrueType)" (font collections) as plain full names.</summary>
        private static IEnumerable<string> SplitNames(string valueName)
        {
            var s = valueName ?? "";
            var p = s.LastIndexOf(" (", StringComparison.Ordinal);
            if (p > 0 && s.EndsWith(")")) s = s.Substring(0, p);
            return s.Split(new[] { " & " }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0);
        }

        private static Outcome InstallOne(string file, byte[] data, Known known)
        {
            var info = ReadFontInfo(data) ?? throw new InvalidDataException("not a font file Windows can read.");
            var valueName = info.FullName + (info.IsCff ? " (OpenType)" : " (TrueType)");

            // On the machine already (C:\Windows\Fonts): same full name registered, or the same file there.
            var winFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), file);
            if (known.SystemNames.Contains(info.FullName) || SameFile(winFile, data.Length)) return Outcome.Skipped;

            var dir = UserFontsDir();
            var dest = Path.GetFullPath(Path.Combine(dir, file));
            if (known.UserNames.TryGetValue(info.FullName, out var registeredPath))
            {
                // Registered for this user under its full name: skip if that file is really there.
                if (File.Exists(FullUserPath(registeredPath))) return Outcome.Skipped;
            }

            // Registered for this user under any value name (other tools use the file stem, e.g.
            // "MLCArt-LineCR-Outlined (TrueType)") pointing to a file with the same name: skip when that file
            // is there with the same size, so no second value is added for the same font.
            string existingValue = null;
            if (known.UserFiles.TryGetValue(file, out var reg))
            {
                if (SameFile(reg.Item2, data.Length)) return Outcome.Skipped;
                // That value points to our destination but the file is missing or different: rewrite the file
                // and keep that one value instead of adding another.
                if (string.Equals(reg.Item2, dest, StringComparison.OrdinalIgnoreCase)) existingValue = reg.Item1;
            }

            Directory.CreateDirectory(dir);
            if (!SameFile(dest, data.Length)) File.WriteAllBytes(dest, data);
            using (var key = Registry.CurrentUser.CreateSubKey(FontsKey))
                key.SetValue(existingValue ?? valueName, dest, RegistryValueKind.String);
            known.UserNames[info.FullName] = dest;
            known.UserFiles[file] = Tuple.Create(existingValue ?? valueName, dest);
            try { AddFontResourceW(dest); } catch { /* the registry entry loads it at the next sign-in */ }
            return Outcome.Installed;
        }

        private static bool SameFile(string path, long size)
        {
            try { var f = new FileInfo(path); return f.Exists && f.Length == size; }
            catch { return false; }
        }

        public sealed class FontInfo
        {
            public string Family, Style, FullName;
            public bool IsCff;   // PostScript outlines (.otf "OTTO"): registered as OpenType
        }

        /// <summary>Reads the names Windows shows from the font's 'name' table, or null if it is not a font.</summary>
        public static FontInfo ReadFontInfo(byte[] d)
        {
            try
            {
                if (d == null || d.Length < 12) return null;
                uint tag = U32(d, 0);
                bool cff = tag == 0x4F54544F;                       // 'OTTO'
                if (!cff && tag != 0x00010000 && tag != 0x74727565) return null;   // 1.0 or 'true'
                int numTables = U16(d, 4);
                int nameOff = -1;
                for (int i = 0; i < numTables; i++)
                {
                    int rec = 12 + i * 16;
                    if (rec + 16 > d.Length) return null;
                    if (U32(d, rec) == 0x6E616D65) { nameOff = (int)U32(d, rec + 8); break; }   // 'name'
                }
                if (nameOff < 0 || nameOff + 6 > d.Length) return null;
                int count = U16(d, nameOff + 2), strings = nameOff + U16(d, nameOff + 4);

                // best (platform, language) per name id: Windows US English, then any Windows, then Mac Roman
                var best = new Dictionary<int, Tuple<int, string>>();
                for (int i = 0; i < count; i++)
                {
                    int r = nameOff + 6 + i * 12;
                    if (r + 12 > d.Length) break;
                    int platform = U16(d, r), encoding = U16(d, r + 2), lang = U16(d, r + 4), id = U16(d, r + 6);
                    int len = U16(d, r + 8), off = strings + U16(d, r + 10);
                    if (id != 1 && id != 2 && id != 4 && id != 16 && id != 17) continue;
                    if (off < 0 || off + len > d.Length) continue;
                    int rank; string text;
                    if (platform == 3 && (encoding == 1 || encoding == 0 || encoding == 10))
                    {
                        rank = lang == 0x409 ? 3 : 2;
                        text = Encoding.BigEndianUnicode.GetString(d, off, len);
                    }
                    else if (platform == 1 && encoding == 0)
                    {
                        rank = 1;
                        text = Encoding.GetEncoding(28591).GetString(d, off, len);
                    }
                    else continue;
                    text = text.Trim('\0', ' ');
                    if (text.Length == 0) continue;
                    if (!best.TryGetValue(id, out var have) || rank > have.Item1) best[id] = Tuple.Create(rank, text);
                }
                string Get(int id) => best.TryGetValue(id, out var t) ? t.Item2 : null;
                var family = Get(1) ?? Get(16);
                var style = Get(2) ?? Get(17) ?? "Regular";
                var full = Get(4);
                if (string.IsNullOrWhiteSpace(full))
                    full = family == null ? null : (style.Equals("Regular", StringComparison.OrdinalIgnoreCase) ? family : family + " " + style);
                if (string.IsNullOrWhiteSpace(full)) return null;
                return new FontInfo { Family = family ?? full, Style = style, FullName = full.Trim(), IsCff = cff };
            }
            catch { return null; }
        }

        private static int U16(byte[] d, int o) => (d[o] << 8) | d[o + 1];
        private static uint U32(byte[] d, int o) => ((uint)d[o] << 24) | ((uint)d[o + 1] << 16) | ((uint)d[o + 2] << 8) | d[o + 3];

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern int AddFontResourceW(string file);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

        /// <summary>Tells running programs the font list changed (WM_FONTCHANGE), without waiting on hung ones.</summary>
        private static void BroadcastFontChange()
        {
            const uint WM_FONTCHANGE = 0x001D, SMTO_ABORTIFHUNG = 0x0002;
            try { SendMessageTimeoutW(new IntPtr(0xFFFF), WM_FONTCHANGE, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, 1000, out _); }
            catch { /* programs pick the fonts up when they start next */ }
        }
    }
}
