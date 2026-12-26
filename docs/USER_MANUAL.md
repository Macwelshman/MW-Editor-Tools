# MW Editor Tools User Manual

Version **0.4.312** · Cities: Skylines II Asset Editor

## Install or update

Download a published package from the [project releases](https://github.com/Macwelshman/MW-Editor-Tools/releases). Check the release notes for the version you install.

1. Close Cities: Skylines II and back up your existing MWEditorTools mod folder.
2. Run the Windows installer supplied with the release, or copy `MW.EditorTools.dll`, `MW.EditorTools.mjs`, `MW.EditorTools.css` and `0Harmony.dll` from the release ZIP to `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Mods\MWEditorTools`.
3. If you previously installed standalone MW Editor Environment, move its mod folder outside Mods when using the integrated Environment tab. Keep its saved preset settings.
4. Reopen Cities: Skylines II and enter the Asset Editor.

The installer reports the location of its backup. To roll back the mod, close the game and restore the backed-up folder. Asset changes already saved remain in those files.

## Open the window

Click the colored **MW Editor Tools** diamond in the Asset Editor. Drag the window by its header to move it. Use **Options → MW Editor Tools → Tools → Reset window position** if it opens out of view. For asset-specific tools, select an editable asset or mesh in **Object Info**.

| Tab | What it does |
|---|---|
| Replace | Swap supported bound elements, search for replacements and choose elements for viewport placement. |
| Components | Copy component settings, edit localization and number pack priorities. |
| Colors | Edit channel palettes and transfer color settings. |
| Tools | Manage bound placement probabilities, review asset details and isolate local assets. |
| Package | Create or extend packages and check what recipients need. |

Use an editable copy when trying a batch operation. General Undo and Redo are disabled in this build.

## Replace and viewport targeting

### Replace in the viewport

1. Inspect the editable asset you want to change. In the browser, choose the prop or other supported element you want to place **as the replacement**.
2. Under **Tool Mode**, click **Replace**. Hover the existing element in the viewport and check the replacement hint.
3. **Click** to replace one placement. **Shift-click** to replace all compatible placements of the hovered element on that asset. Press **Escape** to exit Replace mode.

![The yellow outline marks the Replace button at the far right of the Tool Mode row.](screenshots/native-tool-modes.png)

Surface replacement needs a unique match between the live surface and its source boundary. The tool blocks the swap when it cannot find that match.

### Replace with a copied element

1. Hover a bound element for a gold outline and click to select it in cyan. The tool reveals its row in **Object Info** when it finds a match.
2. In **Replace**, click **Copy**. Then select the bound element you want to change.
3. Click **Replace with** followed by the copied element's name. A bound prop swap keeps the destination placement and row settings. Check the result before saving.

![The selected tree is ready to copy. Select a different compatible destination to enable the replacement button.](screenshots/replace-selection.png)

### Search for a replacement

1. Select the destination and click **Choose replacement…**. Enter a name or part of a name and click **Search**.
2. Select a result and click **Replace with** followed by its name. To use the item for a new placement, click **Use in viewport**.

![Choose replacement opens the search field beneath the selected destination.](screenshots/replacement-search.png)

## Straight fences with End-to-End

1. Open the **Props** browser and choose a fence piece.
2. Select straight **Line** in the native **Tool Mode** row.
3. Under **Snapping**, turn off **Snap to Distance**, turn on **End-to-End**, then draw the line.

**Snap to Distance** can make a drag that should fit one piece place two. Keep it off while using End-to-End.

End-to-End fits whole pieces along a straight line using the prop geometry. It places them edge-to-edge without stretching or adding a partial piece. The last whole piece can leave unused space at the line end. Ordinary spacing and curved placement use their usual tools. If End-to-End is unavailable, check that a prop is selected in the Props browser and straight Line mode is active.

![Straight Line is active. The yellow outline marks End-to-End, the second button from the left in the Snapping row.](screenshots/end-to-end.png)

## Components

### Copy component settings

1. Select the source asset in **Object Info**. Use the selection checkboxes on the component headers to choose the components you want to copy.
2. Open **Components → Copy & paste**. Use **Copy selected** for the checked components, or **Copy all** for every supported component.

![The checkbox on each native component header selects it for copying. Object Sub Objects is shown expanded in this example.](screenshots/object-info.png)

### Select fields

1. Open **Fields** to choose individual settings when offered. Use **All fields** or **No fields** to start from a known selection, then click **Copy selected**.
2. Select an editable destination. Choose **Add missing**, **Replace present**, or **Replace and add**. Review the destination and paste report before saving.

The report identifies skipped or incompatible settings. **Recover** is specific to the last eligible component paste and can become unavailable after later destination changes.

![Choose settings from Building Terraform Override and Spawnable Building before copying.](screenshots/component-fields.png)

### Localization

Open **Components → Localization**. Copy and paste the asset name and description separately. To add a missing entry, open its entry form, enter the **Language ID** such as `en-US`, enter the text and use the corresponding add button. Confirm that the name and description display as expected before saving.

![Read, copy and edit the localized name and description by language ID.](screenshots/localization.png)

### Pack priorities

1. Open **Components → Pack priorities** and click **Scan workspace**.
2. Use **Find pack assets** and the selection controls to choose the assets to number.
3. Enter **Start priority** and **Increment**, then click **Preview priorities**.
![Scan and filter workspace assets before choosing the numbering start and increment.](screenshots/pack-workspace.png)

### Review the preview

Compare **Current** and **New**. For a start of 100 and increment of 1, the first three rows receive 100, 101 and 102. Click **Apply priorities** once the entire preview is correct. Apply includes rows on other pages and outside the current preview search.

**Restore priorities**, when available, is specific to the last priority change. Save the affected assets after checking the result.

![Compare current and proposed values. The column labeled New priority in this capture reads New in the current build.](screenshots/pack-preview.png)

## Colors

1. Select a mesh with color properties, open **Colors**, and choose a variation group if shown.
2. Click a swatch, adjust its color and opacity, then click **Use color**. Repeat for the channels you want to change.
3. Choose **Replace** to replace variations in the selected group or **Append** to keep the group's existing variations and add the generated combinations.
4. Click **Generate combinations**, review the totals, then click **Apply combinations**.
5. Use **Copy settings** and **Paste settings** to transfer color properties between compatible meshes. Check the selected mesh and group before applying.

**Reload colors** reloads current values from the selected mesh. The supplied color screenshots show the editor and picker from an earlier build. The current build omits the edit-reversal button shown there.

![Review the generated combination count before applying. The edit-reversal button in this capture has since been removed.](screenshots/color-combinations.png)

### Color picker

Use the color wheel or enter **Hue**, **Saturation** and **Brightness** directly. Adjust **Opacity** for the selected swatch and choose **Use color** to keep the draft color.

![The picker for a single channel swatch. This capture also shows the earlier Colors footer.](screenshots/color-picker.png)

## Tools

### Probability and foliage age

Open **Tools → Probability** in the MW Editor Tools window.

- **Selected Element Probability** shows the name and current probability of the selected bound prop or foliage placement. Enter a whole percentage from 0 to 100, or leave the selection's percentage in the field, then click **Copy Probability**. **Paste Probability** applies the copied value to the selected placement. **Paste All of Type** applies it to every bound placement of that exact prefab on the current asset.
- **Set All** applies 100% or the copied percentage to all bound placements in the checked categories, **Foliage** and **Props**.
- **Preserve Age** turns the setting on or off for all eligible foliage on the current asset. Both actions leave the stored ages, probabilities, transforms and other properties unchanged.

**Restore Previous Values** restores the most recent probability change on the asset.

### Asset overview

Open **Tools → Asset overview** for the current asset’s type, plot size, spawnable zone and level, pack, localization, bound element counts and color variation summary. **View colors** opens the Colors tab when offered. For diagnostics that need a network connection, place the asset on a suitable network and read the **Issues** section again.

![Review asset metadata, bound element counts, color variations and diagnostics.](screenshots/asset-overview.png)

## Build and check a package

1. Open **Package** and choose **Create Package** or **Append Package**. Search **Available Prefabs**, select the items you want and click **Add Selected**. Review **Added Prefabs**. Collapsing either list keeps your selection.
2. For a new package, enter a name and choose whether to back up the source assets. When appending, select the existing package. Leave the output filename blank to update it in place, or enter a new name to keep the original. For an in-place update, enable **Save a backup ZIP before appending** and check the backup location.
3. In **Dependency Manager**, choose **Scan dependencies**. Published matches default to **Required external**. Use **Add Package Dependency** to set an override. A package cannot depend on itself.
4. Review the rules below, then choose **Create** or **Append**. If prompted to overwrite, check the destination first.
5. In **Package Overview**, select the result and run **Check for Sharing**. Review archive errors, duplicate IDs and prefab references. Resolve references that rely on local assets and tell recipients which mods and DLC they need.

### Choose dependency rules

- **Embedded** includes the content in the package. Only include content you have permission to distribute.
- **Required external** keeps the dependency separate. Recipients need the supplying package.
- **Optional external** allows recipients to go without the supplying package. Only use this when missing assets are acceptable.

Use **Save profile** to reuse a set of rules. **Load profile** replaces your current rules. Profiles omit prefab selections and scan results. Use **Rescan** to check the current build.

## Test without local assets

A subscribed pack can look complete on your computer because it uses files from your own imports. Use **Tools → Local assets** to check it in a test city. **Avoid saving an existing city while assets are missing.**

1. Choose **Isolate local assets**, then **Apply on exit**. You can still choose **Cancel scheduled change** before quitting.
2. Save your work and close Explorer windows and applications using `ImportedData` or `.packages`. Exit the game completely. The helper moves those folders to the storage location shown in the panel. Saves, mods and subscriptions stay in place.
3. After the switch finishes, reopen the game and test the subscribed pack. Check for missing prefabs or textures.
4. Return to **Tools → Local assets**, choose **Restore local assets** and confirm **Apply on exit**. Exit again and wait for the restore to finish before reopening. Files created during testing stay in a separate test folder.

If the switch was interrupted, use the restore control in the panel. With the game closed, you can also run `MWAssetSwitch.exe` from the displayed storage folder. Restore your originals before uninstalling the mod.

## Workspace saving

Use **Save All** in the workspace footer to save eligible unlocked assets, including hidden workspace entries. Existing files are updated, and new assets use their current names. Open **Details** to review results. Use **Stop** to halt the remaining queue when the control is available. Save a copy first if you need to keep the original assets.

## Options and shortcuts

Open **Options → MW Editor Tools**. Click **Apply changes** to save edits across all three tabs.

### Keyboard Shortcuts

Configure Hide / show UI and the optional browser shortcuts. Backquote toggles the native free-camera screen. Escape returns to the normal editor view.

| Shortcut | Browser category |
|---|---|
| Alt+B | Buildings |
| Alt+D | Props |
| Alt+F | Foliage |
| Alt+A | Areas |
| Alt+E | Effects |
| Alt+S | Surfaces |
| Alt+L | Lights |

Category shortcuts are disabled by default. Turn on **Enable browser shortcuts** before using those defaults, or record your own bindings. **Search Browser** is enabled separately by default. Press **Ctrl+Shift+S** to open the browser, select **All** and focus its search field. Change the binding or turn off **Enable Search Browser shortcut** under **Keyboard Shortcuts → Browser shortcuts**, then click **Apply changes**. If a shortcut fails, check its option and leave any text field, dialog or shortcut recorder before trying again.

![Enable and configure Hide / show UI and the seven browser shortcuts.](screenshots/keyboard-shortcuts.png)

### Tools options

Use **Sticky Browser**, **Confirm deletions** and **Reset window position**. Confirm deletions prompts before supported component removal and list clearing.

![Sticky Browser, deletion confirmation and window position controls.](screenshots/tools-options.png)

### Environment options

Use **Enable environment** to control whether the preset applies. Set editor time, season, precipitation, cloud coverage and snow, then choose **Apply changes**. The preset takes effect on the next editor load.

![The editor lighting and weather preset, with the Enable environment toggle.](screenshots/environment-options.png)
