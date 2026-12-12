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
        /// <summary>Where the trial key is shown (the person's account page).</summary>
        public const string TrialSite = "https://deepcarve.design";

        public const string Support = "Call DeepCarve at " + Phone + " or email " + Email + ".";

        /// <summary>The message left in the DeepCarve workspace after the trial (owner, 2026-12-11).</summary>
        public const string Ended =
            "Your 30-day DeepCarve trial has ended. DeepCarve needs an active DeepCarve subscription in order to work. " +
            "Sign in with an active account to continue using our features.";

        public const string NeedsKey =
            "Enter your DeepCarve trial key (it is on your deepcarve.design account page), or sign in with an active DeepCarve account.";
        public const string NeedsSignIn =
            "DeepCarve needs an active DeepCarve subscription in order to work. Sign in with an active account to continue using our features.";
        public const string Offline =
            "DeepCarve could not check your trial key for too long. Connect to the internet, then start CorelDRAW again.";
        public const string ClockBack =
            "The PC clock was set back. Set the right date and time in Windows, then start CorelDRAW again.";
        public const string ClockAhead =
            "The PC date and time are wrong (ahead). Set the right date and time in Windows, then start CorelDRAW again.";
        public const string NotAKey = "That is not a DeepCarve trial key. A key looks like DCT-7K3P-9QXM-2HFD.";
        public const string UnknownKey = "That key was not found. Check it on your deepcarve.design account page.";
        public const string TooMany = "That key is already used on another computer. A trial key works on one computer only. " + Support;
        public const string BadRequest = "DeepCarve could not check the key. " + Support;
        public const string SlowDown = "deepcarve.design is busy. Try again in a few minutes.";
        public const string NoInternet = "deepcarve.design could not be reached. Check the internet connection, then try again.";
        public const string BadAnswer = "deepcarve.design gave an answer DeepCarve can't use. " + Support;
        public const string Activated = "Your DeepCarve trial is on. It ends ";
        public const string RestoreReady =
            "DeepCarve is downloaded. Close CorelDRAW and start it again to finish; your shop settings stay as they were.";
        public const string RestoreNotSignedIn =
            "deepcarve.design did not take this sign-in, so DeepCarve stays locked. Sign in again with the account that has the DeepCarve subscription. " + Support;
        public const string RestoreNotFull =
            "deepcarve.design offered a download that is not the full DeepCarve, so nothing was put in place. " + Support;
    }
}
