# Environment compatibility, 10 November 2026

VERIFIED-STATIC against installed Game, Version=0.0.0.0, MVID
`46198354-d4f9-4d23-bf32-7e3c085d8b92`, SHA-256
`F076DF4B70AA0F21A80345E03A052CA2273BC6754F41DAB7E63D837837A43745`
and Unity.Entities, Version=0.0.0.0, MVID
`bfb47e8c-9b6e-4acf-8c6d-c80a7bff1c41`, SHA-256
`7E6D9ED7DF5295652FCCDB609D3D092CABB5A3FDB91336702D77381A1D42ED86`.

- Compared to the recorded performance-build IL in
  [environment-api.txt](environment-integration-0.4.256/environment-api.txt).
  The day/time getter and setter bodies on `Game.Simulation.PlanetarySystem`
  and the `Game.Simulation.SnowSystem` Loaded and SnowDepth getter bodies
  match from IL_0000. The climate date, precipitation, cloudiness and
  temperature properties still expose `OverridableProperty<float>`.
- `SnowSystem.InitTextures` allocates two render textures at IL_0001 and
  stores them in `m_SnowHeights` at IL_0007. `get_Read` uses the complement
  of the write index at IL_0000–IL_0008. `OnUpdate` publishes the snow map
  and scale at IL_0053–IL_0073.
- `Game.Common.SystemOrder.Initialize` registers climate and snow for
  EditorSimulation at IL_10b0 and IL_10b8, PlanetarySystem for PreCulling
  at IL_11d0, and PhotoModeRenderSystem for Rendering at IL_12b8.
  `Game.Rendering.PhotoModeRenderSystem.OnUpdate` branches past shutdown
  while a blend is active at IL_0033 and clears Enabled at IL_0060 after
  the blend finishes and photo mode is inactive.
- `Game.GameSystemBase.OnCreate` subscribes to preload and loading-complete
  at IL_0072 and IL_0088. The corresponding dispatchers invoke the virtual
  callbacks at IL_0003.
- Colossal.IO.AssetDatabase MVID `8252b63e-80f0-44b9-9dcb-4c92c11cb8c0`.
  The 134-instruction `AssetDatabase.LoadSettings(string, object, object,
  bool)` body matches the recorded build from IL_0000. The mod still uses
  the existing MWEditorEnvironment settings key and location.

This profile is scoped to Environment. Native editor/photo-mode visual
acceptance remains pending.
