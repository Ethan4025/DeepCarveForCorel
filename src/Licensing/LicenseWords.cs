// The Trial edition only (-p:DeepCarveEdition=Trial): the 30-day trial key and the lockout after it (docs\trial-key.md, docs\Trial-Merge.md).
// Everything under src\Licensing is kept apart from the feature code, so work on main can be merged in without conflicts.

namespace DeepCarve.Licensing
{
    /// <summary>The plain words the trial key, the lock and the restore show. Owner's wording, 2026-12-11.</summary>
    public static class LicenseWords
    {
        public const string Phone = "330 222 8060";
        public const string Email = "support@deepcarve.online";
        /// <summary>Where a subscription is bought and the account lives (the "website" button).</summary>
        public const string Website = "https://deepcarve.online";

        public const string Support = "Call DeepCarve at " + Phone + " or email " + Email + ".";

        /// <summary>The message left in the DeepCarve workspace after the trial (owner, 2026-12-11).</summary>
        public const string Ended =
            "Your 30-day DeepCarve trial has ended. DeepCarve needs an active DeepCarve subscription in order to work. " +
            "Sign in with an active account to continue using our features.";

        public const string NeedsKey =
            "Enter your DeepCarve trial key (setup showed it when DeepCarve was installed), or sign in with an active DeepCarve account.";
        public const string NeedsSignIn =
            "DeepCarve needs an active DeepCarve subscription in order to work. Sign in with an active account to continue using our features.";
        public const string Offline =
            "DeepCarve could not check your trial key for too long. Connect to the internet, then start CorelDRAW again.";
        public const string ClockBack =
            "The PC clock was set back. Set the right date and time in Windows, then start CorelDRAW again.";
        public const string ClockAhead =
            "The PC date and time are wrong (ahead). Set the right date and time in Windows, then start CorelDRAW again.";
        public const string NotAKey = "That is not a DeepCarve trial key. A key looks like DCT-7K3P-9QXM-2HFD.";
        public const string UnknownKey = "That key was not found. Check the key and type it again. " + Support;
        public const string TooMany = "That key is already used on another computer. A trial key works on one computer only. " + Support;
        public const string BadRequest = "DeepCarve could not check the key. " + Support;
        public const string SlowDown = "The DeepCarve license server is busy. Try again in a few minutes.";
        public const string NoInternet = "The DeepCarve license server could not be reached. Check the internet connection, then try again.";
        public const string BadAnswer = "The DeepCarve license server gave an answer DeepCarve can't use. " + Support;
        public const string Activated = "Your DeepCarve trial is on. It ends ";
        public const string RestoreReady =
            "DeepCarve is downloaded. Close CorelDRAW and start it again to finish; your shop settings stay as they were.";
        public const string RestoreNotSignedIn =
            "The DeepCarve license server did not take this sign-in, so DeepCarve stays locked. Sign in again with the account that has the DeepCarve subscription. " + Support;
        public const string RestoreNotFull =
            "The DeepCarve license server offered a download that is not the full DeepCarve, so nothing was put in place. " + Support;
        /// <summary>503 account_unreachable from /api/full/restore (owner, 2026-12-12): DeepCarve stays locked, nothing is removed.</summary>
        public const string RestoreAccountUnreachable = "DeepCarve could not reach deepcarve.online. Try again in a minute.";
        /// <summary>503 no_release from /api/full/restore: no Full build to download right now.</summary>
        public const string RestoreNoRelease = "There is no DeepCarve download ready right now, so nothing was downloaded. Try again in 10 minutes. " + Support;
        /// <summary>429 slow_down from /api/full/restore.</summary>
        public const string RestoreSlowDown = "The DeepCarve license server is busy, so nothing was downloaded. Try again in a few minutes.";
        /// <summary>400 bad_request from /api/full/restore (a bug on our side).</summary>
        public const string RestoreBadRequest = "DeepCarve could not ask for the download, so nothing was downloaded. " + Support;
    }
}
