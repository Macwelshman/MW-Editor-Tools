using System;
using System.Collections.Generic;
using System.Linq;
using Game.Common;
using Game.Prefabs;
using Game.Notifications;
using Game.SceneFlow;
using Game.Tools;
using Game.UI;
using Game.UI.Editor;
using MW.EditorTools.Modules.ComponentManager.Pack;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace MW.EditorTools.Modules.AssetOverview
{
    internal sealed class AssetOverview
    {
        internal sealed class State
        {
            public string name, type, thumbnail, locale;
            public string zoneType, group, service, leisureType;
            public int? level, xpReward;
            public uint? constructionCost;
            public Pack[] packs = Array.Empty<Pack>();
            public int plotWidth, plotDepth, variationGroups, variations;
            public bool readOnly, localizationAvailable, placed, roadConnected, requiresNetwork;
            public Dictionary<string, int> elements = new Dictionary<string, int>();
            public Translation[] translations = Array.Empty<Translation>();
            public string[] swatches = Array.Empty<string>();
            public Issue[] issues = Array.Empty<Issue>();
        }

        internal sealed class Pack
        {
            public string name, icon;
        }

        internal sealed class Translation
        {
            public string locale, name, description;
        }

        internal sealed class Issue
        {
            public string code, severity, element;
        }

        private readonly World world;
        private PrefabBase lastAsset;
        private Entity lastSelected;
        private float nextRead;
        private State cached;

        internal AssetOverview(World world) { this.world = world; }

        internal void Reset() { lastAsset = null; cached = null; nextRead = 0; }

        internal State Read(PrefabBase asset, InspectorPanelSystem inspector)
        {
            if (asset == null) { Reset(); return null; }
            var selected = world.GetExistingSystemManaged<ToolSystem>()?.selected ?? Entity.Null;
            if (ReferenceEquals(asset, lastAsset) && selected == lastSelected && Time.realtimeSinceStartup < nextRead)
                return cached;

            lastAsset = asset;
            lastSelected = selected;
            nextRead = Time.realtimeSinceStartup + 0.5f;
            var state = new State
            {
                name = asset.name,
                type = asset.GetType().Name,
                readOnly = asset.isReadOnly
            };
            if (asset is BuildingPrefab building)
            {
                state.plotWidth = building.m_LotWidth;
                state.plotDepth = building.m_LotDepth;
            }
            ReadSection(() => ReadClassification(asset, state), "classification");
            ReadSection(() => ReadPacks(asset, state), "asset packs");
            ReadSection(() => state.thumbnail = ImageSystem.GetThumbnail(asset), "thumbnail");
            ReadSection(() => ReadLocalization(asset, inspector, state), "localization");
            ReadSection(() => ReadElements(asset, state), "bound elements");
            ReadSection(() => ReadColours(asset, state), "colours");
            ReadSection(() => ReadNetworkRequirement(asset, state), "network requirement");
            ReadSection(() => ReadIssues(asset, selected, state), "issues");
            return cached = state;
        }

        private static void ReadClassification(PrefabBase asset, State state)
        {
            if (asset is BuildingPrefab && asset.TryGet<SpawnableBuilding>(out var spawnable))
            {
                state.zoneType = DisplayName(spawnable.m_ZoneType, "Assets");
                state.level = spawnable.m_Level;
            }
            if (asset.TryGet<PlaceableObject>(out var placeable))
            {
                state.constructionCost = placeable.m_ConstructionCost;
                state.xpReward = placeable.m_XPReward;
            }
            if (asset.TryGet<UIObject>(out var ui))
                state.group = ui.m_Group?.name;
            if (asset.TryGet<ServiceObject>(out var service))
                state.service = DisplayName(service.m_Service, "Services");
            if (asset.TryGet<LeisureProvider>(out var leisure))
                state.leisureType = leisure.m_LeisureType.ToString();
        }

        private static void ReadPacks(PrefabBase asset, State state)
        {
            if (!asset.TryGet<AssetPackItem>(out var membership) || membership.m_Packs == null) return;
            state.packs = membership.m_Packs.Where(pack => pack != null).Distinct()
                .Select(pack => new Pack { name = DisplayName(pack, "Assets"), icon = ImageSystem.GetIcon(pack) })
                .ToArray();
        }

        private static string DisplayName(PrefabBase prefab, string catalog)
        {
            if (prefab == null) return null;
            var dictionary = GameManager.instance?.localizationManager?.activeDictionary;
            return dictionary != null && dictionary.TryGetValue($"{catalog}.NAME[{prefab.name}]", out var value) &&
                !string.IsNullOrWhiteSpace(value) ? value : prefab.name;
        }

        private readonly HashSet<string> failed = new HashSet<string>();

        private void ReadSection(Action read, string section)
        {
            try { read(); failed.Remove(section); }
            catch (Exception error)
            {
                if (failed.Add(section)) Mod.Log.Warn("Asset overview " + section + ": " + error.Message);
            }
        }

        private static void ReadLocalization(PrefabBase asset, InspectorPanelSystem inspector, State state)
        {
            var fields = LocalizationTransfer.Fields(inspector, asset, false);
            var names = fields[0].ValidEntries().ToArray();
            var descriptions = fields[1].ValidEntries().ToArray();
            state.locale = GameManager.instance.localizationManager.activeLocaleId;
            state.translations = names.Select(entry => entry.localeId).Concat(descriptions.Select(entry => entry.localeId))
                .Where(locale => !string.IsNullOrEmpty(locale)).Distinct().OrderBy(locale => locale, StringComparer.Ordinal)
                .Select(locale => new Translation
                {
                    locale = locale,
                    name = names.FirstOrDefault(entry => entry.localeId == locale).text,
                    description = descriptions.FirstOrDefault(entry => entry.localeId == locale).text
                }).ToArray();
            state.localizationAvailable = true;
        }

        private void ReadElements(PrefabBase asset, State state)
        {
            var kinds = new Dictionary<ObjectPrefab, string>();
            foreach (var component in asset.components)
                switch (component)
                {
                    case ObjectSubObjects objects when objects.m_SubObjects != null:
                        foreach (var row in objects.m_SubObjects)
                        {
                            if (row?.m_Object == null) continue;
                            if (!kinds.TryGetValue(row.m_Object, out var kind))
                                kinds[row.m_Object] = kind = ObjectKind(row.m_Object);
                            Add(state, kind);
                        }
                        break;
                    case ObjectSubAreas areas when areas.m_SubAreas != null:
                        foreach (var row in areas.m_SubAreas)
                        {
                            var prefab = row?.m_AreaPrefab;
                            if (prefab != null) Add(state, prefab is SurfacePrefab ? "Surfaces" : "Areas");
                        }
                        break;
                    case ObjectSubNets networks when networks.m_SubNets != null:
                        foreach (var row in networks.m_SubNets)
                            if (row.m_NetPrefab != null) Add(state, "Networks");
                        break;
                    case ObjectSubLanes lanes when lanes.m_SubLanes != null:
                        foreach (var row in lanes.m_SubLanes)
                            if (row.m_LanePrefab != null) Add(state, "Lanes");
                        break;
                    case EffectSource effects when effects.m_Effects != null:
                        foreach (var row in effects.m_Effects)
                            if (row.m_Effect != null) Add(state, "Effects");
                        break;
                }
        }

        private static void Add(State state, string kind)
        {
            state.elements.TryGetValue(kind, out var count);
            state.elements[kind] = count + 1;
        }

        private string ObjectKind(ObjectPrefab prefab)
        {
            var registry = world.GetExistingSystemManaged<PrefabSystem>();
            var em = world.EntityManager;
            if (registry == null || !registry.TryGetEntity(prefab, out var entity) || !em.Exists(entity) || !em.HasComponent<ObjectData>(entity))
                return "Other objects";
            var archetype = em.GetComponentData<ObjectData>(entity).m_Archetype;
            if (!archetype.Valid) return "Other objects";
            using (var components = archetype.GetComponentTypes(Allocator.Temp))
            {
                var types = components.Select(type => type.GetManagedType()).ToArray();
                if (types.Contains(typeof(Game.Objects.Tree)) || types.Contains(typeof(Game.Objects.Plant))) return "Foliage";
                if (types.Contains(typeof(Game.Objects.Marker)) || types.Contains(typeof(Game.Objects.SpawnLocation)) ||
                    types.Contains(typeof(Game.Routes.TakeoffLocation))) return "Markers";
                return prefab is BuildingPrefab ? "Buildings" : types.Contains(typeof(Game.Objects.Object)) ? "Props" : "Other objects";
            }
        }

        private static void ReadColours(PrefabBase asset, State state)
        {
            var targets = new HashSet<PrefabBase> { asset };
            var meshes = (asset as ObjectGeometryPrefab)?.m_Meshes;
            if (meshes != null)
                foreach (var mesh in meshes)
                    if (mesh?.m_Mesh != null) targets.Add(mesh.m_Mesh);

            var swatches = new List<string>();
            foreach (var target in targets)
            {
                var colours = target.GetComponent<ColorProperties>();
                if (colours == null) continue;
                state.variationGroups += colours.m_VariationGroups?.Count ?? 0;
                if (colours.m_ColorVariations == null) continue;
                state.variations += colours.m_ColorVariations.Count;
                foreach (var variation in colours.m_ColorVariations)
                {
                    if (variation.m_Colors == null) continue;
                    foreach (var colour in variation.m_Colors)
                    {
                        var hex = "#" + ColorUtility.ToHtmlStringRGBA(colour);
                        if (!swatches.Contains(hex)) swatches.Add(hex);
                        if (swatches.Count == 6) break;
                    }
                    if (swatches.Count == 6) break;
                }
            }
            state.swatches = swatches.ToArray();
        }

        private void ReadNetworkRequirement(PrefabBase asset, State state)
        {
            if (!(asset is BuildingPrefab building)) return;
            if (building.m_AccessType == BuildingAccessType.OnRoad || building.m_AccessType == BuildingAccessType.OnRoadArea)
            {
                state.requiresNetwork = true;
                return;
            }

            var registry = world.GetExistingSystemManaged<PrefabSystem>();
            var em = world.EntityManager;
            if (registry == null || !registry.TryGetEntity(asset, out var entity) || !em.Exists(entity) ||
                !em.HasComponent<BuildingData>(entity)) return;
            var flags = em.GetComponentData<BuildingData>(entity).m_Flags;
            state.requiresNetwork = (flags & BuildingFlags.RequireRoad) != 0 && (flags & BuildingFlags.NoRoadConnection) == 0;
        }

        private void ReadIssues(PrefabBase asset, Entity selected, State state)
        {
            var em = world.EntityManager;
            var registry = world.GetExistingSystemManaged<PrefabSystem>();
            if (registry == null || !registry.TryGetEntity(asset, out var source) || !em.Exists(selected) ||
                !em.HasComponent<PrefabRef>(selected) || em.HasComponent<Temp>(selected) || em.HasComponent<Deleted>(selected) ||
                em.GetComponentData<PrefabRef>(selected).m_Prefab != source) return;

            state.placed = true;
            if (em.HasComponent<Game.Buildings.Building>(selected))
            {
                var road = em.GetComponentData<Game.Buildings.Building>(selected).m_RoadEdge;
                state.roadConnected = em.Exists(road) && em.HasComponent<Game.Net.Road>(road) &&
                    !em.HasComponent<Deleted>(road) && !em.HasComponent<Temp>(road);
            }
            var issues = new List<Issue>();
            var traffic = new Dictionary<Entity, string>();
            using (var query = em.CreateEntityQuery(ComponentType.ReadOnly<TrafficConfigurationData>()))
            using (var configs = query.ToComponentDataArray<TrafficConfigurationData>(Allocator.Temp))
                foreach (var config in configs)
                {
                    Register(config.m_RoadConnectionNotification, "NoRoadAccess");
                    Register(config.m_TrackConnectionNotification, "NoTrackAccess");
                    Register(config.m_CarConnectionNotification, "NoCarAccess");
                    Register(config.m_ShipConnectionNotification, "NoPortAccess");
                    Register(config.m_TrainConnectionNotification, "NoTrainAccess");
                    Register(config.m_PedestrianConnectionNotification, "NoPedestrianAccess");
                    Register(config.m_BicycleConnectionNotification, "NoBicycleAccess");
                }

            void Register(Entity iconPrefab, string code)
            {
                if (iconPrefab != Entity.Null && !traffic.ContainsKey(iconPrefab))
                    traffic.Add(iconPrefab, code);
            }

            ReadTarget(selected, null);
            using (var query = em.CreateEntityQuery(ComponentType.ReadOnly<Owner>(), ComponentType.ReadOnly<IconElement>(),
                ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>()))
            using (var candidates = query.ToEntityArray(Allocator.Temp))
                foreach (var target in candidates)
                {
                    if (em.GetComponentData<Owner>(target).m_Owner != selected) continue;
                    var element = em.HasComponent<PrefabRef>(target)
                        ? registry.GetPrefabName(em.GetComponentData<PrefabRef>(target).m_Prefab) : null;
                    ReadTarget(target, element);
                }
            state.issues = issues.ToArray();

            void ReadTarget(Entity target, string element)
            {
                if (!em.HasBuffer<IconElement>(target)) return;
                foreach (var entry in em.GetBuffer<IconElement>(target, true))
                {
                    var icon = entry.m_Icon;
                    if (!em.Exists(icon) || em.HasComponent<Deleted>(icon) || !em.HasComponent<Icon>(icon) ||
                        !em.HasComponent<PrefabRef>(icon)) continue;
                    var prefab = em.GetComponentData<PrefabRef>(icon).m_Prefab;
                    if (!em.Exists(prefab)) continue;
                    string code;
                    if (em.HasComponent<ToolErrorData>(prefab))
                    {
                        var error = em.GetComponentData<ToolErrorData>(prefab).m_Error;
                        if (error == ErrorType.None || error == ErrorType.Count) continue;
                        code = error.ToString();
                    }
                    else if (!traffic.TryGetValue(prefab, out code)) continue;

                    var severity = em.GetComponentData<Icon>(icon).m_Priority.ToString();
                    if (!issues.Any(issue => issue.code == code && issue.element == element && issue.severity == severity))
                        issues.Add(new Issue { code = code, severity = severity, element = element });
                }
            }
        }
    }
}
