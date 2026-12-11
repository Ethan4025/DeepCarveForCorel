using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DeepCarve.Corel.Updates;
using DeepCarve.Shared;

namespace DeepCarve.Licensing
{
    /// <summary>
    /// "Sign in" from the prompt (owner, 2026-12-11: "at any time the user can also get a deepcarve sign in and we will
    /// install a non 30 day version that will replace these files, and check only the subscription"): the deepcarve.online
    /// sign-in window, then the very steps of the small setup (src\Shared\SetupFlow.cs: the sign-in check, the newest
    /// release from the releases repo with the read-only key, size and SHA-256 against release.json, the add-on files
    /// checked inside it). Only deepcarve.online's active subscribers can sign in, so a confirmed sign-in is enough.
    /// The files are put in place by DeepCarveLicenseHelper.exe once CorelDRAW is closed (they are in use until then).
    /// </summary>
    internal static class RestoreFlow
    {
        public const string Channel = "beta";

        /// <summary>Plain words for the window: what happened. <paramref name="say"/> gets each step.</summary>
        public static async Task<string> RunAsync(Func<CancellationToken, Task<string>> signIn, Action<string> say, CancellationToken cancel)
        {
            var addon = LicenseGate.OwnFolder;
            var download = Path.Combine(LicenseGate.Folder, "download");
            try
            {
                Directory.CreateDirectory(download);
                foreach (var f in Directory.GetFiles(download)) { try { File.Delete(f); } catch { } }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return "The download folder could not be used: " + ex.Message; }

            var flow = new SetupFlow
            {
                SignIn = signIn,
                Http = TrialClient.MakeHttp(),
                // always a Full release: a confirmed sign-in moves a Trial install to the Full edition (Policy\ReleaseNames.cs)
                Source = () => { var key = UpdateKey.Read(); return key == null ? null : new GitHubReleaseSource(key, UpdateVersion.Current(), ReleaseNames.Full); },
                Channel = Channel,
                Folder = download,
                Tell = (step, line) => say?.Invoke(line),
            };
            var r = await flow.RunAsync(cancel).ConfigureAwait(false);
            if (r.Step != SetupStep.SignIn && r.Step != SetupStep.Checking) LicenseGate.SignedInByRestore();   // deepcarve.online confirmed the sign-in
            if (!r.Ok) return r.Message;
            try
            {
                LicenseGate.Helper.Start(addon, "--restore", "\"" + addon + "\" \"" + r.File + "\" " + r.Sha256);
                LicenseGate.Log("license: DeepCarve " + r.Version + " downloaded; it is put in place once CorelDRAW is closed");
            }
            catch (Exception ex) { return "DeepCarve was downloaded but could not be put in place: " + ex.Message + " " + LicenseWords.Support; }
            return LicenseWords.RestoreReady;
        }
    }
}
