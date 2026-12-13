// Bytes kept in 1 MB pieces with 64-bit offsets (2026-12-12): a FlexiSIGN page with large pictures unpacks to more than
// the 2 GB one .NET array can hold (3.6 GB seen in a 97 MB .fs), so the object tree is read from this instead.
using System;
using System.Collections.Generic;
using System.IO;

namespace SignFiles
{
    internal sealed class Raw
    {
        const int Bits = 20, Size = 1 << Bits, Mask = Size - 1;
        readonly List<byte[]> _parts = new List<byte[]>();
        long _filled;

        /// <summary>The number of bytes held.</summary>
        public long Length { get; private set; }

        public static Raw From(byte[] b)
        {
            var r = new Raw();
            r.Write(b, 0, b.Length);
            return r;
        }

        public void Write(byte[] src, int off, int count)
        {
            while (count > 0)
            {
                int at = (int)(_filled & Mask);
                if (at == 0) _parts.Add(new byte[Size]);
                int n = Math.Min(count, Size - at);
                Buffer.BlockCopy(src, off, _parts[_parts.Count - 1], at, n);
                off += n; count -= n; _filled += n;
            }
            Length = _filled;
        }

        /// <summary>Keeps only the first <paramref name="len"/> bytes.</summary>
        public void Cut(long len) { if (len < Length) Length = len; }

        public byte this[long i]
        {
            get
            {
                if (i < 0 || i >= Length) throw new InvalidDataException("read past the end of the data");
                return _parts[(int)(i >> Bits)][i & Mask];
            }
        }

        ulong Le(long o, int n)
        {
            if (o < 0 || o + n > Length) throw new InvalidDataException("read past the end of the data");
            int at = (int)(o & Mask);
            var p = _parts[(int)(o >> Bits)];
            ulong v = 0;
            if (at + n <= Size)
            {
                for (int k = n - 1; k >= 0; k--) v = (v << 8) | p[at + k];
                return v;
            }
            for (int k = n - 1; k >= 0; k--) v = (v << 8) | this[o + k];
            return v;
        }

        public ushort U16(long o) => (ushort)Le(o, 2);
        public uint U32(long o) => (uint)Le(o, 4);
        public ulong U64(long o) => Le(o, 8);
        public double Dbl(long o) => BitConverter.Int64BitsToDouble((long)Le(o, 8));
    }
}
