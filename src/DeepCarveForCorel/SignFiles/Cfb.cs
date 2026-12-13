// Ported from the owner's sign-file converter (cfb.js), 2026-12-12: a small reader for Microsoft Compound File
// Binary (OLE2) containers, version 3 and 4, as FlexiSIGN .fs documents use. Read only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SignFiles
{
    internal sealed class Cfb
    {
        const uint End = 0xFFFFFFFE, Free = 0xFFFFFFFF;

        sealed class Entry { public string Name; public int Type, Left, Right, Child; public uint Start; public long Size; }

        readonly byte[] _b;
        readonly int _ss, _mss;
        readonly uint _miniCut;
        readonly uint[] _fat, _mfat;
        readonly byte[] _mini;
        readonly Dictionary<string, Entry> _files = new Dictionary<string, Entry>(StringComparer.Ordinal);

        public IEnumerable<string> Paths => _files.Keys;

        public Cfb(byte[] b)
        {
            _b = b;
            if (b.Length < 512 || BitConverter.ToUInt32(b, 0) != 0xE011CFD0) throw new InvalidDataException("not an OLE compound file");
            _ss = 1 << BitConverter.ToUInt16(b, 0x1E);
            _mss = 1 << BitConverter.ToUInt16(b, 0x20);
            uint nFat = BitConverter.ToUInt32(b, 0x2C), dirStart = BitConverter.ToUInt32(b, 0x30);
            _miniCut = BitConverter.ToUInt32(b, 0x38);
            uint miniFatStart = BitConverter.ToUInt32(b, 0x3C), nMiniFat = BitConverter.ToUInt32(b, 0x40);
            uint difStart = BitConverter.ToUInt32(b, 0x44);

            var fatSecs = new List<uint>();
            for (int i = 0; i < 109 && fatSecs.Count < nFat; i++) fatSecs.Add(BitConverter.ToUInt32(b, 0x4C + 4 * i));
            int guard = 0;
            while (fatSecs.Count < nFat && difStart != End && difStart != Free && guard++ < 100000)
            {
                int o = SecOffset(difStart), k = _ss / 4 - 1;
                for (int i = 0; i < k && fatSecs.Count < nFat; i++) fatSecs.Add(BitConverter.ToUInt32(b, o + 4 * i));
                difStart = BitConverter.ToUInt32(b, o + 4 * k);
            }
            int per = _ss / 4;
            _fat = new uint[fatSecs.Count * per];
            for (int j = 0; j < fatSecs.Count; j++)
            {
                int o = SecOffset(fatSecs[j]);
                for (int i = 0; i < per; i++) _fat[j * per + i] = BitConverter.ToUInt32(b, o + 4 * i);
            }

            var dir = Big(dirStart, -1);
            var ents = new List<Entry>();
            for (int o = 0; o + 128 <= dir.Length; o += 128)
            {
                int nl = BitConverter.ToUInt16(dir, o + 0x40);
                ents.Add(new Entry
                {
                    Name = Encoding.Unicode.GetString(dir, o, Math.Max(0, Math.Min(64, nl) - 2)),
                    Type = dir[o + 0x42],
                    Left = BitConverter.ToInt32(dir, o + 0x44),
                    Right = BitConverter.ToInt32(dir, o + 0x48),
                    Child = BitConverter.ToInt32(dir, o + 0x4C),
                    Start = BitConverter.ToUInt32(dir, o + 0x74),
                    Size = (long)BitConverter.ToUInt64(dir, o + 0x78),
                });
            }
            if (ents.Count == 0) throw new InvalidDataException("OLE file has no directory");
            var root = ents[0];
            _mini = Big(root.Start, root.Size);
            var mfb = nMiniFat > 0 ? Big(miniFatStart, -1) : new byte[0];
            _mfat = new uint[mfb.Length / 4];
            for (int i = 0; i < _mfat.Length; i++) _mfat[i] = BitConverter.ToUInt32(mfb, 4 * i);

            var seen = new HashSet<int>();
            void Walk(int id, string pre)
            {
                if (id < 0 || id >= ents.Count || !seen.Add(id)) return;
                var e = ents[id];
                Walk(e.Left, pre);
                var p = pre + e.Name;
                if (e.Type == 2) _files[p] = e;
                if (e.Type == 1) Walk(e.Child, p + "/");
                Walk(e.Right, pre);
            }
            Walk(root.Child, "");
        }

        int SecOffset(uint i)
        {
            long o = _ss + (long)i * _ss;
            if (o < 0 || o + _ss > _b.Length) throw new InvalidDataException("OLE sector out of range");
            return (int)o;
        }

        List<uint> Chain(uint start, uint[] table)
        {
            var o = new List<uint>();
            uint c = start;
            int guard = 0;
            while (c != End && c != Free && c < table.Length && guard++ < 10000000) { o.Add(c); c = table[c]; }
            return o;
        }

        byte[] Big(uint start, long size)
        {
            var ch = Chain(start, _fat);
            var ms = new MemoryStream();
            foreach (var s in ch) ms.Write(_b, SecOffset(s), _ss);
            var all = ms.ToArray();
            return size < 0 || size >= all.Length ? all : all.Take((int)size).ToArray();
        }

        /// <summary>The stream at <paramref name="path"/> ("Storage/Sub/Stream"), or null when there is none.</summary>
        public byte[] Read(string path)
        {
            if (!_files.TryGetValue(path, out var e)) return null;
            if (e.Size < _miniCut)
            {
                var ms = new MemoryStream();
                foreach (var i in Chain(e.Start, _mfat))
                {
                    long o = (long)i * _mss;
                    if (o + _mss > _mini.Length) break;
                    ms.Write(_mini, (int)o, _mss);
                }
                var all = ms.ToArray();
                return all.Length > e.Size ? all.Take((int)e.Size).ToArray() : all;
            }
            return Big(e.Start, e.Size);
        }
    }
}
