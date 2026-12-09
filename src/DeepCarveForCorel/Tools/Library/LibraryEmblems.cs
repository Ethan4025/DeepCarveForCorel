using System;
using Corel.Interop.VGCore;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The one place the shop library recognises an emblem. Merge note: emblem marking is being built on another branch.
    /// At merge time only <see cref="EmblemsBranchTag"/> and <see cref="IsEmblem"/> change; nothing else here reads emblems.
    /// </summary>
    internal static class LibraryEmblems
    {
        /// <summary>
        /// A guess at the tag name the emblems branch writes on an emblem. Read only, never written here: change it (and
        /// <see cref="IsEmblem"/>) when the two branches are merged.
        /// </summary>
        internal const string EmblemsBranchTag = "DeepCarveEmblem";

        /// <summary>
        /// True for an emblem: a shape placed from the library as an emblem (its library tag says kind emblem), a Monu-Cad
        /// emblem group (it carries the Monu-Cad tag and is named "Emblem", or "Emblem &lt;file&gt;" for a .mcc import), or a
        /// shape carrying <see cref="EmblemsBranchTag"/>.
        /// </summary>
        internal static bool IsEmblem(Shape s)
        {
            if (s == null) return false;
            var placed = LibraryPlacedTag.FromJson(ToolKit.GetTag(s, LibraryPlacedTag.TagName));
            if (placed != null && placed.Kind == LibraryItem.Emblem) return true;
            if (ToolKit.GetTag(s, MonuCadDraw.SourceTag) != null)
            {
                string name = null;
                try { name = s.Name; } catch { }
                if (IsEmblemName(name)) return true;
            }
            return ToolKit.GetTag(s, EmblemsBranchTag) != null;
        }

        /// <summary>The name Import Monu-Cad gives an emblem group: "Emblem", or "Emblem " and the file's name.</summary>
        internal static bool IsEmblemName(string name)
        {
            name = (name ?? "").Trim();
            return name.Equals("Emblem", StringComparison.Ordinal) || name.StartsWith("Emblem ", StringComparison.Ordinal);
        }
    }
}
