using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Connection;
using DeepCarve.Corel.Models;
using DeepCarve.Corel.Proofs;

// The tools\check-build.ps1 self-test of ceramic and etching pictures (Proofs\PictureService.cs): the one slot table, the
// file names (never replacing a file), and the "Saved here only" rule of the upload, with a fake DeepCarve client.
// Every file lives in a folder under %TEMP%; no network call is made and no real list, order folder or setting is touched.

namespace DeepCarve.Corel.Tools
{
    internal static class PictureSelfTest
    {
        internal static List<string> SelfTest()
        {
            var fails = new List<string>();
            var logged = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var root = Path.Combine(Path.GetTempPath(), "dc-picture-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                // ---- the table ----
                Check(PictureSlots.Table.Count == 6, "the table has 6 rows");
                void Slot(string use, string kind, int id, string name)
                {
                    var s = PictureSlots.Find(use, kind);
                    Check(s != null && s.SlotId == id && s.SlotName == name, use + " " + kind + " -> " + name + " (" + id + ")");
                }
                Slot("Ceramic", "Production", 186, "Production Ceramic");
                Slot("Ceramic", "Proof", 194, "Ceramic Design");
                Slot("Ceramic", "Original", 166, "Original Photo");
                Slot("Etching", "Production", 185, "Production Etching");
                Slot("Etching", "Proof", 167, "Etching");
                Slot("Etching", "Original", 166, "Original Photo");
                Check(PictureSlots.Find(" ceramic ", "PROOF")?.SlotId == 194, "the table is found whatever the case");
                Check(PictureSlots.Find("Other", "Proof") == null && PictureSlots.Find("Ceramic", null) == null, "Other and a missing kind have no slot");
                Check(PictureSlots.Table.Select(s => s.Use + "|" + s.Kind).Distinct().Count() == 6, "each answer is in the table once");
                // round 11 (owner 2026-12-08): what goes where, and the ceramic print file is a PDF
                Check(PictureSlots.Table.All(s => !string.IsNullOrWhiteSpace(s.What) && s.What.IndexOf('…') < 0), "each slot says what goes there");
                Check(PictureSlots.Find("Ceramic", "Production").MoreFormats.SequenceEqual(new[] { "pdf" })
                      && PictureSlots.Table.Count(s => s.MoreFormats.Count > 0) == 1, "only the ceramic print file (Production Ceramic) also takes a PDF");
                Check(PictureSlots.Find("Etching", "Production").What.Contains("PhotoGrave") && PictureSlots.Find("Etching", "Proof").What.Contains("BMP")
                      && PictureSlots.Find("Ceramic", "Proof").What.Contains("PNG"), "the slot words: PhotoGrave copy, etching BMP, ceramic PNG");
                // owner, 2026-12-09 (answer 1 "b"): the add-on's own BMP is the Etching proof; a PhotoGrave proof added by hand
                // (any picture, Etching, Proof) still goes to the same slot
                var etchProof = PictureSlots.Find("Etching", "Proof");
                Check(etchProof.What.Contains("Make etching BMP") && etchProof.What.Contains("PhotoGrave") && etchProof.What.Contains("by hand"),
                      "the Etching proof slot says the add-on's BMP goes there and a PhotoGrave proof can be added by hand");
                Check(PictureSlots.Accepts(etchProof, "x.bmp") && PictureSlots.Accepts(etchProof, "x.jpg") && PictureSlots.Accepts(etchProof, "x.TIF")
                      && PictureSlots.Accepts(etchProof, "x.png"), "the Etching proof slot takes the BMP and a PhotoGrave picture added by hand");
                Check(PictureSlots.Accepts(PictureSlots.Find("Ceramic", "Production"), "x.PDF") && !PictureSlots.Accepts(PictureSlots.Find("Ceramic", "Proof"), "x.pdf")
                      && !PictureSlots.Accepts(null, "x.pdf") && PictureSlots.Accepts(null, "x.bmp") && !PictureSlots.Accepts(PictureSlots.Find("Ceramic", "Production"), "x.svg"),
                      "which slot takes which file");

                // ---- which files are pictures ----
                foreach (var yes in new[] { "a.jpg", "a.JPEG", "a.png", "a.tif", "a.TIFF", "a.bmp", "a.gif", "a.webp", "a.heic" })
                    Check(PictureSlots.IsPicture(yes), yes + " is a picture");
                foreach (var no in new[] { "a.pdf", "a.svg", "a.cdr", "a", "", null, "a.jpg.txt" })
                    Check(!PictureSlots.IsPicture(no), (no ?? "null") + " is not a picture");

                // ---- names ----
                Check(PictureService.StemFor("0002-26-0052", "Ceramic", "Proof", null) == "0002-26-0052 Ceramic Proof", "name of a ceramic proof");
                Check(PictureService.StemFor("0002-26-0052", "etching", "production", "x") == "0002-26-0052 Etching Production", "name of an etching (case)");
                Check(PictureService.StemFor("A/B 1", "Ceramic", "Original", null) == "A_B_1 Ceramic Original", "an order number is made safe for a file name");
                Check(PictureService.StemFor("0002-26-0052", "Other", null, "IMG_0001") == "0002-26-0052 IMG_0001", "Other keeps the picture's own name");
                Check(PictureService.StemFor("0002-26-0052", "Other", null, "image") == "0002-26-0052 Picture", "a pasted picture is called Picture");
                Check(PictureService.StemFor("0002-26-0052", "Other", null, "0002-26-0052 stone") == "0002-26-0052 stone", "the order number is not put in twice");
                Check(PictureService.StemFor("0002-26-0052", "Other", null, "a:b?c") == "0002-26-0052 a_b_c", "characters Windows refuses are replaced");
                Check(PictureService.ExtensionOf("x.JPEG") == ".jpg" && PictureService.ExtensionOf("x.TIFF") == ".tiff", "extensions");

                // ---- save: order folder and local documents folder, never replacing a file ----
                var orders = Path.Combine(root, "orders");
                var local = Path.Combine(root, "local");
                // the service's log lines go into a failure's text; its own lock name, never the real list's
                var pics = new PictureService(Path.Combine(root, "store"), () => orders, () => local, line => { lock (logged) logged.Add(line); },
                                              "DeepCarveForCorel.PictureStore.SelfTest." + Guid.NewGuid().ToString("N"));
                var src = Path.Combine(root, "in", "photo.jpeg");
                Directory.CreateDirectory(Path.GetDirectoryName(src));
                File.WriteAllBytes(src, new byte[] { 0xFF, 0xD8, 0xFF, 1, 2, 3 });
                const string order = "0002-26-0052";
                var p1 = pics.Save(order, "Ceramic", "Proof", src, sample: false);
                var dir = Path.Combine(orders, order, "pictures");
                Check(p1.FilePath == Path.Combine(dir, order + " Ceramic Proof.jpg") && File.Exists(p1.FilePath), "saved as <order> Ceramic Proof.jpg in the order's pictures folder");
                Check(p1.SlotId == 194 && p1.SlotName == "Ceramic Design" && p1.Use == "Ceramic" && p1.Kind == "Proof" && p1.Format == "jpg", "the record has the slot");
                Check(p1.LocalPath != null && File.Exists(p1.LocalPath) && Path.GetDirectoryName(p1.LocalPath) == Path.Combine(local, order, "Whole order"),
                      "a copy is in the local documents folder (Whole order)");
                Check(File.Exists(src), "the original stays where it is");
                File.WriteAllBytes(src, new byte[] { 0xFF, 0xD8, 0xFF, 9, 9 });
                var p2 = pics.Save(order, "Ceramic", "Proof", src, sample: false);
                Check(p2.FilePath == Path.Combine(dir, order + " Ceramic Proof (2).jpg"), "a second one is numbered (2)");
                Check(File.ReadAllBytes(p1.FilePath).Length == 6, "the first file is not replaced");
                Check(p2.LocalPath != null && p2.LocalPath != p1.LocalPath && File.Exists(p1.LocalPath), "the first local copy is not replaced");
                var p3 = pics.Save(order, "Ceramic", "Proof", src, sample: false);
                Check(p3.FilePath == Path.Combine(dir, order + " Ceramic Proof (3).jpg"), "a third one is numbered (3)");
                var etch = pics.Save(order, "Etching", "Proof", src, sample: false);
                Check(etch.SlotId == 167 && Path.GetFileName(etch.FilePath) == order + " Etching Proof.jpg", "an etching proof");
                var other = pics.Save(order, "Other", null, src, sample: false, originalName: "IMG_7.jpeg");
                Check(other.SlotId == null && other.Use == "Other" && Path.GetFileName(other.FilePath) == order + " IMG_7.jpg", "Other is only saved, with its own name");
                bool refused = false;
                try { pics.Save(order, "Ceramic", "", src, sample: false); } catch (InvalidOperationException) { refused = true; }
                Check(refused, "Ceramic without a kind is not saved");
                refused = false;
                var pdf = Path.Combine(root, "in", "layout.pdf"); File.WriteAllText(pdf, "%PDF");
                try { pics.Save(order, "Ceramic", "Proof", pdf, sample: false); } catch (InvalidOperationException) { refused = true; }
                Check(refused, "a PDF is not saved as a picture");
                Check(pics.List(order).Count == 5 && pics.Find(p2.PictureId)?.FilePath == p2.FilePath, "the list has the saved pictures");

                // ---- upload: "Saved here only" for every refusal or failure ----
                var fake = new FakeClient();
                PictureUploadOutcome Up(PictureRecord r) => pics.UploadAsync(fake, r).GetAwaiter().GetResult();

                fake.Next = ProofUploadResult.Fail("format", "DeepCarve does not take this file (422: FILE_NOT_ALLOWED).");
                var o1 = Up(p1);
                Check(!o1.Ok && o1.HereOnly, "a refused format is Saved here only");
                Check(fake.LastSlot == 194 && fake.LastOrder == order && fake.LastName == order + " Ceramic Proof.jpg", "uploaded by slot id, under the saved name");
                var r1 = pics.Find(p1.PictureId);
                Check(r1.KeptHereOnly && !r1.Uploaded && !string.IsNullOrEmpty(r1.UploadError), "the refusal is written on the record");
                Check(o1.Message.Contains(Path.Combine(local, order, "Whole order")), "the message says where the picture is kept");

                foreach (var reason in new[] { "network", "timeout", "refused", "noOrder", "tooBig", "error" })
                {
                    fake.Next = ProofUploadResult.Fail(reason, "failed: " + reason);
                    var o = Up(p2);
                    Check(!o.Ok && o.HereOnly && pics.Find(p2.PictureId).KeptHereOnly, reason + " is Saved here only");
                    Check(o.TimedOut == (reason == "timeout") && pics.Find(p2.PictureId).UploadTimedOut == (reason == "timeout"),
                          reason + (reason == "timeout" ? " asks to check before uploading again" : " is not a timeout"));
                }
                fake.Next = ProofUploadResult.Fail("tooBig", "This file is too large to upload to DeepCarve (over 25 MB). It is saved on this PC.");
                var oBig = Up(p2);
                Check(oBig.HereOnly && oBig.Message.IndexOf("on this PC", StringComparison.Ordinal) == oBig.Message.LastIndexOf("on this PC", StringComparison.Ordinal),
                      "a message that already says the file is on this PC does not say it twice");

                var gone = pics.Save(order, "Etching", "Original", src, sample: false);
                File.Delete(gone.FilePath); File.Delete(gone.LocalPath);
                fake.Next = ProofUploadResult.Fail("noFile", "The file is no longer on this PC.");
                var oGone = Up(gone);
                var rGone = pics.Find(gone.PictureId);
                Check(!oGone.Ok && !oGone.HereOnly && !rGone.KeptHereOnly, "a picture no longer on this PC is not Saved here only");
                Check(oGone.Message.IndexOf("kept on this PC", StringComparison.Ordinal) < 0 && rGone.UploadError != null && rGone.UploadError.Contains("no longer on this PC"),
                      "it says plainly that the picture is no longer on this PC");

                fake.Connected = false;
                int calls = fake.Calls;
                var o3 = Up(p3);
                Check(!o3.Ok && !o3.HereOnly && fake.Calls == calls, "signed out: nothing is sent, not Saved here only");
                Check(!pics.Find(p3.PictureId).KeptHereOnly && pics.Find(p3.PictureId).UploadError == null, "signed out is not written on the record");
                fake.Connected = true;

                var sampleRec = pics.Save(order, "Etching", "Original", src, sample: true);
                calls = fake.Calls;
                var o4 = Up(sampleRec);
                Check(!o4.Ok && !o4.HereOnly && fake.Calls == calls, "a sample order's picture is never sent");

                calls = fake.Calls;
                var o5 = Up(other);
                Check(!o5.Ok && fake.Calls == calls, "Other has no slot: never sent");

                fake.Next = new ProofUploadResult { Ok = true, MediaId = "m-1" };
                var o6 = Up(pics.Find(p1.PictureId));            // Upload again after Saved here only
                var r6 = pics.Find(p1.PictureId);
                Check(o6.Ok && r6.Uploaded && !r6.KeptHereOnly && r6.UploadError == null && r6.MediaId == "m-1", "Upload again: uploaded, Saved here only cleared");
                Check(o6.Message == "Uploaded to DeepCarve (Ceramic Design).", "the message names the slot");
                calls = fake.Calls;
                var o7 = Up(r6);
                Check(o7.Ok && fake.Calls == calls, "an uploaded picture is not sent twice");

                fake.Next = new ProofUploadResult { Ok = true, MediaId = "m-2" };
                Up(etch);
                Check(fake.LastSlot == 167, "Etching Proof goes to slot 167");
                var prod = pics.Save(order, "Etching", "Production", src, sample: false);
                fake.Next = new ProofUploadResult { Ok = true };
                Up(prod);
                Check(fake.LastSlot == 185, "Etching Production goes to slot 185");
                Check(fake.NameCalls == 0, "the upload by name is never used for pictures");

                // ---- round 11: the ceramic print PDF, files made from the selection, the etching BMP ----
                var pdfIn = Path.Combine(root, "in", "print.pdf"); File.WriteAllText(pdfIn, "%PDF-1.4 test");
                var cp1 = pics.Save(order, "Ceramic", "Production", pdfIn, sample: false);
                var cp2 = pics.Save(order, "Ceramic", "Production", pdfIn, sample: false);
                Check(Path.GetFileName(cp1.FilePath) == order + " Ceramic Production.pdf" && cp1.Format == "pdf" && cp1.SlotId == 186,
                      "the ceramic print PDF is saved for Production Ceramic");
                Check(Path.GetFileName(cp2.FilePath) == order + " Ceramic Production (2).pdf" && File.ReadAllText(cp1.FilePath) == "%PDF-1.4 test",
                      "a second print PDF is numbered, the first is not replaced");
                foreach (var badSlot in new[] { new[] { "Ceramic", "Proof" }, new[] { "Etching", "Production" }, new[] { "Other", null } })
                {
                    refused = false;
                    try { pics.Save(order, badSlot[0], badSlot[1], pdfIn, sample: false); } catch (InvalidOperationException) { refused = true; }
                    Check(refused, "a PDF is not saved as " + badSlot[0] + " " + badSlot[1]);
                }

                // Make ceramic files: two files in a temp folder, saved and uploaded into 186 and 194, the folder deleted
                var madeDir = PictureService.NewPasteFolder();
                var madePdf = Path.Combine(madeDir, "Ceramic print.pdf"); File.WriteAllText(madePdf, "%PDF-1.4 made");
                var madePng = Path.Combine(madeDir, "Ceramic proof.png"); File.WriteAllBytes(madePng, new byte[] { 0x89, 0x50, 0x4E, 0x47, 1 });
                var slotsBefore = fake.Slots.Count;
                fake.Next = new ProofUploadResult { Ok = true, MediaId = "m-c" };
                var madeAns = Newtonsoft.Json.Linq.JObject.FromObject(PictureActions.SaveMadeAsync(order, new List<MadePicture>
                {
                    new MadePicture("Ceramic", "Production", madePdf), new MadePicture("Ceramic", "Proof", madePng)
                }, "note", fake, pics).GetAwaiter().GetResult());
                var madeRecs = madeAns["pictures"] as Newtonsoft.Json.Linq.JArray;
                Check(madeRecs != null && madeRecs.Count == 2 && (string)madeAns["note"] == "note", "Make ceramic files saves two pictures");
                Check(madeRecs != null && Path.GetFileName((string)madeRecs[0]["FilePath"]) == order + " Ceramic Production (3).pdf"
                      && Path.GetFileName((string)madeRecs[1]["FilePath"]) == order + " Ceramic Proof.png", "made files get the slot's names (numbered only when taken)");
                Check(fake.Slots.Skip(slotsBefore).SequenceEqual(new[] { 186, 194 }), "the print PDF goes to 186, the PNG to 194");
                Check(madeRecs != null && (bool)madeRecs[0]["Uploaded"] && (bool)madeRecs[1]["Uploaded"], "both are marked uploaded");
                Check(!Directory.Exists(madeDir), "the temp folder of the made files is deleted");
                // a refusal keeps it Saved here only, like any picture
                var madeDir2 = PictureService.NewPasteFolder();
                var madeBmp = Path.Combine(madeDir2, "Etching design.bmp"); File.WriteAllBytes(madeBmp, PictureMake.Bmp1(new byte[] { 1, 0, 0, 1 }, 2, 2, 300));
                fake.Next = ProofUploadResult.Fail("format", "DeepCarve does not take this file (422: FILE_NOT_ALLOWED).");
                var bmpAns = Newtonsoft.Json.Linq.JObject.FromObject(PictureActions.SaveMadeAsync(order, new List<MadePicture>
                {
                    new MadePicture("Etching", "Proof", madeBmp)
                }, null, fake, pics).GetAwaiter().GetResult());
                var bmpRec = (bmpAns["pictures"] as Newtonsoft.Json.Linq.JArray)?[0];
                Check(bmpRec != null && Path.GetFileName((string)bmpRec["FilePath"]) == order + " Etching Proof.bmp" && fake.LastSlot == 167
                      && (bool)bmpRec["KeptHereOnly"] && (bool)bmpAns["uploads"][0]["hereOnly"], "a refused etching BMP is Saved here only (slot 167)");
                Check(!Directory.Exists(madeDir2), "the BMP's temp folder is deleted");
                var noneAns = Newtonsoft.Json.Linq.JObject.FromObject(PictureActions.SaveMadeAsync(order, new List<MadePicture>
                {
                    new MadePicture("Ceramic", "Proof", Path.Combine(root, "in", "missing.png"))
                }, null, fake, pics).GetAwaiter().GetResult());
                Check(noneAns["error"] != null, "nothing made: an error, nothing saved");

                // the etching BMP: resolution, black and white, a real 1-bit BMP
                Check(PictureMake.EtchDpi(null, 4, 5) == 300 && PictureMake.EtchDpi(0, 4, 5) == 300, "the etching BMP is 300 dpi by default");
                Check(PictureMake.EtchDpi(50, 4, 5) == 100 && PictureMake.EtchDpi(5000, 4, 5) == 1200, "the resolution is kept between 100 and 1200 dpi");
                Check(PictureMake.EtchDpi(1200, 20, 30) == 266 && PictureMake.EtchDpi(300, 60, 10) == 133, "a very large selection is made at a lower resolution (8000 px)");
                Check(PictureMake.EtchDpiWords(null, 300) == "Black-and-white BMP made at 300 dpi."
                      && PictureMake.EtchDpiWords(5000, 1200).Contains("kept between 100 and 1200 dpi")
                      && PictureMake.EtchDpiWords(300, 66).Contains("resolution was lowered") && !PictureMake.EtchDpiWords(300, 66).Contains("between 100")
                      && PictureMake.EtchDpiWords(null, 200).Contains("resolution was lowered"), "the message says why the resolution used is not the one asked for");
                // the BMP written straight from the grays (two rows of error, a band of rows at a time) has the same dots
                var wideGray = Enumerable.Range(0, 5000 * 900).Select(i => (byte)((i * 31 + i / 5000 * 17) % 256)).ToArray();
                Check(PictureMake.DitherToBmp1(wideGray, 5000, 900, 300).SequenceEqual(PictureMake.Bmp1(PictureMake.Dither(wideGray, 5000, 900), 5000, 900, 300)),
                      "the BMP made a band of rows at a time has the same dots");
                var white = PictureMake.Dither(Enumerable.Repeat((byte)255, 64).ToArray(), 8, 8);
                var black = PictureMake.Dither(new byte[64], 8, 8);
                var mid = PictureMake.Dither(Enumerable.Repeat((byte)128, 40000).ToArray(), 200, 200);
                Check(white.All(v => v == 1) && black.All(v => v == 0), "white stays white, black stays black");
                double share = mid.Count(v => v == 1) / 40000.0;
                Check(share > 0.45 && share < 0.55 && mid.All(v => v == 0 || v == 1), "a middle gray becomes about half white dots");
                var bmpBytes = PictureMake.Bmp1(PictureMake.Dither(Enumerable.Range(0, 37 * 5).Select(i => (byte)(i * 7 % 256)).ToArray(), 37, 5), 37, 5, 300);
                Check(bmpBytes[0] == 'B' && bmpBytes[1] == 'M' && BitConverter.ToInt32(bmpBytes, 2) == bmpBytes.Length && BitConverter.ToInt16(bmpBytes, 28) == 1
                      && bmpBytes.Length == 62 + 8 * 5 && BitConverter.ToInt32(bmpBytes, 38) == 11811, "the BMP header: 1 bit, rows padded to 4 bytes, 300 dpi");
                using (var ms = new MemoryStream(bmpBytes))
                {
                    var frame = System.Windows.Media.Imaging.BitmapDecoder.Create(ms, System.Windows.Media.Imaging.BitmapCreateOptions.None,
                                                                                  System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
                    Check(frame.PixelWidth == 37 && frame.PixelHeight == 5 && frame.Format.BitsPerPixel == 1 && Math.Abs(frame.DpiX - 300) < 1,
                          "Windows reads the BMP as 1-bit, 37 x 5, 300 dpi");
                    var one = PictureMake.Bmp1(new byte[] { 1, 0, 0, 0, 1, 1 }, 3, 2, 300);
                    using (var ms1 = new MemoryStream(one))
                    {
                        var f1 = new System.Windows.Media.Imaging.FormatConvertedBitmap(System.Windows.Media.Imaging.BitmapDecoder.Create(ms1,
                            System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0],
                            System.Windows.Media.PixelFormats.Gray8, null, 0);
                        var g = new byte[6]; f1.CopyPixels(g, 3, 0);
                        Check(g.SequenceEqual(new byte[] { 255, 0, 0, 0, 255, 255 }), "the BMP's pixels are where they were (top row first, white and black)");
                    }
                }

                // pictures saved before round 11 still read (no new fields are needed)
                var oldStore = Path.Combine(root, "oldstore"); Directory.CreateDirectory(oldStore);
                File.WriteAllText(Path.Combine(oldStore, "pictures.json"),
                    "[{\"PictureId\":\"a1\",\"OrderId\":\"" + order + "\",\"Use\":\"Etching\",\"Kind\":\"Proof\",\"SlotId\":167,\"SlotName\":\"Etching\",\"Format\":\"jpg\"," +
                    "\"FilePath\":\"C:\\\\x\\\\" + order + " Etching Proof.jpg\",\"CreatedAt\":\"2026-12-06T10:00:00\",\"Uploaded\":false,\"KeptHereOnly\":true}]");
                var oldPics = new PictureService(oldStore, () => orders, () => local, null, "DeepCarveForCorel.PictureStore.SelfTest." + Guid.NewGuid().ToString("N"));
                var oldOne = oldPics.List(order).FirstOrDefault();
                Check(oldOne != null && oldOne.SlotId == 167 && oldOne.KeptHereOnly && PictureSlots.Find(oldOne.Use, oldOne.Kind)?.SlotId == 167,
                      "a picture saved before reads as before");

                // ---- a pasted picture ----
                const string png1x1 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";
                var pasted = PictureService.FromDataUrl("data:image/png;base64," + png1x1, "image");
                Check(Path.GetFileName(pasted) == "image.png" && File.Exists(pasted), "a pasted picture gets a file with the right extension");
                var pastedSaved = pics.Save(order, "Ceramic", "Original", pasted, sample: false, originalName: "image.png");
                Check(Path.GetFileName(pastedSaved.FilePath) == order + " Ceramic Original.png", "a pasted picture is saved like the others");
                PictureService.ForgetPasted(pasted);
                Check(!File.Exists(pasted), "the pasted picture's waiting copy is deleted once saved");
                PictureService.ForgetPasted(src);
                Check(File.Exists(src), "nothing outside the paste folder is deleted");
                refused = false;
                try { PictureService.FromDataUrl("data:text/plain;base64,aGVsbG8=", "notes"); } catch (InvalidOperationException) { refused = true; }
                Check(refused, "pasted text is not a picture");
            }
            catch (Exception ex) { fails.Add("unexpected: " + ex.GetType().Name + ": " + ex.Message); }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { /* left in %TEMP% */ }
            }
            if (fails.Count > 0) lock (logged) if (logged.Count > 0) fails.Add("the pictures log said: " + string.Join(" | ", logged));
            return fails;
        }

        /// <summary>A DeepCarve client that never goes on the network: it answers uploads with <see cref="Next"/>.</summary>
        private sealed class FakeClient : IDeepCarveClient
        {
            public bool Connected = true;
            public ProofUploadResult Next = new ProofUploadResult { Ok = true };
            public int Calls, NameCalls, LastSlot;
            public string LastOrder, LastName;
            public readonly List<int> Slots = new List<int>();

            public bool IsConnected => Connected;
            public AccountInfo Account => null;
            public string Site => "test";
            public event EventHandler ConnectionChanged { add { } remove { } }
            public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;
            public Task<bool> HeartbeatAsync(CancellationToken ct = default) => Task.FromResult(Connected);
            public Task<bool> SignInAsync(CancellationToken ct = default) => Task.FromResult(false);
            public Task SignOutAsync(CancellationToken ct = default) => Task.CompletedTask;
            public Task<IReadOnlyList<OrderSummary>> SearchOrdersAsync(string query, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<OrderSummary>>(new List<OrderSummary>());
            public Task<OrderSummary> GetOrderAsync(string orderId, CancellationToken ct = default) => Task.FromResult<OrderSummary>(null);
            public Task<IReadOnlyList<OrderSummary>> RefreshOrdersAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<OrderSummary>>(new List<OrderSummary>());
            public Task<ProofUploadResult> UploadOrderDocumentAsync(string orderId, string slotName, string filePath, string uploadName = null, CancellationToken ct = default)
            {
                NameCalls++;
                return Task.FromResult(ProofUploadResult.Fail("error", "not used"));
            }
            public Task<ProofUploadResult> UploadOrderDocumentToSlotAsync(string orderId, int slotId, string slotName, string filePath, string uploadName = null, CancellationToken ct = default)
            {
                Calls++; LastSlot = slotId; LastOrder = orderId; LastName = uploadName; Slots.Add(slotId);
                var r = Next;
                // a fresh copy each time: the service adds to the message
                return Task.FromResult(new ProofUploadResult { Ok = r.Ok, MediaId = r.MediaId, MediaUrl = r.MediaUrl, Reason = r.Reason, Message = r.Message });
            }
            public Task<OrderSummary> RecordProofAsync(ProofRecord proof, CancellationToken ct = default) => Task.FromResult<OrderSummary>(null);
            public Task<IReadOnlyList<PlotRule>> GetPlotRulesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PlotRule>>(new List<PlotRule>());
            public Task<OrderSummary> RecordPlotAsync(PlotRecord plot, CancellationToken ct = default) => Task.FromResult<OrderSummary>(null);
            public Task<OrderNoteResult> AddOrderNoteAsync(string orderId, string text, CancellationToken ct = default) => Task.FromResult(OrderNoteResult.Fail("notSupported", "test"));
        }
    }
}
