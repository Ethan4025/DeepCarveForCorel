using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// The shop setup file (*.dcsetup): its self-test, run by tools\check-build.ps1 through the add-on (split out of
// ShopSetupFile.cs; see the notes at the top of that file). Compiled into the add-on and DeepCarveSetup.exe, as
// ShopSetupFile.cs is.

namespace DeepCarve.Shared
{
    public static partial class ShopSetupFile
    {
        // ---------------------------------------------------------------- self-test (tools\check-build.ps1)

        /// <summary>
        /// Round trip on copies in %TEMP% (never the real settings): a PC's settings are saved as a shop setup, which must
        /// leave out the sign-in, remembered views, last choices and folders inside the profile, and keep folders on a
        /// share; another PC loads it (backup first, values in the file win, the rest kept) and puts the settings back;
        /// files that are not a shop setup are refused. Returns the problems found (none: it works).
        /// </summary>
        // a store for the self-test: passes on to another, counts Apply calls, or fails on Apply
        private sealed class TestStore : IShopSetupStore
        {
            private readonly IShopSetupStore _inner;
            public bool ThrowOnApply;
            public int Applies;
            public TestStore(IShopSetupStore inner) { _inner = inner; }
            public IEnumerable<string> Names() => _inner.Names();
            public JToken Get(string name) => _inner.Get(name);
            public void Apply(IList<KeyValuePair<string, JToken>> changes)
            {
                Applies++;
                if (ThrowOnApply) throw new IOException("test: this step fails");
                _inner.Apply(changes);
            }
        }

        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dc-shopsetup-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                // ---- PC A (the one that saves)
                var profileA = System.IO.Path.Combine(root, "Users", "DesignerA");
                var a = ShopSetupTargets.ForUser(System.IO.Path.Combine(profileA, "AppData", "Local"), System.IO.Path.Combine(profileA, "Documents"));
                var toolsA = new JObject
                {
                    ["lettering.lot-size"] = 0.8,
                    ["shapes.molding-height"] = 1.25,
                    ["shapes.band-gap"] = 40,
                    ["lettering.engrave-extras"] = new JArray("Deep V sunk", "Hand tooled"),
                    ["panels.defaults"] = new JObject { ["Type"] = "single", ["Hard"] = 0.09 },
                    ["fills.ask-empty"] = false,
                    ["shop.folder"] = @"\\server\shop\DeepCarve",
                    ["paths.exports"] = @"S:\DeepCarve\Exports",
                    ["shapebuilder.folder"] = System.IO.Path.Combine(profileA, "Documents", "DeepCarve", "Shape Builder"),
                    ["paths.inserts"] = "%USERPROFILE%\\Documents\\Inserts",
                    ["fills.last"] = "georgia-grey",
                    ["fills.favorites"] = new JArray("a", "b"),
                    ["lettering.lot-last"] = "12",
                    ["paths.deepcarve-before"] = new JArray(@"D:\Old"),
                    ["session.token"] = "abc123",
                    ["orders.contact"] = "someone@example.com",
                    ["ui.window-left"] = 10,
                    ["orders.seen"] = new JObject { ["0001-26-0001"] = new JObject { ["d"] = new JObject { ["h"] = "x" } } },
                };
                WriteText(System.IO.Path.Combine(a.SettingsFolder, "tools.json"), toolsA.ToString());
                WriteText(System.IO.Path.Combine(a.SettingsFolder, "settings.json"), new JObject { ["Autosave"] = false, ["AutosaveMinutes"] = 9 }.ToString());
                WriteText(System.IO.Path.Combine(a.SettingsFolder, "files.json"),
                          new JObject { ["KeepOnTop"] = false, ["Left"] = 100, ["LastFolder"] = @"C:\x", ["LocalFolder"] = @"S:\Files" }.ToString());
                WriteText(System.IO.Path.Combine(a.SettingsFolder, "time", "time.json"),
                          new JObject { ["Settings"] = new JObject { ["Enabled"] = true, ["IdleMinutes"] = 7 }, ["Orders"] = new JObject { ["123"] = new JObject() } }.ToString());
                var sets = System.IO.Path.Combine(root, "shopA", "font-sets.json");
                WriteText(sets, "{ \"sets\": [ { \"name\": \"Classic\" } ] }");

                var src = new Source
                {
                    Settings = ((JObject)ParseJson(File.ReadAllText(System.IO.Path.Combine(a.SettingsFolder, "tools.json")))).Properties().ToDictionary(p => p.Name, p => p.Value),
                    Addon = a.Addon, TimeTracker = a.TimeTracker, Files = a.Files,
                    ShopFile = n => n == "Lettering/font-sets.json" ? sets : null,
                    Profile = profileA, SavedWith = "self-test"
                };
                var path = System.IO.Path.Combine(root, DefaultFileName);
                var saved = Save(src, path, new DateTime(2026, 12, 6, 15, 4, 5, DateTimeKind.Utc));
                var text = File.ReadAllText(path);
                var file = (JObject)ParseJson(text);
                var st = (JObject)file["settings"];
                Check((string)file["type"] == TypeName && (int)file["format"] == FormatVersion, "type and format written");
                Check(st["lettering.lot-size"] != null && st["shapes.molding-height"] != null && st["lettering.engrave-extras"] is JArray && st["panels.defaults"] is JObject, "settings kept");
                Check((string)st["shop.folder"] == @"\\server\shop\DeepCarve" && (string)st["paths.exports"] == @"S:\DeepCarve\Exports", "folders on a share or another drive kept");
                Check(st["shapebuilder.folder"] == null && st["paths.inserts"] == null, "folders inside the profile left out");
                Check(saved.LeftOutFolders.Contains("shapebuilder.folder") && saved.LeftOutFolders.Contains("paths.inserts"), "left-out folders reported");
                Check(st["fills.last"] == null && st["fills.favorites"] == null && st["lettering.lot-last"] == null && st["paths.deepcarve-before"] == null && st["ui.window-left"] == null,
                      "remembered views and last choices left out");
                Check(!IsSetupKey("orders.seen") && st["orders.seen"] == null && text.IndexOf("0001-26-0001", StringComparison.Ordinal) < 0,
                      "this PC's Changed in DeepCarve list left out");
                Check(st["session.token"] == null && st["orders.contact"] == null && text.IndexOf("abc123", StringComparison.Ordinal) < 0 &&
                      text.IndexOf("@example.com", StringComparison.Ordinal) < 0, "sign-in and email left out");
                Check((bool?)file["addon"]?["Autosave"] == false && (int?)file["timeTracker"]?["IdleMinutes"] == 7, "autosave and time tracker kept");
                Check(file["files"]?["Left"] == null && file["files"]?["LastFolder"] == null && (string)file["files"]?["LocalFolder"] == @"S:\Files", "DeepCarve Files: only its settings");
                Check(text.IndexOf("Orders", StringComparison.Ordinal) < 0, "time records left out");
                Check(file["shopFiles"]?["Lettering/font-sets.json"] is JObject, "shop file kept");

                // ---- PC B (the one that loads)
                var profileB = System.IO.Path.Combine(root, "Users", "DesignerB");
                var b = ShopSetupTargets.ForUser(System.IO.Path.Combine(profileB, "AppData", "Local"), System.IO.Path.Combine(profileB, "Documents"));
                var toolsBPath = System.IO.Path.Combine(b.SettingsFolder, "tools.json");
                WriteText(toolsBPath, new JObject { ["lettering.lot-size"] = 0.5, ["lines.width"] = 0.02, ["fills.thumb"] = 80 }.ToString());
                var timeB = System.IO.Path.Combine(b.SettingsFolder, "time", "time.json");
                WriteText(timeB, new JObject { ["Settings"] = new JObject { ["Enabled"] = false, ["IdleMinutes"] = 5 }, ["Orders"] = new JObject { ["9"] = new JObject { ["x"] = 1 } } }.ToString());
                // B points at no shop folder until the setup is applied: the shop file then goes to the (fake) share
                var share = System.IO.Path.Combine(root, "share");
                Directory.CreateDirectory(share);           // the shop folder is there (only folders under it are ever made)
                file["settings"]["shop.folder"] = share;
                WriteText(path, file.ToString(Formatting.Indented));

                var setup = Read(path, out var err);
                Check(setup != null && err == null, "shop setup read back: " + err);
                if (setup != null)
                {
                    Check(setup.SavedText == DateWords(new DateTime(2026, 12, 6, 15, 4, 5, DateTimeKind.Utc).ToLocalTime()), "saved date read");
                    var preview = Compare(setup, b);
                    Check(preview.Changes > 0 && preview.Text.Length > 0, "preview counts changes");
                    var applied = Apply(setup, b, new DateTime(2026, 12, 6, 16, 0, 0));
                    var toolsB = (JObject)ParseJson(File.ReadAllText(toolsBPath));
                    Check((double)toolsB["lettering.lot-size"] == 0.8 && (double)toolsB["shapes.band-gap"] == 40, "values in the file win");
                    Check((double)toolsB["lines.width"] == 0.02 && (int)toolsB["fills.thumb"] == 80, "settings not in the file kept");
                    var timeAfter = (JObject)ParseJson(File.ReadAllText(timeB));
                    Check((bool)timeAfter["Settings"]["Enabled"] == true && (int)timeAfter["Settings"]["IdleMinutes"] == 7 && timeAfter["Orders"]?["9"] != null,
                          "time tracker settings applied, records kept");
                    Check(File.Exists(System.IO.Path.Combine(share, "Lettering", "font-sets.json")), "shop file written where the shop has none");
                    Check(Directory.Exists(applied.BackupFolder) && File.Exists(System.IO.Path.Combine(applied.BackupFolder, "tools.json")), "backup made next to the settings");
                    Check(applied.BackupFolder.StartsWith(b.SettingsFolder, StringComparison.OrdinalIgnoreCase), "backup next to the settings");

                    var latest = LatestBackup(b);
                    Check(latest != null && latest.Folder == applied.BackupFolder, "backup offered");
                    Undo(latest, b);
                    toolsB = (JObject)ParseJson(File.ReadAllText(toolsBPath));
                    Check((double)toolsB["lettering.lot-size"] == 0.5 && toolsB["shapes.band-gap"] == null && toolsB["shop.folder"] == null, "settings from before put back");
                    timeAfter = (JObject)ParseJson(File.ReadAllText(timeB));
                    Check((bool)timeAfter["Settings"]["Enabled"] == false && timeAfter["Orders"]?["9"] != null, "time tracker put back, records kept");
                    Check(!File.Exists(System.IO.Path.Combine(share, "Lettering", "font-sets.json")), "shop file written by the setup removed again");
                    Check(LatestBackup(b) == null, "a backup put back is not offered again");

                    // the shop folder already has its own copy: kept
                    WriteText(System.IO.Path.Combine(share, "Lettering", "font-sets.json"), "{ \"sets\": [] }");
                    var p2 = Compare(setup, b);
                    Check(p2.ShopFilesKept == 1, "shop's own copy of a shop file kept");
                }

                // ---- more cases, each on its own PC under the temp root (never a bare drive letter)
                var small = Parse("{ \"type\": \"DeepCarve shop setup\", \"format\": 1, \"saved\": \"2026-12-06T10:00:00Z\", " +
                                  "\"settings\": { \"lettering.lot-size\": 0.9, \"lines.width\": 0.03, \"shapes.band-gap\": null }, " +
                                  "\"addon\": { \"Autosave\": false }, \"timeTracker\": { \"Enabled\": false } }", out var smallErr);
                Check(small != null, "small shop setup read: " + smallErr);
                ShopSetupTargets NewPc(string name, string tools)
                {
                    var pr = System.IO.Path.Combine(root, "Users", name);
                    var tg = ShopSetupTargets.ForUser(System.IO.Path.Combine(pr, "AppData", "Local"), System.IO.Path.Combine(pr, "Documents"));
                    WriteText(System.IO.Path.Combine(tg.SettingsFolder, "tools.json"), tools);
                    return tg;
                }
                JObject ToolsOf(ShopSetupTargets tg) => (JObject)ParseJson(File.ReadAllText(System.IO.Path.Combine(tg.SettingsFolder, "tools.json")));
                if (small != null)
                {
                    // (1) a step that fails: what was already changed is put back
                    var c = NewPc("DesignerC", "{ \"lettering.lot-size\": 0.5 }");
                    c.Addon = new TestStore(c.Addon) { ThrowOnApply = true };
                    bool threw = false;
                    try { Apply(small, c, new DateTime(2026, 12, 6, 17, 0, 0)); } catch (IOException) { threw = true; }
                    Check(threw && (double)ToolsOf(c)["lettering.lot-size"] == 0.5 && ToolsOf(c)["lines.width"] == null, "failed apply puts the first part back");

                    // (2) the same file twice: the second makes no backup, and the first backup is still offered
                    var d = NewPc("DesignerD", "{ \"lettering.lot-size\": 0.5, \"shapes.band-gap\": 40 }");
                    var d1 = Apply(small, d, new DateTime(2026, 12, 6, 17, 0, 0));
                    var d2 = Apply(small, d, new DateTime(2026, 12, 6, 17, 5, 0));
                    Check(d1.BackupFolder != null && d2.BackupFolder == null && d2.Changes == 0, "no backup when nothing changes");
                    Check(LatestBackup(d)?.Folder == d1.BackupFolder, "the real backup is still offered");
                    Check(ToolsOf(d)["shapes.band-gap"] == null, "null in the file: back to the starting value");

                    // (3) time.json that can't be read: the tool settings are still applied, time.json is not touched
                    var e = NewPc("DesignerE", "{ \"lettering.lot-size\": 0.5 }");
                    var timeE = System.IO.Path.Combine(e.SettingsFolder, "time", "time.json");
                    WriteText(timeE, "{ broken");
                    var ea = Apply(small, e, new DateTime(2026, 12, 6, 17, 0, 0));
                    Check((double)ToolsOf(e)["lettering.lot-size"] == 0.9 && ea.Skipped.Count == 1 && File.ReadAllText(timeE) == "{ broken",
                          "an unreadable time.json only leaves its own part out");

                    // (4) a shop folder that is not there: nothing is made, the settings still apply
                    var f = NewPc("DesignerF", "{ }");
                    var gone = System.IO.Path.Combine(root, "nothere", "shop");
                    var withShop = Parse("{ \"type\": \"DeepCarve shop setup\", \"format\": 1, \"settings\": { \"lines.width\": 0.03, \"shop.folder\": " +
                                         JsonConvert.ToString(gone) + " }, \"shopFiles\": { \"Lettering/font-sets.json\": { \"sets\": [] } } }", out var wsErr);
                    Check(withShop != null, "shop setup with a shop folder read: " + wsErr);
                    if (withShop != null)
                    {
                        var fa = Apply(withShop, f, new DateTime(2026, 12, 6, 17, 0, 0));
                        Check(!Directory.Exists(System.IO.Path.Combine(root, "nothere")) && fa.ShopFilesNotWritten.Count == 1 && (double)ToolsOf(f)["lines.width"] == 0.03,
                              "a shop folder that is not there is never made; the settings still apply");
                    }

                    // (5) a backup setup made (this PC's own values) is put back into this PC's tools.json only
                    var g = NewPc("DesignerG", "{ \"lettering.lot-size\": 0.5 }");
                    Apply(small, g, new DateTime(2026, 12, 6, 17, 0, 0));
                    var g2 = NewPc("DesignerG", File.ReadAllText(System.IO.Path.Combine(g.SettingsFolder, "tools.json")));
                    var shopStore = new TestStore(g2.Tools);
                    var pcStore = new TestStore(g2.Tools);
                    g2.Tools = shopStore; g2.ToolsPcOnly = pcStore; g2.ToolsArePcOnly = false;
                    Undo(LatestBackup(g2), g2);
                    Check(shopStore.Applies == 0 && pcStore.Applies == 1 && (double)ToolsOf(g2)["lettering.lot-size"] == 0.5,
                          "a backup setup made is put back into this PC's own settings, never the shop's");
                }

                // ---- files that are not a shop setup
                string Bad(string content)
                {
                    var p = System.IO.Path.Combine(root, "bad-" + Guid.NewGuid().ToString("N").Substring(0, 6) + Extension);
                    File.WriteAllText(p, content);
                    var r = Read(p, out var e);
                    return r == null ? e : null;
                }
                Check(Bad("not json at all") != null, "text that is not JSON refused");
                Check(Bad("{ \"type\": \"something else\", \"format\": 1, \"settings\": { \"lines.width\": 1 } }") != null, "wrong type refused");
                Check((Bad("{ \"type\": \"DeepCarve shop setup\", \"format\": 99, \"settings\": { \"lines.width\": 1 } }") ?? "").Contains("newer"), "newer format refused");
                Check(Bad("[1, 2, 3]") != null, "a list refused");
                var big = System.IO.Path.Combine(root, "big" + Extension);
                using (var fs = new FileStream(big, FileMode.Create)) fs.SetLength(MaxBytes + 1);
                Check(Read(big, out var bigErr) == null && (bigErr ?? "").Contains("5 MB"), "file over 5 MB refused");
                var odd = Parse("{ \"type\": \"DeepCarve shop setup\", \"format\": 1, \"settings\": { \"lines.width\": 0.02, \"..\\\\..\\\\evil\": 1, " +
                                "\"session.token\": \"x\", \"fills.last\": \"y\", \"lines.email\": \"a@b.test\" }, \"addon\": { \"AutosaveMinutes\": 500, \"Other\": 1 }, " +
                                "\"shopFiles\": { \"..\\\\..\\\\Windows\\\\win.ini\": {} }, \"future\": 1 }", out var oddErr);
                Check(odd != null && odd.Settings.Count == 1 && odd.Settings["lines.width"] != null && odd.Addon.Count == 0 && odd.ShopFiles.Count == 0 && odd.Ignored >= 6,
                      "unknown, unsafe and out-of-range entries ignored: " + oddErr);
            }
            catch (Exception ex) { fails.Add("self-test stopped: " + ex.Message); }
            finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
            return fails;
        }
    }
}
