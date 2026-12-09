# Updates

DeepCarve looks for a newer version of itself each time CorelDRAW opens. When there is one, it asks you first, and it installs only after you close CorelDRAW, so your work is never interrupted.

## The note in the DeepCarve window

A little after CorelDRAW opens, DeepCarve checks for a newer version in the background. CorelDRAW does not wait for it.

When a newer version is there, a note shows at the top of the DeepCarve window: **DeepCarve 0.1.x is ready.** The DeepCarve Orders docker also says so once.

- **Update** downloads the new version. The note shows how far the download has come. Windows then asks once for administrator rights (the add-on lives in CorelDRAW's Program Files folder).
- **Later** hides the note. It comes back the next time CorelDRAW opens.
- **What's new** shows what changed in the new version.

The download is checked before anything is installed. If it does not match its check code, it is deleted and nothing is installed.

## Install on close

After **Update**, the note says **DeepCarve 0.1.x will install when you close CorelDRAW. Save your work as usual.**

- Keep working. DeepCarve never closes CorelDRAW and never touches your drawings.
- Save your work and close CorelDRAW when you are ready. The new version installs then, quietly, in a few seconds.
- Open CorelDRAW again to use it. **DeepCarve > About DeepCarve** shows the version.
- **Cancel update** on the note stops it: nothing is installed.

Only the DeepCarve add-on is replaced. Your settings, your shop settings, the workspace, the fonts and your files stay as they are.

If the install does not work, the version you had is put back as it was, and the next time CorelDRAW opens the DeepCarve window says **The last update did not install. The previous version is still in place.**

- If you shut down or sign out of Windows instead of closing CorelDRAW, nothing is installed then: the note comes back the next time CorelDRAW opens, so you can click **Update** again.
- In the rare case that the old version could not be put back either, the note says **The last update did not finish**. Close CorelDRAW and run **DeepCarveSetup.exe** from **Documents\DeepCarve\Updates** again.

## Where to look

- What the installer did, step by step: **Documents\DeepCarve\Updates\update.log**.
- The downloaded installer and a copy of the add-on from before the last update are in the same folder (**Backup**).

## Turning the check off

**Settings > Proofs > About and updates**:

- The DeepCarve version on this PC.
- **Check for updates when CorelDRAW opens**: on at first. Turn it off and DeepCarve no longer looks by itself.
- **Check now** looks right away. The result shows under it: **Up to date.**, **DeepCarve 0.1.x is ready. Use the note in the DeepCarve window to update.**, or **Could not reach the update server.** (no internet, or the server did not answer).

If it says **Updates are not set up on this copy.**, this copy of DeepCarve was built without updates. Ask for a new installer.
