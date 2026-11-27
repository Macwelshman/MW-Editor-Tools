# Installed beta compatibility, 20 November 2026

Cities: Skylines II 1.6.5f1 (1374.96cf), build 6376.36955.

VERIFIED-RUNTIME: 0.4.260 rejected the new Game and Unity.Entities module
IDs during startup. Environment and component removal confirmation logged
errors, List Recovery/Undo and filtered targeting logged warnings, and the
shared UI mounted. The compatibility checks failed closed as designed.

VERIFIED-STATIC: The installed assemblies report version 0.0.0.0.

| Assembly | MVID | SHA-256 |
| --- | --- | --- |
| Game | ecf87db7-8e0a-4360-885b-e78dd9a1e871 | 36DB90408765B14C7CBCBAEF032BDFAC5D0A6D64A5B4274F312A37C2CFF47D8E |
| Unity.Entities | 448ca7c5-2c89-4230-9733-5ec411e01f75 | 357FA76A8638FD91596BA4065E18D0839414CFFEDE60AAE0D701084DB5F7C931 |
| Colossal.Core | 1219256e-74b8-46e2-a180-57dfc62132b3 | 566F5DFDF0F99C670C40E1DB3C303074FA080C49116D26E7134CA084B79F35BA |
| Colossal.Collections | 12137c26-81c5-46c7-b64b-ba0413e55577 | C93C4A85BAD13D81E14573D6744154112105AA40EAC4A43E55159A977DA7E37D |
| Unity.Collections | 3d53097a-6322-4d8f-acf3-df3270f29e6e | F9EE594E6B4635EFB8CE64340DB11F94DFC1FDFA36663AA5AA2573607509EF51 |

Compared [October's selected IL](performance-test-20261028/beta-selected-il.txt)
and [field definitions](performance-test-20261028/beta-fields.json) with the
installed beta. 56 of 63 bodies and 597 of 598 fields matched exactly.

- InspectorPanelSystem.RefreshSections and CollectRequiringComponents differ
  in compiler-generated closure numbering. The component confirmation patch
  resolves RemoveComponent and its requiring-components helper by signature.
- BulldozeToolSystem.GetAllowApply adds a blocking-error check after the
  original-deleted check, with HasBlockingError called at IL_001e. Recovery observes the native return value
  and still waits for matching native completion.
- ApplyAreasSystem.HandleTempEntitiesJob.Execute calls the new Replace path at IL_008b.
  Replace queues Deleted on the original at IL_0016 and calls Create at
  IL_001e. Move capture rejects Replace previews because the original entity
  is no longer the in-place geometry target.
- ApplyObjectsSystem.HandleTempEntitiesJob.Execute copies mesh colour variation
  during update, checks PlaceableZoned in place of the removed m_Signatures
  lookup, and cancels a temp entity under a destroyed owner. The mod does
  not patch this job or access the removed lookup. Recovery continues to
  require settled entities and matching source changes.
- PreCullingSystem.OnUpdate adds FrustumData to the query job at IL_09c2.
  The mod's refresh runs at method entry and does not access that job struct.
- SystemOrder.Initialize registers PreCullingSystem, AreaBatchSystem and
  PlanetarySystem in PreCulling (27) at IL_12c2, IL_12d2 and IL_12f2. The
  ApplyObjectsSystem and ApplyAreasSystem registrations remain in phase 19
  at IL_1562 and IL_157a.

The existing contract assertions passed against the new assembly after
substituting its identity in memory or, for the October audit, running the
private-field and renderer assertions separately from its historical
hash/body comparisons. The Release build succeeded. Profile safety passed
205 assertions and area move safety passed 101. These static checks leave
individual editor interactions, including delete, move and Undo, to native
acceptance on disposable assets.

VERIFIED-RUNTIME: 0.4.261 loaded at 16:22:49. Component-header and
list Clear protection, prefab-list recovery, prop and area move Undo
hooks, and the outline system initialized. The frontend mounted and
the editor applied the saved Environment preset at 16:23:08. The
mod window opened and closed. The log through 16:24:44 contained no
MW Editor Tools warnings or errors. Individual edits and Undo were
not exercised during this smoke test.
