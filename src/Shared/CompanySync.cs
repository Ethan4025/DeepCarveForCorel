using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// The company shop-setup sync (owner, 2026-12-12). A shop's organization keeps one shared whole-shop .dcsetup on
// deepcarve.design. When a shop-wide setting is saved, this PC's whole .dcsetup is pushed up and overwrites the company
// copy (last save wins). At sign-in the server's sha256 is compared to what this PC last synced; when they differ the
// user is asked, and on "yes" the company file is downloaded and applied — ShopSetupFile backs up first, so Put back
// undoes it. "Declined" remembers a version the user said no to, so the same version is not asked again (a later company
// change has a new sha256 and asks again). The DeepCarve (company) copy wins when the user agrees.
//
// This engine is pure: it holds the sign-in decision, the applied/declined marks (company-setup-applied.json, next to
// the sign-in folder) and the download-apply, with the network and the settings given in, so the self-tests run on
// %TEMP% copies with no network. The HTTP and the add-on glue live elsewhere and feed their results in here.

namespace DeepCarve.Shared
{
    public static class CompanySync
    {
        public const string AppliedFileName = "company-setup-applied.json";

        /// <summary>What a sign-in compare decided.</summary>
        public enum Decision
        {
            /// <summary>This PC already matches the company copy (or the user declined this exact version): do nothing.</summary>
            InSync,
            /// <summary>The company has no settings file yet: nothing to pull.</summary>
            NoCompanyFile,
            /// <summary>The company copy differs from what this PC last synced: ask the user.</summary>
            AskToSync,
        }

        /// <summary>The applied/declined sha256 marks kept for this PC.</summary>
        public sealed class Marks { public string Applied; public string Declined; }

        /// <summary>What the download-apply did.</summary>
        public sealed class Outcome { public bool Applied; public bool Failed; public string Message; }

        private static string Hex(string s)
        {
            s = (s ?? "").Trim().ToLowerInvariant();
            if (s.Length != 64) return null;
            foreach (var c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return null;
            return s;
        }

        /// <summary>The applied and declined sha256 marks for this PC (empty when none or unreadable).</summary>
        public static Marks Read(string folder)
        {
            try
            {
                var path = Path.Combine(folder ?? "", AppliedFileName);
                if (!File.Exists(path) || new FileInfo(path).Length > 16 * 1024) return new Marks();
                var o = LicenseStore.ReadJson(File.ReadAllText(path, Encoding.UTF8)) as JObject;
                return new Marks
                {
                    Applied = Hex((o?["applied"] as JValue)?.Value as string),
                    Declined = Hex((o?["declined"] as JValue)?.Value as string),
                };
            }
            catch (JsonException) { return new Marks(); }
            catch (IOException) { return new Marks(); }
            catch (UnauthorizedAccessException) { return new Marks(); }
        }

        private static void Save(string folder, Marks m)
        {
            Directory.CreateDirectory(folder);
            var o = new JObject();
            if (m.Applied != null) o["applied"] = m.Applied;
            if (m.Declined != null) o["declined"] = m.Declined;
            LicenseStore.ReplaceFile(Path.Combine(folder, AppliedFileName), o.ToString(Formatting.Indented));
        }

        /// <summary>This PC now matches the company copy (after a pull or a push): a declined mark is moot, so it is cleared.</summary>
        public static void RememberApplied(string folder, string serverSha)
        {
            var sha = Hex(serverSha);
            if (sha == null) return;
            try { Save(folder, new Marks { Applied = sha, Declined = null }); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>The user said "not now" to this exact company version: do not ask again until it changes.</summary>
        public static void RememberDeclined(string folder, string serverSha)
        {
            var sha = Hex(serverSha);
            if (sha == null) return;
            var m = Read(folder);
            m.Declined = sha;
            try { Save(folder, m); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// Carries this PC's marks over from an older folder once (owner, 2026-12-15: the sync is in every build now, so
        /// the marks moved from the license folder Documents\DeepCarve\License to the settings folder every build has). Only
        /// when <paramref name="folder"/> has no marks file yet and <paramref name="oldFolder"/> has readable marks, so an
        /// existing user is not asked "Sync settings?" again for a version already synced or declined. The old file
        /// is left where it is. True when marks were carried over. Never throws.
        /// </summary>
        public static bool AdoptMarks(string folder, string oldFolder)
        {
            try
            {
                if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(oldFolder)) return false;
                if (string.Equals(Path.GetFullPath(folder).TrimEnd('\\', '/'), Path.GetFullPath(oldFolder).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return false;
                if (File.Exists(Path.Combine(folder, AppliedFileName))) return false;
                var old = Read(oldFolder);
                if (old.Applied == null && old.Declined == null) return false;
                Save(folder, old);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (System.Security.SecurityException) { return false; }
        }

        /// <summary>The sha256 this PC last synced to, or null.</summary>
        public static string AppliedSha(string folder) => Read(folder).Applied;

        /// <summary>The sign-in decision given the company file's current sha256 (null = the company has no file yet).</summary>
        public static Decision Decide(string serverSha, string folder)
        {
            var sha = Hex(serverSha);
            if (sha == null) return Decision.NoCompanyFile;
            var m = Read(folder);
            if (string.Equals(sha, m.Applied, StringComparison.Ordinal)) return Decision.InSync;
            if (string.Equals(sha, m.Declined, StringComparison.Ordinal)) return Decision.InSync;  // already said no to this version
            return Decision.AskToSync;
        }

        /// <summary>
        /// Applies a downloaded company .dcsetup: checks its sha256 against <paramref name="expectSha"/> (when given — pass
        /// the version the user was shown, so a company change mid-prompt is refused rather than silently applied), reads it
        /// with ShopSetupFile.Parse, applies it through <paramref name="apply"/> (which backs up first), then remembers the
        /// new mark. The caller runs this on the add-on's UI thread (the settings are UI-thread-owned); never throws.
        /// </summary>
        public static Outcome Apply(byte[] blob, string expectSha, string folder, Func<ShopSetup, ShopSetupFile.Applied> apply)
        {
            var o = new Outcome();
            if (blob == null || blob.Length == 0) return Fail(o, "The company settings file was empty, so nothing changed.");
            if (blob.Length > ShopSetupFile.MaxBytes) return Fail(o, "The company settings file is too big, so it was not used.");
            var want = Hex(expectSha);
            if (want != null && !string.Equals(Hex(SetupSync.Sha256Hex(blob)), want, StringComparison.Ordinal))
                return Fail(o, "The company settings changed just now, so nothing was changed. Sign in again to sync the latest.");
            var text = new UTF8Encoding(false).GetString(blob);
            if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
            var s = ShopSetupFile.Parse(text, out var err);
            if (s == null) return Fail(o, "The company settings file could not be read: " + err);
            if (apply == null) return Fail(o, "The company settings could not be applied.");

            string applyErr = null;
            try { apply(s); }
            catch (Exception ex) { applyErr = (ex.Message ?? "").Trim(); }
            if (applyErr != null) return Fail(o, "The company settings could not be applied: " + applyErr);

            RememberApplied(folder, want ?? Hex(SetupSync.Sha256Hex(blob)));
            o.Applied = true;
            o.Message = "Your settings were synced to your company's.";
            return o;
        }

        private static Outcome Fail(Outcome o, string message) { o.Failed = true; o.Message = message; return o; }
    }
}
