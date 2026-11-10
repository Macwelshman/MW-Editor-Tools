# Installed game compatibility, 10 November 2026

VERIFIED-STATIC. The installed assemblies all report version 0.0.0.0.
Their module IDs and SHA-256 hashes are below.

| Assembly | MVID | SHA-256 |
| --- | --- | --- |
| Game | 46198354-d4f9-4d23-bf32-7e3c085d8b92 | F076DF4B70AA0F21A80345E03A052CA2273BC6754F41DAB7E63D837837A43745 |
| Unity.Entities | bfb47e8c-9b6e-4acf-8c6d-c80a7bff1c41 | 7E6D9ED7DF5295652FCCDB609D3D092CABB5A3FDB91336702D77381A1D42ED86 |
| Colossal.Core | 4e1271d0-ee7e-4fff-afd8-c460d5ad5c2d | 22D6DF2294BE9CFC262EA7C23C14B5393BA6D95CD3305181E1A2662BD5405E4C |
| Colossal.Collections | 1817618d-5b2d-40eb-9904-1021cd3b6e28 | 22B6E2693E4EB533EC086F3C7F5CCC93B75F071E6BB6132A01574BCF5C5F4460 |
| Unity.Collections | 4951ab81-44ac-480a-9dbc-bef7fda2a8c4 | DD3CEA37EA9D15C34B1C5231DC418E706FFE93F77290432F67BE7CA1DE7DC320 |

Compared the installed assemblies with the October performance build using
Cecil. All 63 recorded methods matched the instruction text and offsets from
IL_0000, and all 598 recorded fields matched declaring type, name, type, and
attributes. The recorded contracts cover inspector removal and list adapters,
targeting raycasts and inspector refresh, native object/area/bulldoze hooks,
prefab refresh, per-instance rendering, and the area allocation queues.
[Recorded method bodies](performance-test-20261028/beta-selected-il.txt)
and [field definitions](performance-test-20261028/beta-fields.json).

In Game.Common.SystemOrder.Initialize, IL_11ae loads PreCulling (27) and
IL_11b0 registers Game.Rendering.AreaBatchSystem in that phase. The installed
AssetIconCreator 1.4.1.0 and bundled Harmony 2.4.2.0 meet the existing identity
and version requirements. The adapter still validates the loaded callback and
patch ownership before attaching. [Environment lifecycle evidence](environment-20261110.md).

VERIFIED-RUNTIME, launcher startup at 18:06:51 and editor load at 18:07:16.
The MW Editor Tools log confirms component and Clear confirmation installation,
list recovery and move/deletion hook attachment, targeting and outline
initialization, frontend mount, and application of the saved Environment preset.
No warning or error entries were recorded during this smoke test. Individual
native edit/Undo and render paths still require interaction-based acceptance.
