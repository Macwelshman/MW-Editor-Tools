# Testing subscribed packs with MW Editor Tools

In version 0.4.312, open **Tools → Local assets** in the Cities II editor.

1. Save edits. Select **Isolate local assets** and **Apply on exit**. You can cancel the scheduled change here before exiting.
2. Close Explorer tabs and apps using either folder or its subfolders. Exit Cities II completely. The Windows helper waits for the game process to end. Give it a moment before launching the game again.
3. Reopen the editor and check for **Local assets isolated**. Test the subscribed packs using a disposable city. Avoid saving an existing city while its assets are missing.
4. Select **Restore local assets**, confirm **Apply on exit**, then exit and reopen Cities II. Check for **Local assets enabled**.

The switch covers all projects in both `ImportedData` and `.packages`, including local package backups. Subscriptions, local mods, playsets, saves and caches stay in place. Check that your playset contains the versions you want to test.

MW reads the active data folder from Cities II. **Tools → Local assets** shows the storage folder beside it. Standard installations use `MW Local Asset Storage`. Custom folders use their own name followed by ` - MW Local Asset Storage`. The originals temporarily live in the `Active` subfolder. Leave them there until restoration finishes. This switch does not create an independent backup.

During restore, MW moves any newly created test folders into a separate dated `Test-…` directory in storage. Recover individual files there if needed. MW never merges existing packages and imports.

## Recovery

If a switch is interrupted, close Cities II and run `MWAssetSwitch.exe` in its original storage folder. Confirm restore. This also works if MW Editor Tools has been disabled. The helper checks folder identities before moving them. If it reports a missing or changed original, leave the folders untouched and inspect `last-result.txt` in storage.
