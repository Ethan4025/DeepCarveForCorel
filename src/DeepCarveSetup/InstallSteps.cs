using System;
using System.Collections.Generic;
using System.IO;

namespace DeepCarve.Setup
{
    /// <summary>
    /// What Install does once the add-on files are ready (from the full setup itself, or the checked download of the small
    /// and the registration setup): the add-on with administrator rights, then the fonts, the shop setup, the DeepCarve
    /// Files shortcuts and the workspace for this Windows user. Moved out of the setup window on 2026-12-11 so the
    /// registration setup's window installs with the very same steps. Shows no window; runs off the window thread.
    /// </summary>
    internal static class InstallSteps
    {
        /// <summary>What to add besides the add-on.</summary>
        internal sealed class Choices
        {
            public bool Workspace = true, Shortcut = true, Fonts;
            /// <summary>The shop setup file to apply, or null.</summary>
            public ShopSetupStep Shop;
        }

        /// <summary>How it went.</summary>
        internal sealed class Result
        {
            public bool Failed, AddonOk, FontsReady, SetupApplied, WorkspaceAdded, ShortcutsAdded;
            /// <summary>Short lines of what is on this PC now, for a finish screen ("DeepCarve add-on: 412 files in ...").</summary>
            public readonly List<string> Installed = new List<string>();
        }

        public static Result Run(string corel, Choices c, Action<string> say)
        {
            var r = new Result();
            bool withWorkspace = c.Workspace, withShortcut = c.Shortcut, withFonts = c.Fonts;
            var shop = c.Shop;
            bool withSetup = shop != null && shop.Ready;
            try
            {
                var parts = Installer.CopyAddonElevated(corel).Split('|');
                var folder = Path.Combine(Installer.AddonsDir(corel), Installer.AddonFolder);
                say("Add-on installed: " + parts[0] + " files in " + folder);
                r.Installed.Add("The DeepCarve add-on for CorelDRAW (" + parts[0] + " files in " + folder + ")");
                if (parts.Length > 1)
                    say("Taken out: " + parts[1] + (parts[1] == "1" ? " file" : " files") + " of an older version that this version no longer uses.");
                r.AddonOk = true;
            }
            catch (Exception ex) { r.Failed = true; say("Not installed. " + ex.Message); }

            if (r.AddonOk)
            {
                var wv = Installer.WebView2Version();
                say(wv != null ? "Microsoft WebView2 runtime: " + wv
                               : "Microsoft WebView2 runtime was not found. The docker stays empty without it: install the \"Evergreen\" runtime from Microsoft, then start CorelDRAW again.");
            }

            // The Geist fonts the proofs use (the proofs fall back to Arial without them): always, with the add-on.
            var withGeist = r.AddonOk && FontInstaller.CountInPayload(FontInstaller.GeistFolder) > 0;

            // Fonts are per user and need no administrator rights: they go on even when the add-on copy failed.
            if (!(r.AddonOk && (withWorkspace || withShortcut || withSetup || withGeist)) && !withFonts) return r;
            if (Installer.OtherAccount(out var signedIn))
            {
                if (!(withWorkspace || withShortcut || withSetup || withFonts))
                {
                    // only the Geist fonts were left to add: a note, not a problem (proofs use Arial until they are added)
                    say("The Geist fonts for the proofs were not added: setup is running as " + Environment.UserName + ", but " + signedIn +
                        " is signed in. Proofs use Arial until they are added; start setup by double-clicking it (not Run as administrator) to add them.");
                    return r;
                }
                r.Failed = true;
                say("");
                say((withSetup ? "The shop setup, workspace, shortcuts and fonts were not added" : "The workspace, shortcuts and fonts were not added") +
                    ": setup is running as " + Environment.UserName + ", but " + signedIn +
                    " is signed in, and they belong to one Windows user." + (r.AddonOk ? " The add-on itself is installed." : "") + " " +
                    "To add them for " + signedIn + ", start setup by double-clicking it (not Run as administrator) and press Install again.");
                return r;
            }
            if (withFonts)
            {
                try
                {
                    var f = FontInstaller.InstallFromPayload(say);
                    say(f + (f.Installed > 0 ? " New fonts are in " + FontInstaller.UserFontsDir() + "." : ""));
                    if (f.Failed > 0) r.Failed = true; else { r.FontsReady = true; r.Installed.Add("The MLC monument fonts, for " + Environment.UserName); }
                }
                catch (Exception ex) { r.Failed = true; say("The MLC fonts were not installed. " + ex.Message); }
            }
            if (withGeist)
            {
                // Geist (SIL Open Font License, OFL.txt in Fonts\Geist of the add-on folder). Not a setup problem
                // when it fails: the proofs use Arial instead.
                try
                {
                    var g = FontInstaller.InstallFromPayload(FontInstaller.GeistFolder, "Geist fonts for the proofs", say);
                    say(g.ToString());
                    if (g.Failed > 0) say("Proofs use Arial until these are added.");
                    else r.Installed.Add("The Geist fonts the proofs use");
                }
                catch (Exception ex) { say("The Geist fonts for the proofs were not installed (proofs use Arial instead). " + ex.Message); }
            }
            if (!r.AddonOk) return r;   // the shop setup, workspace and shortcuts need the add-on files
            if (withSetup)
            {
                // The shop's settings for this Windows user: a dated backup of the settings first, then the merge
                // (values in the file win, settings not in it are kept), the same code as Settings > Load shop setup.
                try
                {
                    var backup = shop.Apply();
                    r.SetupApplied = true;
                    say("Shop setup applied for " + Environment.UserName + " from " + shop.FileName +
                        (shop.SavedText.Length > 0 ? " (saved " + shop.SavedText + ")" : "") + "." +
                        (shop.Summary.Length > 0 ? " " + shop.Summary.TrimEnd('.') + "." : ""));
                    if (shop.AppliedText.Length > 0) say(shop.AppliedText);
                    if (shop.ShopFolderNote.Length > 0) say(shop.ShopFolderNote);
                    if (!string.IsNullOrEmpty(backup))
                        say("Your settings from before are saved in " + backup + ". To go back to them: Settings > Shop > Put back the settings from before.");
                    r.Installed.Add("Your shop's settings from " + shop.FileName);
                }
                catch (Exception ex) { r.Failed = true; say("The shop setup was not applied. " + ex.Message); }
            }
            if (withShortcut)
            {
                try
                {
                    Installer.AddFilesShortcuts(corel);
                    say("DeepCarve Files: shortcuts added to the desktop and the Start menu of " + Environment.UserName + ".");
                    r.ShortcutsAdded = true;
                    r.Installed.Add("DeepCarve Files, with shortcuts on the desktop and in the Start menu");
                }
                catch (Exception ex) { r.Failed = true; say("The DeepCarve Files shortcuts were not added. " + ex.Message); }
            }
            if (!withWorkspace) return r;
            try
            {
                say("");
                say("DeepCarve workspace for the Windows user " + Environment.UserName + ":");
                var text = Installer.MakeWorkspace(corel, out var ok);
                say(text);
                if (!ok) { r.Failed = true; say("The add-on itself is installed; only the workspace was not added."); }
                else { r.WorkspaceAdded = true; r.Installed.Add("The DeepCarve workspace (Window > Workspace > DeepCarve in CorelDRAW)"); }
            }
            catch (Exception ex) { r.Failed = true; say("The workspace was not added. " + ex.Message); }
            return r;
        }
    }
}
