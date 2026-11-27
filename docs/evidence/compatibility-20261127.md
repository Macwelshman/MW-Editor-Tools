# Cities: Skylines II 1.7.0f1 compatibility

Build 1444.a691 [6383.38193].

VERIFIED-RUNTIME. MW Editor Tools 0.4.286 declined the new Game.dll
identity during initialization. Environment presets, component removal
confirmation, recovery, targeting, and native surface Shift-click were
disabled. The editor and mod frontend loaded.

VERIFIED-STATIC. Game.dll MVID a60b6406-9c42-47a2-b6fe-fc4cb2d36e3d,
SHA-256 6FD4CA93753290725A2D8E7A02EBE8D1C4CB68A18A2A35675BFEEFD306788A23.
Unity.Entities, Colossal.Core, Colossal.Collections, and Unity.Collections
matched the SHA-256 hashes in compatibility-20261120.md.

Compared with the October IL baseline, 55 of 63 selected method bodies
matched exactly. The November changes to area and object apply, bulldozer
validation, and culling remain present. The area allocation job adds
MergeTriangleUploadRanges after allocation. Allocator, release, and private
field contracts still pass. The inspector still exposes the component
removal helper by signature. Environment buffers, overrides, settings
population, and native PreCulling order pass the contract checks.

In Game.Tools.AreaToolSystem.UpdateReplace, the apply path reads the
target at IL_0011 and preview query at IL_0023 and calls GetAllowApply
at IL_0039. It refreshes the hovered area at IL_01e7 and writes the
new target at IL_0205. The native Shift-click adapter checks the
signatures and types it uses before attaching.

The Release build and 252 identity and mixed-dependency checks passed.

VERIFIED-RUNTIME. The locally installed 0.4.287 opened the editor and
mod window with zero mod warnings or errors. The saved environment
preset applied, recovery and component confirmation initialized, and
the native surface hook attached. On an unsaved copy of the L5 house,
Codex Bridge row commands verified GreenBushCity01 to Agave02 and
Low Rectangle to High Square flower bed replacements and Undo. The user confirmed viewport Shift-click passed on 0.4.287. Other
destructive editor interactions remain untested.
