using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeepCarve.Corel.Tools
{
    /// <summary>
    /// Checks of the shop library's files without CorelDRAW (tools\check-build.ps1 runs <see cref="SelfTest"/>): starting
    /// folders (made once, a removed one stays removed), safe names, the details file round trip, shop only staying on after
    /// a re-save, the sizing rules of Resize template (<see cref="TemplateScale"/>), the sync rules (shop-only items never
    /// sync; Waiting by version), and the Old versions and Deleted names.
    /// Works in a new folder under the system's temporary folder and removes it; never the real library or
    /// %LOCALAPPDATA%\DeepCarveForCorel.
    /// </summary>
    public static class LibrarySelfTest
    {
        public static List<string> SelfTest()
        {
            var bad = new List<string>();
            void Check(bool ok, string what) { if (!ok) bad.Add(what); }
            try { Names(Check); } catch (Exception ex) { bad.Add("names: " + ex.Message); }
            try { Details(Check); } catch (Exception ex) { bad.Add("details: " + ex.Message); }
            try { Sync(Check); } catch (Exception ex) { bad.Add("sync: " + ex.Message); }
            try { Scale(Check); } catch (Exception ex) { bad.Add("scale: " + ex.Message); }
            var root = Path.Combine(Path.GetTempPath(), "deepcarve-library-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try { Files(root, Check); } catch (Exception ex) { bad.Add("files: " + ex.Message); }
            finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
            return bad;
        }

        private static void Names(Action<bool, string> Check)
        {
            Check(LibraryStore.SafeName("A/B:C*D?\"E<F>G|H\\I") == "A-B-C-D--E-F-G-H-I", "safe name: Windows characters become -");
            Check(LibraryStore.SafeName("  M-1024  ") == "M-1024", "safe name: trimmed");
            Check(LibraryStore.SafeName("   ") == "" && LibraryStore.SafeName(null) == "", "safe name: empty stays empty");
            Check(LibraryStore.SafeName(new string('x', 120)).Length == LibraryStore.MaxName, "safe name: at most 80 characters");
            Check(LibraryStore.SafeName("con") == "con-" && LibraryStore.SafeName("NUL.txt") == "NUL-.txt", "safe name: device names get a -");
            Check(LibraryStore.SafeName("Rose 2.") == "Rose 2", "safe name: no dot at the end");
            Check(LibraryStore.OldVersionName("U-101", 3) == "U-101 v3", "old version name");
            Check(LibraryStore.SuggestNumber("FE01.mcd", "Smith order") == "FE01", "number: Monu-Cad file name first");
            Check(LibraryStore.SuggestNumber(null, "Smith order") == "Smith order", "number: else the drawing's name");
            Check(LibraryStore.SuggestNumber("", "Untitled-1") == "", "number: an untitled drawing gives none");
            var tags = LibraryStore.Tags(" rose, Cross ,, rose;heart ");
            Check(tags.SequenceEqual(new[] { "rose", "Cross", "heart" }), "tags: clean comma list");
            Check(LibraryEmblems.IsEmblemName("Emblem") && LibraryEmblems.IsEmblemName("Emblem ROSE") && !LibraryEmblems.IsEmblemName("Emblems")
                  && !LibraryEmblems.IsEmblemName("Monu-Cad art"), "emblem names of Monu-Cad groups");
            Check(LibraryEmblems.EmblemsBranchTag == "DeepCarveEmblem", "emblems branch tag name (change only at merge time)");
        }

        private static void Details(Action<bool, string> Check)
        {
            var it = new LibraryItem
            {
                Kind = LibraryItem.Emblem, Number = "E-7", Name = "Rose", Folder = "Floral", Tags = new List<string> { "rose" },
                Width = 6.5, Height = 4.25, Emblems = 1, Source = "monucad", SourceFile = "ROSE", ShopOnly = true, Version = 3,
                Letters = new List<LibraryItem.Lettering> { new LibraryItem.Lettering { Role = "names", Words = "JOHN" } },
                Main = new LibraryItem.Size { W = 36, H = 24 }
            };
            var back = LibraryItem.FromJson(it.ToJson());
            Check(back != null && back.Kind == "emblem" && back.Number == "E-7" && back.Name == "Rose" && back.Folder == "Floral"
                  && back.Tags.SequenceEqual(new[] { "rose" }) && back.Width == 6.5 && back.Height == 4.25 && back.Emblems == 1
                  && back.Source == "monucad" && back.SourceFile == "ROSE" && back.ShopOnly && back.Version == 3
                  && back.Letters.Count == 1 && back.Letters[0].Role == "names" && back.Main.W == 36 && back.Main.H == 24,
                  "details round trip");
            Check(back != null && !back.Sync.Allowed, "a shop-only item read back may not sync");
            var json = it.ToJson();
            Check(json.Contains("\"shopOnly\"") && json.Contains("\"syncedVersion\"") && json.Contains("\"schema\": 1"), "details file names");
            Check(!json.ToLowerInvariant().Contains("price") && !json.ToLowerInvariant().Contains("customer"), "no prices or customer data in the details");
            var odd = LibraryItem.FromJson("{\"kind\":\"something\",\"version\":0}");
            Check(odd != null && odd.Kind == "monument" && odd.Version == 1 && odd.Tags != null && odd.Sync != null, "details: odd values made safe");

            var tag = LibraryPlacedTag.FromJson(new LibraryPlacedTag { Kind = "monument", Number = "U-1", Version = 2, Place = "abc" }.ToJson());
            Check(tag != null && tag.Number == "U-1" && tag.Version == 2 && tag.Place == "abc", "library tag round trip");
            Check(LibraryPlacedTag.FromJson("not json") == null && LibraryPlacedTag.FromJson(null) == null, "library tag: bad text is no tag");
            Check(LibraryPlacedTag.NewPlace() != LibraryPlacedTag.NewPlace(), "library tag: a new place id each placing");
        }

        private static void Sync(Action<bool, string> Check)
        {
            var own = new LibraryItem { Number = "U-1", Version = 2 };
            own.Sync.SyncedVersion = 1;
            var same = new LibraryItem { Number = "U-2", Version = 1 };
            same.Sync.SyncedVersion = 1;
            var shop = new LibraryItem { Number = "MC-1", Version = 5, ShopOnly = true };
            Check(LibrarySync.MaySync(own) && !LibrarySync.MaySync(shop), "shop-only items never sync");
            shop.Sync.Allowed = true;
            Check(!LibrarySync.MaySync(shop), "shop only wins over allowed");
            var waiting = LibrarySync.Waiting(new[] { own, same, shop });
            Check(waiting.Count == 1 && waiting[0] == own, "waiting: newer versions that may sync");
            Check(LibrarySync.Target == null, "no sync target in this version (nothing is sent)");
            // review fix: anything in a Monu-Cad folder never syncs, even when its details lost the shop-only mark
            var inMc = new LibraryItem { Number = "X-1", Folder = "monu-cad", Version = 2 };
            Check(!LibrarySync.MaySync(inMc), "an item in a Monu-Cad folder never syncs");
            Check(LibraryStore.ShopOnlyByFolder(new LibraryItem { Folder = "Monu-Cad" }) is LibraryItem mcItem && mcItem.ShopOnly && !mcItem.Sync.Allowed,
                  "the Monu-Cad folder makes an item shop only");
            Check(!LibraryStore.ShopOnlyByFolder(new LibraryItem { Folder = "Floral" }).ShopOnly, "another folder leaves shop only alone");

            // shop only is sticky: a re-save without the Monu-Cad tag keeps it, and it never may sync
            var old = new LibraryItem { Number = "MC-1", Version = 2, ShopOnly = true };
            old.Sync.Allowed = false;
            old.Sync.SyncedVersion = 0;
            var now = new LibraryItem { Number = "MC-1", ShopOnly = false };
            LibraryStore.Merge(now, old);
            Check(now.ShopOnly && !now.Sync.Allowed && now.Version == 3, "shop only kept after a re-save, version up");
            var fresh = new LibraryItem { Number = "U-9" };
            LibraryStore.Merge(fresh, null);
            Check(fresh.Version == 1 && fresh.Sync.Allowed && !fresh.ShopOnly, "a first save: version 1, may sync");
            var keep = new LibraryItem { Number = "U-1", Version = 4 };
            keep.Sync.SyncedVersion = 4;
            var again = new LibraryItem { Number = "U-1" };
            LibraryStore.Merge(again, keep);
            Check(again.Version == 5 && again.Sync.SyncedVersion == 4 && LibrarySync.Waiting(new[] { again }).Count == 1, "a re-save is waiting to sync again");
        }

        // Resize template (owner, 2026-12-09): emblems keep their size on a smaller stone and grow on a larger one; bases
        // and caps stay touching; shapes move to the right place
        private static void Scale(Action<bool, string> Check)
        {
            bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;
            Check(Near(TemplateScale.EmblemFactor(0.75, 0.75), 1), "emblem: a smaller stone keeps the size");
            Check(Near(TemplateScale.EmblemFactor(1.5, 1.5), 1.5), "emblem: a larger stone grows it");
            Check(Near(TemplateScale.EmblemFactor(1.5, 0.8), 1) && Near(TemplateScale.EmblemFactor(0.8, 1.5), 1), "emblem: wider but shorter keeps the size");
            Check(Near(TemplateScale.EmblemFactor(1.5, 1.2), 1.2), "emblem: grows by the smaller growth");

            // a 24 x 18 tablet on a 30 x 8 base, a 26 x 2 cap on top
            var tablet = new TemplateScale.Box(-12, 8, 24, 18);
            var bas = new TemplateScale.Box(-15, 0, 30, 8);
            var cap = new TemplateScale.Box(-13, 26, 26, 2);
            Check(TemplateScale.SideOf(tablet, bas) == TemplateScale.Side.Below && TemplateScale.SideOf(tablet, cap) == TemplateScale.Side.Above
                  && TemplateScale.SideOf(tablet, new TemplateScale.Box(14, 9, 4, 6)) == TemplateScale.Side.Beside, "sides of the main piece");
            foreach (var size in new[] { (36.0, 24.0), (18.0, 12.0) })
            {
                var nt = TemplateScale.Main(tablet, size.Item1, size.Item2);
                var what = size.Item1 > 24 ? "growth" : "shrink";
                Check(Near(nt.W, size.Item1) && Near(nt.H, size.Item2) && Near(nt.Bottom, tablet.Bottom) && Near(nt.CX, tablet.CX), "main piece: new size, same bottom and middle (" + what + ")");
                var nb = TemplateScale.Piece(tablet, nt, bas);
                Check(Near(nb.Top, nt.Bottom) && Near(nb.H, 8) && Near(nb.W, 30 * size.Item1 / 24) && Near(nb.CX, nt.CX), "base stays touching, height kept, width times sx (" + what + ")");
                var nc = TemplateScale.Piece(tablet, nt, cap);
                Check(Near(nc.Bottom, nt.Top) && Near(nc.H, 2), "cap stays on top, height kept (" + what + ")");
                // a sub-base under the base: still under it
                var sub = TemplateScale.Piece(tablet, nt, new TemplateScale.Box(-17, -4, 34, 4));
                Check(Near(sub.Top, nb.Bottom), "sub-base stays under the base (" + what + ")");
            }

            // middles: the offset from the host piece's middle times its growth
            var big = TemplateScale.Main(tablet, 36, 27);          // sx = 1.5, sy = 1.5
            var c = TemplateScale.Move(tablet, big, 6, 20);         // 6 right of and 3 above the tablet's middle (0, 17)
            Check(Near(c.X, 9) && Near(c.Y, big.CY + 4.5), "a shape on the tablet moves by its offset times (sx, sy)");
            var nbBig = TemplateScale.Piece(tablet, big, bas);
            var onBase = TemplateScale.Move(bas, nbBig, 10, 5);     // lettering on the base, 1 above its middle
            Check(Near(onBase.X, 15) && Near(onBase.Y, nbBig.CY + 1), "a shape on the base keeps its height on the base");
            Check(!TemplateScale.SticksOut(big, TemplateScale.Box.Around(0, 20, 10, 2)) && TemplateScale.SticksOut(tablet, TemplateScale.Box.Around(0, 20, 30, 2)),
                  "lettering that no longer fits is found");
        }

        private static void Files(string root, Action<bool, string> Check)
        {
            Directory.CreateDirectory(Path.Combine(root, "Etchings"));
            Check(LibraryStore.EnsureStarting(root), "starting folders made");
            var mons = LibraryStore.Folders(root, LibraryItem.Monument);
            var embs = LibraryStore.Folders(root, LibraryItem.Emblem);
            Check(mons.Count == LibraryStore.StartMonuments.Length && LibraryStore.StartMonuments.All(mons.Contains), "monument starting folders");
            Check(embs.Count == LibraryStore.StartEmblems.Length && embs.Contains("Borders & Panels") && embs.Contains("Monu-Cad"), "emblem starting folders");
            Check(!mons.Contains("Etchings") && !embs.Contains("Etchings"), "Etchings is never listed");

            // a folder the owner removes stays removed
            Directory.Delete(Path.Combine(LibraryStore.KindDir(root, LibraryItem.Monument), "Cremation"));
            Check(!LibraryStore.EnsureStarting(root), "starting folders made only once");
            Check(!LibraryStore.Folders(root, LibraryItem.Monument).Contains("Cremation"), "a removed folder stays removed");

            // a save, then a re-save: the first files go to Old versions as "<number> v1"
            var it = new LibraryItem { Kind = LibraryItem.Monument, Number = "U-101", Name = "Serp top", Folder = "Uprights" };
            Save(root, it, null);
            var dir = LibraryStore.FolderDir(root, it.Kind, it.Folder);
            Check(File.Exists(Path.Combine(dir, "U-101.cdr")) && File.Exists(Path.Combine(dir, "U-101.json")) && File.Exists(Path.Combine(dir, "U-101.png")),
                  "a save puts the three files in place");
            Check(!Directory.GetFiles(dir).Any(f => f.Contains(".saving")), "no half-saved files left");
            var list = LibraryStore.List(root, LibraryItem.Monument);
            Check(list.Count == 1 && list[0].Number == "U-101" && list[0].Folder == "Uprights" && list[0].Version == 1, "the list reads the details");

            // the Library tab asks for a design by kind, folder and number: never outside the library (round 3)
            Check(LibraryStore.Find(root, LibraryItem.Monument, "uprights", "U-101")?.Name == "Serp top", "find: a listed design (folder case ignored)");
            Check(LibraryStore.Find(root, LibraryItem.Monument, "Uprights", "..\\U-101") == null, "find: no path in the number");
            Check(LibraryStore.Find(root, LibraryItem.Monument, "..", "U-101") == null, "find: no .. folder");
            Check(LibraryStore.Find(root, LibraryItem.Monument, "Nowhere", "U-101") == null, "find: only a listed folder");
            Check(LibraryStore.Find(root, LibraryItem.Emblem, "Uprights", "U-101") == null, "find: only the kind asked for");
            Check(LibraryStore.Find(root, LibraryItem.Monument, "Uprights", "U-999") == null, "find: a missing design");
            Check(LibraryStore.ThumbData(root, list[0])?.StartsWith("data:image/png;base64,") == true, "thumbnail as a data text");

            var again = new LibraryItem { Kind = LibraryItem.Monument, Number = "U-101", Name = "Serp top 2", Folder = "Uprights" };
            var old = LibraryStore.Read(LibraryStore.FileOf(root, again, ".json"));
            LibraryStore.Merge(again, old);
            Save(root, again, old);
            var oldDir = Path.Combine(dir, LibraryStore.OldVersions);
            Check(File.Exists(Path.Combine(oldDir, "U-101 v1.cdr")) && File.Exists(Path.Combine(oldDir, "U-101 v1.json")), "the old version is kept as U-101 v1");
            list = LibraryStore.List(root, LibraryItem.Monument);
            Check(list.Count == 1 && list[0].Version == 2 && list[0].Name == "Serp top 2", "the list shows only the new version");
            Check(!LibraryStore.Folders(root, LibraryItem.Monument).Contains(LibraryStore.OldVersions), "Old versions is never listed as a folder");

            // review fix: a re-save whose move fails (a locked file) puts everything back, so the design is still listed
            var third = new LibraryItem { Kind = LibraryItem.Monument, Number = "U-101", Name = "Serp top 3", Folder = "Uprights" };
            var second = LibraryStore.Read(LibraryStore.FileOf(root, third, ".json"));
            LibraryStore.Merge(third, second);
            File.WriteAllText(LibraryStore.SavingFile(root, third, ".cdr"), "cdr v3");
            File.WriteAllText(LibraryStore.SavingFile(root, third, ".png"), "png v3");
            LibraryStore.Write(third, LibraryStore.SavingFile(root, third, ".json"));
            bool failed = false;
            try
            {
                LibraryStore.Commit(root, third, second.Version, to => { if (to.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) throw new IOException("locked (test)"); });
            }
            catch (IOException) { failed = true; }
            LibraryStore.DropSaving(root, third);
            list = LibraryStore.List(root, LibraryItem.Monument);
            Check(failed && list.Count == 1 && list[0].Version == 2 && list[0].Name == "Serp top 2" && File.ReadAllText(Path.Combine(dir, "U-101.cdr")) == "cdr v2",
                  "a failed re-save leaves the design listed as it was");
            Check(!File.Exists(Path.Combine(oldDir, "U-101 v2.cdr")) && !Directory.GetFiles(dir).Any(f => f.Contains(".saving")),
                  "a failed re-save leaves no old copy or half-saved file behind");

            // review fix: shop only found from the library (a placed Monu-Cad design whose tags were lost)
            var mc = new LibraryItem { Kind = LibraryItem.Emblem, Number = "ROSE", Folder = "Monu-Cad" };
            Save(root, mc, null);
            var marked = new LibraryItem { Kind = LibraryItem.Emblem, Number = "E-5", Folder = "Floral", ShopOnly = true };
            LibraryStore.Merge(marked, null);
            Save(root, marked, null);
            var open = new LibraryItem { Kind = LibraryItem.Emblem, Number = "E-6", Folder = "Floral" };
            Save(root, open, null);
            Check(LibraryStore.IsShopOnly(root, LibraryItem.Emblem, "ROSE") && LibraryStore.IsShopOnly(root, LibraryItem.Emblem, "E-5")
                  && !LibraryStore.IsShopOnly(root, LibraryItem.Emblem, "E-6") && !LibraryStore.IsShopOnly(root, LibraryItem.Monument, "ROSE"),
                  "shop only found by design number");
            var embList = LibraryStore.List(root, LibraryItem.Emblem);
            Check(embList.Any(i => i.Number == "ROSE" && i.ShopOnly) && LibrarySync.Waiting(embList).All(i => i.Number == "E-6"),
                  "the Monu-Cad folder is listed shop only and never waits to sync");

            // review fix: a folder typed in the setting is never made (a typo would start an empty library); the default is
            var typo = Path.Combine(root, "Libary");
            bool refused = false;
            try { LibraryStore.MustReach(typo, Path.Combine(root, "Library")); } catch (ToolStop) { refused = true; }
            Check(refused && !Directory.Exists(typo), "a missing folder from the setting is not made");
            var def = Path.Combine(root, "Library");
            LibraryStore.MustReach(def, def);
            Check(Directory.Exists(def), "the default library folder is made the first time");

            // delete moves to Deleted, never listed
            var gone = LibraryStore.Delete(root, list[0]);
            Check(gone != null && File.Exists(gone + ".cdr") && gone.Contains(Path.Combine(LibraryStore.Deleted, "Monuments", "Uprights")), "delete moves to Deleted");
            Check(LibraryStore.List(root, LibraryItem.Monument).Count == 0, "a deleted design is not listed");
            Check(!LibraryStore.Folders(root, LibraryItem.Monument).Contains(LibraryStore.Deleted), "Deleted is never listed");
        }

        // the files a save writes, made up (no CorelDRAW): .saving files, then Commit
        private static void Save(string root, LibraryItem it, LibraryItem old)
        {
            Directory.CreateDirectory(LibraryStore.FolderDir(root, it.Kind, it.Folder));
            File.WriteAllText(LibraryStore.SavingFile(root, it, ".cdr"), "cdr v" + it.Version);
            File.WriteAllText(LibraryStore.SavingFile(root, it, ".png"), "png v" + it.Version);
            LibraryStore.Write(it, LibraryStore.SavingFile(root, it, ".json"));
            LibraryStore.Commit(root, it, old?.Version ?? 1);
        }
    }
}
