# MW Editor Tools

Tools for the **Cities: Skylines II Asset Editor**. This checkout is **0.4.312**. Published packages and their compatibility notes are available from the [project releases](https://github.com/Macwelshman/MW-Editor-Tools/releases).

**[User manual](docs/USER_MANUAL.md)** · **[PDF manual](output/pdf/MW-Editor-Tools-User-Manual-0.4.312.pdf)**

Close Cities: Skylines II before installing a package. The Windows installer backs up the existing mod folder and verifies the installed files. The manual includes ZIP installation and rollback instructions.

## What’s in this build

- **[Package](docs/USER_MANUAL.md#build-and-check-a-package)** creates packages or appends prefabs to an existing one. Scan dependencies, save reusable rules and check for local references before sharing.
- **[Tools → Local assets](docs/USER_MANUAL.md#test-without-local-assets)** lets you test subscribed packs without your local imports and packages. Isolation and restoration take effect after you exit the game. Use a test city.
- **End-to-End snapping** fits whole fence pieces along straight Line Tool placements from the Props browser. Turn off **Snap to Distance** before enabling **End-to-End** so a drag sized for one piece places one.
- **Probability** can set bound foliage or prop placement probability on the selected asset. **Preserve Age on All Foliage** enables the age-preservation setting for eligible foliage in that asset.
- **Replace** swaps eligible bound elements. Choose a replacement in the browser and activate **Replace** under **Tool Mode**. Click for one placement or Shift-click for all compatible matches on the current asset. [Replace instructions and screenshots](docs/USER_MANUAL.md#replace-and-viewport-targeting)
- **Components** offers field-selective copy and paste, localization and Pack priorities. Preview proposed priority values in the **New** column before applying them.
- **Colors** edits palettes, generates variation combinations and transfers color settings.
- **Tools** includes Probability and Asset overview. The workspace **Save All** control saves eligible unlocked assets and reports the results.
- **Options** includes Keyboard Shortcuts, Tools and Environment. The Environment preset controls editor time, weather and snow on the next editor load.

General Undo and Redo are disabled and their controls have been removed from the interface. Replace supports eligible bound elements. Surface swaps require a unique match between the live boundary and its source row. Component deletion confirmation and tool-specific restore controls are separate.

## Open and configure

In the Asset Editor, click the colored **MW Editor Tools** diamond. The window has **Replace**, **Components**, **Colors**, **Tools** and **Package** tabs. Drag the header to move it. Select an editable asset or mesh in **Object Info** for asset-specific commands.

Set keyboard bindings in **Options → MW Editor Tools → Keyboard Shortcuts** and choose **Apply changes**. Browser shortcuts are disabled by default.

| Shortcut | Browser category |
|---|---|
| Alt+B | Buildings |
| Alt+D | Props |
| Alt+F | Foliage |
| Alt+A | Areas |
| Alt+E | Effects |
| Alt+S | Surfaces |
| Alt+L | Lights |

Backquote toggles the editor’s free-camera UI. Escape returns to the normal editor view.

## Build and checks

Use the .NET SDK with .NET Framework 4.8 targeting support, Node.js/npm and an installed copy of Cities: Skylines II.

```powershell
dotnet build MW.EditorTools.csproj -c Release
cd UI
npm ci --ignore-scripts --no-audit --no-fund
npm run build
```

The default game path is `C:\Program Files (x86)\Steam\steamapps\common\Cities Skylines II`. Override it with `-p:GamePath="your installation path"`. Local game assemblies are referenced for compilation. Use disposable copies for native checks through Codex Bridge. Run managed checks with `dotnet run --project tests/<project> -c Release`.

Rebuild the PDF from the Markdown manual with `python tools/build_manual_pdf.py`. It uses ReportLab and pypdf. Review the bundled [third-party notices](THIRD_PARTY_NOTICES.md) for included dependencies.

MW Editor Tools is an independent community tool. Cities: Skylines II and its associated names and trademarks belong to their respective owners.
