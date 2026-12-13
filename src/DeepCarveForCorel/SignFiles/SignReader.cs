// Reads one sign-shop file into joined outlines in inches (owner, 2026-12-12: Import Flexi in the Library menu).
// The readers are ported from the owner's sign-file converter (Documents\Sign Files Converted\Converter).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SignFiles
{
    public static class SignReader
    {
        /// <summary>The file types read, lower case with the dot.</summary>
        public static readonly string[] Extensions = { ".fs", ".eps", ".plt", ".scv" };

        public static bool Reads(string path) => Extensions.Contains((Path.GetExtension(path) ?? "").ToLowerInvariant());

        /// <summary>
        /// Reads the file and joins its open pieces into outlines. Throws <see cref="InvalidDataException"/> when the file
        /// is not one these readers understand (also for a damaged file).
        /// </summary>
        public static SignDrawing Read(string path)
        {
            var ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length == 0) throw new InvalidDataException("the file is empty (0 bytes)");
            var notes = new List<string>();
            var seen = new HashSet<string>();
            var sink = new NoteSink(notes, seen);
            List<SignShape> shapes;
            string kind;
            try
            {
                switch (ext)
                {
                    case ".fs": kind = "Flexi"; shapes = FlexiFile.Read(bytes, sink); break;
                    case ".eps": kind = "EPS"; shapes = EpsFile.Read(bytes, sink); break;
                    case ".plt": kind = "Plot file"; shapes = HpglFile.Read(bytes, sink); break;
                    case ".scv": kind = "CASmate"; shapes = ScvFile.Read(bytes, sink); break;
                    default: throw new InvalidDataException("not a sign file this import reads");
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IndexOutOfRangeException || ex is OverflowException || ex is FormatException)
            {
                throw new InvalidDataException("the file is damaged or not understood (" + ex.Message + ")", ex);
            }
            var outlines = SignGeom.Join(shapes);
            return new SignDrawing { Kind = kind, Outlines = outlines, Notes = notes, Bounds = SignGeom.Bounds(outlines) };
        }

        /// <summary>Keeps each note once, in the order first given.</summary>
        sealed class NoteSink : ICollection<string>
        {
            readonly List<string> _list; readonly HashSet<string> _seen;
            public NoteSink(List<string> list, HashSet<string> seen) { _list = list; _seen = seen; }
            public void Add(string item) { if (item != null && _seen.Add(item)) _list.Add(item); }
            public int Count => _list.Count;
            public bool IsReadOnly => false;
            public void Clear() { _list.Clear(); _seen.Clear(); }
            public bool Contains(string item) => _seen.Contains(item);
            public void CopyTo(string[] array, int arrayIndex) => _list.CopyTo(array, arrayIndex);
            public bool Remove(string item) { _seen.Remove(item); return _list.Remove(item); }
            public IEnumerator<string> GetEnumerator() => _list.GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => _list.GetEnumerator();
        }
    }
}
