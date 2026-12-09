// Copied from Documents\Monu-Cad Converted\Monu-Cad Converter App\src\MonuCad.Core (owner's own code). Keep the two copies the same.
// One call to read a Monu-Cad file and get everything needed to write it out.
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MonuCad
{
    public sealed class ConvertedDrawing
    {
        public string SourcePath;
        /// <summary>Suggested output name without extension (fonts get their title, e.g. "Press Modified Roman (mcalf010)").</summary>
        public string Name;
        /// <summary>"Drawings", "Emblems" or "Lettering fonts".</summary>
        public string Category;
        public McdFile File;
        /// <summary>Primitives as Monu-Cad stores them (loose lines and arcs).</summary>
        public List<Prim> Raw;
        /// <summary>The output: joined outlines (or Raw when joining is off), plus hidden text.</summary>
        public List<Prim> Shapes;
        /// <summary>xmin, ymin, xmax, ymax in inches.</summary>
        public double[] Bounds;
        public List<string> Warnings = new List<string>();
        public double Width => Bounds[2] - Bounds[0];
        public double Height => Bounds[3] - Bounds[1];
        public int ClosedCount => Shapes.OfType<PathPrim>().Count(p => p.Closed);
        public int OpenCount => Shapes.OfType<PathPrim>().Count(p => !p.Closed);
    }

    public static class MonuCadConverter
    {
        public static readonly string[] Extensions = { ".mcd", ".mcc", ".fnt" };

        public static bool IsMonuCadFile(string path) => Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());

        public static ConvertedDrawing Convert(string path, ConvertOptions o, FontLibrary fonts)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var f = McdFile.Load(path);
            if (!f.FullyRead) throw new InvalidDataException($"file only partly understood ({f.End} of {f.Len} bytes)");
            var warn = new SortedSet<string>();
            var raw = ext == ".fnt" ? Geom.FontChart(f) : Geom.Flatten(f, warn, o, fonts);
            var name = Path.GetFileNameWithoutExtension(path);
            if (ext == ".fnt" && fonts != null && fonts.Titles.TryGetValue(name, out var title)) name = title + " (" + name + ")";
            return new ConvertedDrawing
            {
                SourcePath = path,
                Name = name,
                Category = ext == ".mcd" ? "Drawings" : ext == ".mcc" ? "Emblems" : "Lettering fonts",
                File = f,
                Raw = raw,
                Shapes = o.Join ? Geom.Join(raw, o) : raw,
                Bounds = Geom.Bounds(raw),
                Warnings = warn.ToList()
            };
        }
    }
}
