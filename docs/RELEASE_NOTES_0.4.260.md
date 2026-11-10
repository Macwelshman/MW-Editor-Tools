# MW Editor Tools 0.4.260 prerelease

Adds a verified assembly profile for Cities: Skylines II 1.6.4f1. It restores startup for Component Confirmation, List Recovery, Undo hooks, filtered targeting and outlines. Environment continues to use the saved preset. Unknown and mixed assembly builds retain their compatibility guards.

Native testing on unsaved BasketballCourt01 copies confirmed component removal and cancellation, filtered surface selection and copying, and restoring a deleted Object Sub Areas row using the MW Undo button. Fixed viewport matching for unattached surfaces saved with an empty parent-mesh array. The user confirmed surface replacement and its Undo in the asset editor on the updated build. Ctrl+Z did not trigger during this session. The copies were discarded without saving.

See [the compatibility audit](evidence/compatibility-20261110.md) for the assembly checks and startup results. Close the game before updating. The Windows installer and manual ZIP contain the same runtime payload. SHA256SUMS.txt lists the download hashes.
