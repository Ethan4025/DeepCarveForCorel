using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// The details file of one shop library design (<c>&lt;number&gt;.json</c> beside its .cdr and .png). The library lists
    /// and searches these, never the .cdr. Sizes in inches. No prices, no customer or order data (owner, 2026-12-09).
    /// </summary>
    internal sealed class LibraryItem
    {
        internal const string Monument = "monument", Emblem = "emblem";

        [JsonProperty("schema")] public int Schema = 1;
        /// <summary>"monument" or "emblem".</summary>
        [JsonProperty("kind")] public string Kind = Monument;
        /// <summary>The design number: the file name in the library (owner, 2026-12-09: the current files' names for now).</summary>
        [JsonProperty("number")] public string Number = "";
        [JsonProperty("name")] public string Name = "";
        /// <summary>The folder inside Monuments or Emblems it is kept in.</summary>
        [JsonProperty("folder")] public string Folder = "";
        [JsonProperty("tags")] public List<string> Tags = new List<string>();
        /// <summary>The whole saved art (inches).</summary>
        [JsonProperty("width")] public double Width;
        [JsonProperty("height")] public double Height;
        /// <summary>A monument's main piece (the largest granite piece); null for an emblem.</summary>
        [JsonProperty("main")] public Size Main;
        [JsonProperty("pieces")] public int Pieces;
        [JsonProperty("lettering")] public List<Lettering> Letters = new List<Lettering>();
        /// <summary>How many emblems the design holds.</summary>
        [JsonProperty("emblems")] public int Emblems;
        /// <summary>"drawn", "monucad" or "shapebuilder".</summary>
        [JsonProperty("source")] public string Source = "drawn";
        /// <summary>The Monu-Cad file's name when it came from Monu-Cad.</summary>
        [JsonProperty("sourceFile")] public string SourceFile;
        /// <summary>For use in this shop only, never synced (owner, 2026-12-09: Monu-Cad emblems are for the shop only).
        /// Sticky: once true, a re-save keeps it true (<see cref="LibraryStore.Merge"/>).</summary>
        [JsonProperty("shopOnly")] public bool ShopOnly;
        [JsonProperty("sync")] public SyncState Sync = new SyncState();
        /// <summary>1 on the first save, one more on each re-save.</summary>
        [JsonProperty("version")] public int Version = 1;
        /// <summary>When it was saved (ISO 8601).</summary>
        [JsonProperty("saved")] public string Saved;
        /// <summary>The Windows user name of who saved it.</summary>
        [JsonProperty("savedBy")] public string SavedBy;

        internal sealed class Size
        {
            [JsonProperty("w")] public double W;
            [JsonProperty("h")] public double H;
        }

        internal sealed class Lettering
        {
            /// <summary>"family", "names", "dates", "epitaph", "other" or "monucad" (Monu-Cad lettering blocks).</summary>
            [JsonProperty("role")] public string Role;
            [JsonProperty("words")] public string Words;
        }

        /// <summary>The sync hook's state (<see cref="LibrarySync"/>): nothing is sent in this version.</summary>
        internal sealed class SyncState
        {
            /// <summary>May go to the online library once there is one. Always false for a shop-only item.</summary>
            [JsonProperty("allowed")] public bool Allowed = true;
            /// <summary>The version last sent (0: never).</summary>
            [JsonProperty("syncedVersion")] public int SyncedVersion;
        }

        /// <summary>The library folder name of a kind: "Monuments" or "Emblems".</summary>
        internal static string KindFolder(string kind) => kind == Emblem ? "Emblems" : "Monuments";

        /// <summary>"template" or "emblem", for messages.</summary>
        internal static string KindWord(string kind) => kind == Emblem ? "emblem" : "template";

        internal string ToJson() => JsonConvert.SerializeObject(this, Formatting.Indented);

        internal static LibraryItem FromJson(string json)
        {
            var it = JsonConvert.DeserializeObject<LibraryItem>(json ?? "");
            if (it == null) return null;
            it.Kind = it.Kind == Emblem ? Emblem : Monument;
            if (it.Tags == null) it.Tags = new List<string>();
            if (it.Letters == null) it.Letters = new List<Lettering>();
            if (it.Sync == null) it.Sync = new SyncState();
            if (it.ShopOnly) it.Sync.Allowed = false;
            if (it.Version < 1) it.Version = 1;
            return it;
        }
    }

    /// <summary>
    /// The tag on every top shape placed from the shop library (<c>DeepCarveLibraryItem</c>): which design, which version,
    /// and an id of this placing, so Resize and Replace (round 2) find the whole placed template. Written only on placing,
    /// never into a saved library .cdr (Save takes it off the copy).
    /// </summary>
    internal sealed class LibraryPlacedTag
    {
        internal const string TagName = "DeepCarveLibraryItem";

        [JsonProperty("kind")] public string Kind;
        [JsonProperty("number")] public string Number;
        [JsonProperty("version")] public int Version;
        [JsonProperty("place")] public string Place;

        internal string ToJson() => JsonConvert.SerializeObject(this);

        internal static LibraryPlacedTag FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JsonConvert.DeserializeObject<LibraryPlacedTag>(json); } catch { return null; }
        }

        /// <summary>A new id for one placing.</summary>
        internal static string NewPlace() => Guid.NewGuid().ToString("N");
    }
}
