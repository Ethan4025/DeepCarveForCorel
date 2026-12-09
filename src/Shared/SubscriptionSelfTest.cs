using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// The tools\check-build.ps1 self-test of the subscription check and the shop setup check at sign-in
// (Subscription.cs, SetupSync.cs). A throw-away RSA key is made in memory, test answers are signed with it, and every
// file lives in a folder under %TEMP%. No network call is made and this PC's real settings are never read or written.

namespace DeepCarve.Shared
{
    internal static class SubscriptionTests
    {
        public static List<string> SelfTest()
        {
            var fails = new List<string>();
            void Check(bool ok, string what) { if (!ok) fails.Add(what); }
            var root = Path.Combine(Path.GetTempPath(), "dc-subscription-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                using (var key = new RSACng(2048))
                using (var otherKey = new RSACng(2048))
                using (var smallKey = new RSACng(1024))
                {
                    var pub = key.ExportParameters(false);
                    string n = Convert.ToBase64String(pub.Modulus), e = Convert.ToBase64String(pub.Exponent);
                    var t0 = new DateTime(2026, 12, 6, 15, 0, 0, DateTimeKind.Utc);
                    var now = t0;
                    LicenseStore NewStore(string name) => new LicenseStore(Path.Combine(root, name), () => now, n, e);

                    string Payload(bool active = true, DateTime? issued = null, DateTime? expires = null, int? offline = 14,
                                   string user = "317", string org = "42", JObject setup = null, DateTime? ends = null)
                    {
                        var p = new JObject
                        {
                            ["format"] = 1,
                            ["orgId"] = org,
                            ["userId"] = user,
                            ["subscription"] = new JObject { ["active"] = active, ["ends"] = ends.HasValue ? (JToken)LicenseStore.Stamp(ends.Value) : JValue.CreateNull() },
                            ["issued"] = LicenseStore.Stamp(issued ?? now),
                            ["expires"] = LicenseStore.Stamp(expires ?? (issued ?? now).AddDays(30)),
                            ["setup"] = setup ?? (JToken)JValue.CreateNull(),
                        };
                        if (offline.HasValue) p["offlineDays"] = offline.Value;
                        return p.ToString(Formatting.None);
                    }
                    string Sign(string payload, RSA k = null)
                    {
                        var sig = (k ?? key).SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                        return new JObject { ["payload"] = payload, ["signature"] = Convert.ToBase64String(sig) }.ToString(Formatting.None);
                    }

                    // ---- valid, active -> allowed
                    var s = NewStore("valid");
                    var r = s.Accept(Sign(Payload()), "317", "42");
                    Check(r.Ok && r.Allowed && r.IsNew, "valid active answer accepted: " + r.Why);
                    Check(s.Evaluate(out var why, out _), "valid active answer -> allowed: " + why);
                    var stored = File.ReadAllText(s.FilePath);
                    Check(stored.IndexOf("@", StringComparison.Ordinal) < 0 && stored.IndexOf("token", StringComparison.OrdinalIgnoreCase) < 0,
                          "license file holds no email or token");
                    // the same answer again is not new
                    r = s.Accept(Sign(Payload()), "317", "42");
                    Check(r.Ok && !r.IsNew, "the same answer again is not a new one");
                    // wrapped in the session answer field
                    var wrapped = new JObject { [Subscription.SessionField] = JObject.Parse(Sign(Payload())) }.ToString();
                    Check(NewStore("wrapped").Accept(wrapped, "317", "42").Ok, "answer inside \"addonLicense\" accepted");

                    // ---- bad signature / tampered payload -> refused
                    var bad = NewStore("bad");
                    Check(!bad.Accept(Sign(Payload(), otherKey), "317", "42").Ok, "signature of another key refused");
                    var inactive = Payload(active: false);
                    var tampered = JObject.Parse(Sign(inactive));
                    tampered["payload"] = inactive.Replace("\"active\":false", "\"active\":true");
                    Check(((string)tampered["payload"]).Contains("\"active\":true"), "tampered payload was made");
                    Check(!bad.Accept(tampered.ToString(), "317", "42").Ok, "tampered payload refused");
                    Check(!bad.Accept("{\"payload\":\"x\",\"signature\":\"not base64!\"}", "317", "42").Ok, "broken signature refused");
                    Check(!bad.Accept("not json", "317", "42").Ok, "not JSON refused");
                    Check(!File.Exists(bad.FilePath), "nothing kept after refused answers");
                    // a kept file whose payload was changed afterwards -> locked
                    var edited = JObject.Parse(File.ReadAllText(s.FilePath));
                    edited["payload"] = ((string)edited["payload"]).Replace("\"offlineDays\":14", "\"offlineDays\":365");
                    var editedStore = NewStore("edited");
                    Directory.CreateDirectory(Path.GetDirectoryName(editedStore.FilePath));
                    File.WriteAllText(editedStore.FilePath, edited.ToString());
                    Check(!editedStore.Evaluate(out _, out _), "kept answer edited on disk -> locked");

                    // ---- the built-in key: empty or too short -> refused and locked; a leading zero byte is fine
                    var noKey = new LicenseStore(Path.Combine(root, "nokey"), () => now, "", "");
                    Check(!noKey.Accept(Sign(Payload()), "317", "42").Ok && !noKey.Evaluate(out _, out _), "empty key -> refused and locked");
                    var smallPub = smallKey.ExportParameters(false);
                    var small = new LicenseStore(Path.Combine(root, "smallkey"), () => now,
                                                 Convert.ToBase64String(smallPub.Modulus), Convert.ToBase64String(smallPub.Exponent));
                    Check(!small.Accept(Sign(Payload(), smallKey), "317", "42").Ok && !small.Evaluate(out _, out _), "1024-bit key -> refused and locked");
                    var padded = new byte[pub.Modulus.Length + 1];
                    Array.Copy(pub.Modulus, 0, padded, 1, pub.Modulus.Length);
                    var zero = new LicenseStore(Path.Combine(root, "zerokey"), () => now, Convert.ToBase64String(padded), e);
                    Check(zero.Accept(Sign(Payload()), "317", "42").Ok, "key with a leading zero byte works");

                    // ---- wrong user or organization -> refused
                    var who = NewStore("who");
                    Check(!who.Accept(Sign(Payload()), "318", "42").Ok, "answer for another user refused");
                    Check(!who.Accept(Sign(Payload()), "317", "43").Ok, "answer for another organization refused");
                    Check(!who.Accept(Sign(Payload()), null, null).Ok, "answer with no signed-in user refused");

                    // ---- expired -> refused
                    var exp = NewStore("expired");
                    Check(!exp.Accept(Sign(Payload(issued: now.AddDays(-20), expires: now.AddDays(-1))), "317", "42").Ok, "run-out answer refused");
                    exp.Accept(Sign(Payload(expires: now.AddDays(2), offline: 14)), "317", "42");
                    now = t0.AddDays(3);
                    Check(!exp.Evaluate(out _, out _), "kept answer past its expires -> locked");
                    now = t0;

                    // ---- inactive -> locked (kept, so the lock shows straight away)
                    var ina = NewStore("inactive");
                    r = ina.Accept(Sign(Payload(active: false)), "317", "42");
                    Check(r.Ok && !r.Allowed, "inactive answer kept but not allowed");
                    Check(!ina.Evaluate(out _, out _), "inactive -> locked");
                    var ended = NewStore("ended");
                    ended.Accept(Sign(Payload(ends: now.AddDays(1))), "317", "42");
                    now = t0.AddDays(2);
                    Check(!ended.Evaluate(out _, out _), "subscription past its end date -> locked");
                    now = t0;

                    // ---- offline days
                    var off = NewStore("offline");
                    off.Accept(Sign(Payload(expires: now.AddDays(60), offline: 14)), "317", "42");
                    now = t0.AddDays(13);
                    Check(off.Evaluate(out why, out _), "offline 13 of 14 days -> allowed: " + why);
                    now = t0.AddDays(15);
                    Check(!off.Evaluate(out _, out _), "offline 15 of 14 days -> locked");
                    now = t0;
                    var def = NewStore("default-days");
                    def.Accept(Sign(Payload(expires: now.AddDays(60), offline: null)), "317", "42");
                    now = t0.AddDays(13);
                    Check(def.Evaluate(out _, out var defLic) && defLic.OfflineDays == Subscription.DefaultOfflineDays, "offline days missing -> 14 (allowed at 13)");
                    now = t0.AddDays(15);
                    Check(!def.Evaluate(out _, out _), "offline days missing -> 14 (locked at 15)");
                    // a fresh check starts the offline days again
                    now = t0.AddDays(20);
                    off.Accept(Sign(Payload(expires: now.AddDays(30))), "317", "42");
                    now = t0.AddDays(30);
                    Check(off.Evaluate(out _, out _), "a fresh check starts the offline days again");
                    now = t0;
                    // the unsigned times in license.json cannot stretch the offline days or hide a clock set back
                    var lg = NewStore("edit-lastgood");
                    lg.Accept(Sign(Payload(expires: t0.AddDays(60), offline: 14)), "317", "42");
                    var lgState = JObject.Parse(File.ReadAllText(lg.FilePath));
                    lgState["lastGoodUtc"] = LicenseStore.Stamp(t0.AddDays(20));
                    File.WriteAllText(lg.FilePath, lgState.ToString());
                    now = t0.AddDays(20);
                    Check(!lg.Evaluate(out _, out _), "lastGoodUtc edited to today -> still locked after the offline days");
                    now = t0;
                    var ls = NewStore("edit-lastseen");
                    ls.Accept(Sign(Payload(expires: t0.AddDays(60))), "317", "42");
                    var lsState = JObject.Parse(File.ReadAllText(ls.FilePath));
                    lsState["lastSeenUtc"] = "2001-01-01T00:00:00Z";
                    lsState["lastGoodUtc"] = "2001-01-01T00:00:00Z";
                    File.WriteAllText(ls.FilePath, lsState.ToString());
                    now = t0.AddDays(-1);
                    Check(!ls.Evaluate(out _, out _), "lastSeenUtc edited back: a clock set before the signed issued time -> locked");
                    now = t0;

                    // ---- clock moved back -> refused
                    var clk = NewStore("clock");
                    clk.Accept(Sign(Payload(expires: now.AddDays(60))), "317", "42");
                    now = t0.AddDays(5);
                    Check(clk.Evaluate(out _, out _), "clock: allowed 5 days on");
                    now = t0.AddDays(1);
                    Check(!clk.Evaluate(out _, out _), "clock moved back before the last seen time -> locked");
                    now = t0.AddDays(5).AddMinutes(-3);
                    Check(clk.Evaluate(out _, out _), "a few minutes of clock drift is allowed");
                    // the server's time is right and the PC is behind it
                    now = t0.AddDays(1);
                    Check(!clk.Accept(Sign(Payload(issued: t0.AddDays(5))), "317", "42").Ok, "answer with the clock moved back refused");
                    // the PC clock was ahead (last seen 5 days on) and is right again: a fresh answer proves the time
                    Check(clk.Accept(Sign(Payload(issued: now)), "317", "42").Ok && clk.Evaluate(out _, out _),
                          "fresh answer taken after a clock that was ahead is set right");
                    now = t0;
                    var behind = NewStore("behind");
                    Check(!behind.Accept(Sign(Payload(issued: now.AddDays(2))), "317", "42").Ok, "PC clock far behind the issued time -> refused");
                    // an older answer must not replace a newer one
                    var older = NewStore("older");
                    older.Accept(Sign(Payload(issued: now)), "317", "42");
                    Check(!older.Accept(Sign(Payload(issued: now.AddHours(-2))), "317", "42").Ok, "an older answer than the kept one refused");

                    // ---- the shop setup check (TEMP copies only)
                    var local = Path.Combine(root, "AppData", "Local");
                    var targets = ShopSetupTargets.ForUser(local, Path.Combine(root, "Documents"));
                    var toolsPath = Path.Combine(targets.SettingsFolder, "tools.json");
                    ShopSetupFile.WriteText(toolsPath, new JObject { ["lettering.lot-size"] = 0.5 }.ToString());
                    var setupText = new JObject
                    {
                        ["type"] = ShopSetupFile.TypeName,
                        ["format"] = ShopSetupFile.FormatVersion,
                        ["saved"] = "2026-12-01T12:00:00Z",
                        ["savedWith"] = "self-test",
                        ["settings"] = new JObject { ["lettering.lot-size"] = 0.75 },
                    }.ToString();
                    var setupBytes = Encoding.UTF8.GetBytes(setupText);
                    var sha = SetupSync.Sha256Hex(setupBytes);
                    const string Host = "api.deepcarve.online";
                    var url = "https://" + Host + "/v1/addon/setup/42/3";
                    var syncFolder = Path.Combine(root, "sync");
                    int downloads = 0;
                    Func<string, Task<byte[]>> serve(byte[] bytes) => u => { downloads++; return Task.FromResult(bytes); };
                    ShopSetupFile.Applied ApplyTemp(ShopSetup x) => ShopSetupFile.Apply(x, targets, new DateTime(2026, 12, 6, 16, 0, 0));
                    License Lic(string theSha, string theUrl)
                    {
                        var st = NewStore("setup-" + Guid.NewGuid().ToString("N").Substring(0, 6));
                        var res = st.Accept(Sign(Payload(setup: new JObject { ["version"] = 3, ["sha256"] = theSha, ["url"] = theUrl })), "317", "42");
                        return res.License;
                    }
                    double LotSize() => (double)JObject.Parse(File.ReadAllText(toolsPath))["lettering.lot-size"];

                    // sha mismatch -> refused, nothing changed
                    var o = SetupSync.RunAsync(Lic(new string('a', 64), url), syncFolder, Host, serve(setupBytes), ApplyTemp, () => now).GetAwaiter().GetResult();
                    Check(o.Failed && !o.Applied && downloads == 1, "setup with the wrong sha256 refused");
                    Check(LotSize() == 0.5 && SetupSync.AppliedSha(syncFolder) == null, "refused setup changed nothing");
                    // a changed file -> refused
                    var changed = Encoding.UTF8.GetBytes(setupText.Replace("0.75", "0.95"));
                    o = SetupSync.RunAsync(Lic(sha, url), syncFolder, Host, serve(changed), ApplyTemp, () => now).GetAwaiter().GetResult();
                    Check(o.Failed && LotSize() == 0.5, "changed setup file refused");
                    // not https, or another host -> refused before any download
                    downloads = 0;
                    o = SetupSync.RunAsync(Lic(sha, "http://" + Host + "/v1/x"), syncFolder, Host, serve(setupBytes), ApplyTemp, () => now).GetAwaiter().GetResult();
                    Check(o.Failed && downloads == 0, "plain http setup address refused, no download");
                    o = SetupSync.RunAsync(Lic(sha, "https://example.com/v1/x"), syncFolder, Host, serve(setupBytes), ApplyTemp, () => now).GetAwaiter().GetResult();
                    Check(o.Failed && downloads == 0, "setup address on another host refused, no download");
                    // a download that fails -> plain words, nothing changed
                    o = SetupSync.RunAsync(Lic(sha, url), syncFolder, Host, u => throw new System.Net.Http.HttpRequestException("x"), ApplyTemp, () => now).GetAwaiter().GetResult();
                    Check(o.Failed && o.Message.Contains("could not be downloaded") && LotSize() == 0.5, "failed download told plainly, nothing changed");
                    // match -> applied (TEMP copy), fingerprint kept, user told
                    o = SetupSync.RunAsync(Lic(sha, url), syncFolder, Host, serve(setupBytes), ApplyTemp, () => now).GetAwaiter().GetResult();
                    Check(o.Applied && !o.Failed, "matching setup applied: " + o.Message);
                    Check(LotSize() == 0.75, "matching setup changed the TEMP tools.json");
                    Check(SetupSync.AppliedSha(syncFolder) == sha, "fingerprint of the applied setup kept");
                    Check(o.Message != null && o.Message.StartsWith("Shop setup updated (version 3, ", StringComparison.Ordinal) && o.Message.EndsWith(").", StringComparison.Ordinal),
                          "user told \"Shop setup updated (version 3, <date>).\": " + o.Message);
                    Check(ShopSetupFile.LatestBackup(targets) != null, "a backup was made before the setup was applied");
                    // the same setup again -> nothing downloaded
                    downloads = 0;
                    o = SetupSync.RunAsync(Lic(sha, url), syncFolder, Host, serve(setupBytes), ApplyTemp, () => now).GetAwaiter().GetResult();
                    Check(!o.Applied && !o.Failed && downloads == 0, "setup already applied -> no download");

                    // ---- the whole sign-in step, lock on (TEMP store)
                    var flowStore = NewStore("flow");
                    var flowFolder = Path.Combine(root, "flow-sync");
                    ShopSetupFile.WriteText(toolsPath, new JObject { ["lettering.lot-size"] = 0.5 }.ToString());
                    int fetches = 0; downloads = 0;
                    var signedWithSetup = Sign(Payload(setup: new JObject { ["version"] = 3, ["sha256"] = sha, ["url"] = url }));
                    SetupSync.SignIn Flow(bool on, bool newSignIn) => new SetupSync.SignIn
                    {
                        On = on, UserId = "317", OrgId = "42", NewSignIn = newSignIn,
                        FetchLicense = () => { fetches++; return Task.FromResult(signedWithSetup); },
                        NeedsRefresh = () => flowStore.NeedsRefresh(TimeSpan.FromHours(6)),
                        Download = serve(setupBytes), Apply = ApplyTemp, ApiHost = Host, Folder = flowFolder,
                        Accept = flowStore.Accept, UtcNow = () => now,
                    };
                    var notes = SetupSync.AfterSignInAsync(Flow(true, true)).GetAwaiter().GetResult();
                    Check(fetches == 1 && downloads == 1 && notes.Count == 1 && notes[0].StartsWith("Shop setup updated", StringComparison.Ordinal),
                          "sign-in: answer asked for, setup applied, user told");
                    Check(flowStore.Evaluate(out _, out _), "sign-in: tools allowed afterwards");
                    notes = SetupSync.AfterSignInAsync(Flow(true, false)).GetAwaiter().GetResult();
                    Check(fetches == 1 && notes.Count == 0, "routine re-check soon after: no new call");

                    // a setup that failed is tried again at the next sign-in, even with the same signed answer
                    var retryStore = NewStore("retry");
                    var retryFolder = Path.Combine(root, "retry-sync");
                    ShopSetupFile.WriteText(toolsPath, new JObject { ["lettering.lot-size"] = 0.5 }.ToString());
                    var retry = Flow(true, true);
                    retry.Accept = retryStore.Accept; retry.Folder = retryFolder;
                    retry.Download = u => throw new System.Net.Http.HttpRequestException("x");
                    notes = SetupSync.AfterSignInAsync(retry).GetAwaiter().GetResult();
                    Check(notes.Count == 1 && notes[0].Contains("could not be downloaded") && LotSize() == 0.5, "sign-in: failed setup download told plainly");
                    retry.Download = serve(setupBytes);
                    notes = SetupSync.AfterSignInAsync(retry).GetAwaiter().GetResult();
                    Check(notes.Count == 1 && notes[0].StartsWith("Shop setup updated", StringComparison.Ordinal) && LotSize() == 0.75,
                          "sign-in: failed setup tried again with the same answer");

                    // ---- Enforced = false (the shipped state): always allowed, no call, nothing changed. Only checked while
                    // switched off: with the lock on these would read the real license.json in %LOCALAPPDATA%, which the
                    // self-tests never touch (the lock-on cases above use %TEMP% stores).
                    if (!Subscription.IsEnforced)
                    {
                        Check(Subscription.Allowed(out var offWhy) && offWhy == null, "switched off -> always allowed");
                        var offResult = Subscription.Accept(signedWithSetup, "317", "42");
                        Check(!offResult.Ok && offResult.Allowed && offResult.License == null, "switched off -> Accept does nothing");
                        Check(!Subscription.NeedsRefresh(TimeSpan.Zero) && Subscription.Current == null, "switched off -> nothing asked for, nothing read");
                        fetches = 0; downloads = 0;
                        int accepts = 0;
                        var offFlow = Flow(Subscription.IsOn, true);
                        offFlow.FromSession = null;
                        offFlow.Accept = (a, b, c) => { accepts++; return flowStore.Accept(a, b, c); };
                        notes = SetupSync.AfterSignInAsync(offFlow).GetAwaiter().GetResult();
                        Check(fetches == 0 && downloads == 0 && accepts == 0 && notes.Count == 0, "switched off -> no network call, no setup, nothing kept");
                    }
                    else
                    {
                        // switched on: the build must carry a real key (RSA-2048 at least), or every tool stays locked
                        byte[] builtIn;
                        try { builtIn = LicenseStore.StripLeadingZeros(Convert.FromBase64String(Subscription.PublicKeyModulus)); }
                        catch (FormatException) { builtIn = new byte[0]; }
                        Check(Subscription.HasKey && builtIn.Length >= 256,
                              "the lock is on but the built-in public key is missing or too short: every DeepCarve tool would stay locked");
                    }
                }
            }
            catch (Exception ex) { fails.Add("unexpected " + ex.GetType().Name + ": " + ex.Message); }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { /* left in %TEMP% */ }
            }
            return fails;
        }
    }
}

namespace DeepCarve.Corel.Tools
{
    /// <summary>The tools\check-build.ps1 entry of the subscription self-test (TEMP folders and a throw-away key only).</summary>
    internal static class SubscriptionSelfTest
    {
        internal static List<string> SelfTest() => DeepCarve.Shared.SubscriptionTests.SelfTest();
    }
}
