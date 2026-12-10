using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The names a font file gives itself (its OpenType "name" table): family (1), subfamily (2), full name (4), PostScript
    /// name (6), typographic family (16) and subfamily (17). Owner, 2026-12-09 ("I went from MLC Roman Bold SS to MLC Broad
    /// Double Outline CR Outlined" and the 3D view showed it flat): CorelDRAW gives a text's font by a name Windows cuts to
    /// 31 characters ("MLC Broad Double Outline CR Out"), and the registry lists some fonts only by their file's own name
    /// ("MLCBroadDoubleOutlineCR-Outlined"), so a font's own names are read to find its file. Only the table directory and
    /// the name table are read (never the glyphs), and only from files in Windows' own font folders
    /// (<see cref="LetteringFonts.FontNames"/> decides which). The parsing is pure (<see cref="Parse"/>, LetteringFonts
    /// self-test).
    /// </summary>
    internal static class FontNameTable
    {
        /// <summary>The name ids read: family, subfamily, full, PostScript, typographic family and subfamily.</summary>
        internal static readonly int[] Ids = { 1, 2, 4, 6, 16, 17 };

        /// <summary>
        /// The names of a name table (pure): (id, text) for the ids in <see cref="Ids"/>, Windows Unicode records
        /// (platform 3, UTF-16 big-endian) first, then Mac Roman ones (platform 1, encoding 0) for an id with no Windows record,
        /// English first. Empty when the table is not one.
        /// </summary>
        internal static List<(int Id, string Text)> Parse(byte[] t)
        {
            var found = new List<(int Id, string Text)>();
            if (t == null || t.Length < 6) return found;
            int count = U16(t, 2), strings = U16(t, 4);
            if (6 + count * 12 > t.Length) count = Math.Max(0, (t.Length - 6) / 12);
            var best = new Dictionary<int, (int Rank, string Text)>();
            for (int i = 0; i < count; i++)
            {
                int r = 6 + i * 12;
                int platform = U16(t, r), encoding = U16(t, r + 2), lang = U16(t, r + 4), id = U16(t, r + 6), len = U16(t, r + 8), off = U16(t, r + 10);
                if (Array.IndexOf(Ids, id) < 0) continue;
                int at = strings + off;
                if (at < 0 || len <= 0 || at + len > t.Length) continue;
                string text; int rank;
                if (platform == 3 && (encoding == 1 || encoding == 10 || encoding == 0))
                {
                    text = Encoding.BigEndianUnicode.GetString(t, at, len & ~1);
                    rank = lang == 0x409 ? 0 : 1;
                }
                else if (platform == 1 && encoding == 0)
                {
                    var sb = new StringBuilder(len);
                    for (int k = 0; k < len; k++) sb.Append((char)t[at + k]);   // Mac Roman: the ASCII part is all names use
                    text = sb.ToString();
                    rank = lang == 0 ? 2 : 3;
                }
                else continue;
                text = text.Replace("\0", "").Trim();
                if (text.Length == 0) continue;
                if (!best.TryGetValue(id, out var was) || rank < was.Rank) best[id] = (rank, text);
            }
            foreach (var id in Ids) if (best.TryGetValue(id, out var b)) found.Add((id, b.Text));
            return found;
        }

        /// <summary>
        /// The names of a font file (.ttf, .otf; the first font of a .ttc), or empty when it cannot be read. Reads only the
        /// header, the table directory and the name table.
        /// </summary>
        internal static List<(int Id, string Text)> ReadFile(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096))
                {
                    var head = ReadAt(fs, 0, 12);
                    if (head == null) return new List<(int, string)>();
                    long font = 0;
                    if (head[0] == 't' && head[1] == 't' && head[2] == 'c' && head[3] == 'f')
                    {
                        var first = ReadAt(fs, 12, 4);
                        if (first == null) return new List<(int, string)>();
                        font = U32(first, 0);
                        head = ReadAt(fs, font, 12);
                        if (head == null) return new List<(int, string)>();
                    }
                    int tables = U16(head, 4);
                    if (tables <= 0 || tables > 512) return new List<(int, string)>();
                    var dir = ReadAt(fs, font + 12, tables * 16);
                    if (dir == null) return new List<(int, string)>();
                    for (int i = 0; i < tables; i++)
                    {
                        int r = i * 16;
                        if (dir[r] != 'n' || dir[r + 1] != 'a' || dir[r + 2] != 'm' || dir[r + 3] != 'e') continue;
                        long off = U32(dir, r + 8), len = U32(dir, r + 12);
                        if (len <= 0 || len > 4 * 1024 * 1024) break;
                        return Parse(ReadAt(fs, off, (int)len));
                    }
                }
            }
            catch { }
            return new List<(int, string)>();
        }

        private static byte[] ReadAt(Stream s, long at, int n)
        {
            if (at < 0 || n <= 0 || at + n > s.Length) return null;
            s.Position = at;
            var b = new byte[n];
            int got = 0;
            while (got < n) { int k = s.Read(b, got, n - got); if (k <= 0) return null; got += k; }
            return b;
        }

        private static int U16(byte[] b, int i) => i + 1 < b.Length ? (b[i] << 8) | b[i + 1] : 0;
        private static long U32(byte[] b, int i) => i + 3 < b.Length ? ((long)b[i] << 24) | ((long)b[i + 1] << 16) | ((long)b[i + 2] << 8) | b[i + 3] : 0;

        /// <summary>A name table built from (id, text) records (Windows Unicode, English), for the self-test (pure).</summary>
        internal static byte[] Build(IList<(int Id, string Text)> names)
        {
            var strings = new List<byte>();
            var recs = new List<byte>();
            void P16(List<byte> l, int v) { l.Add((byte)(v >> 8)); l.Add((byte)v); }
            foreach (var (id, text) in names)
            {
                var bytes = Encoding.BigEndianUnicode.GetBytes(text);
                P16(recs, 3); P16(recs, 1); P16(recs, 0x409); P16(recs, id); P16(recs, bytes.Length); P16(recs, strings.Count);
                strings.AddRange(bytes);
            }
            var t = new List<byte>();
            P16(t, 0); P16(t, names.Count); P16(t, 6 + names.Count * 12);
            t.AddRange(recs); t.AddRange(strings);
            return t.ToArray();
        }
    }
}
