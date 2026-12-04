using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Game.Prefabs;
using Game.Tools;
using Game.UI.Editor;
using Unity.Collections;
using Unity.Entities;

namespace MW.EditorTools.Modules.Probability
{
    internal sealed class ProbabilityCleanup
    {
        internal sealed class State
        {
            public string asset, status;
            public int revision, foliage, props, replaceFoliage, replaceProps, preserveAge;
            public int[] values;
            public int? copied;
            public bool writable, canRestore;
        }

        private sealed class Change
        {
            public ObjectSubObjectInfo Row;
            public ObjectPrefab Prefab;
            public int Previous, Applied;
        }

        private readonly World world;
        private readonly Dictionary<PrefabBase, Change[]> previous = new Dictionary<PrefabBase, Change[]>();
        private PrefabBase current;
        private int revision;
        private int? copied;
        private string status;
        private static readonly MethodInfo RefreshSections = typeof(InspectorPanelSystem)
            .GetMethod("RefreshSections", BindingFlags.Instance | BindingFlags.NonPublic);

        internal ProbabilityCleanup(World world) { this.world = world; }

        internal State Read(PrefabBase asset, bool ready)
        {
            if (!ReferenceEquals(current, asset))
            {
                current = asset;
                revision++;
                status = null;
            }
            var rows = Source(asset);
            var state = new State { asset = asset?.name, writable = ready && rows != null && !asset.isReadOnly, revision = revision, status = status, copied = copied };
            if (rows == null) return state;
            var types = new Dictionary<ObjectPrefab, int>();
            var supported = rows.Where(row => row != null && Kind(row, types) != 0).ToArray();
            state.preserveAge = supported.Count(row => !row.m_PreserveAge && Kind(row, types) == 1);
            state.values = supported.Select(row => row.m_Probability).Where(value => value >= 0 && value <= 100).Distinct().OrderBy(value => value).ToArray();
            Count(supported, types, 100, out state.foliage, out state.props);
            if (copied.HasValue)
                Count(supported, types, copied.Value, out state.replaceFoliage, out state.replaceProps);
            state.canRestore = state.writable && previous.TryGetValue(asset, out var changes) && CanRestore(rows, changes);
            return state;
        }

        internal void Execute(PrefabBase asset, bool ready, InspectorPanelSystem inspector, string command)
        {
            try
            {
                var parts = command.Split('|');
                var state = Read(asset, ready);
                if (parts.Length < 2 || !int.TryParse(parts[1], out var requestedRevision) || requestedRevision != revision)
                    throw new InvalidOperationException("Select an editable asset and try again.");

                if (parts[0] == "probabilityCopy" && parts.Length == 3)
                {
                    if (!int.TryParse(parts[2], out var value) || state.values?.Contains(value) != true)
                        throw new InvalidOperationException("Choose a probability from the selected asset.");
                    copied = value;
                    revision++;
                    status = $"Copied {value}%.";
                    return;
                }
                if (!state.writable)
                    throw new InvalidOperationException("Select an editable asset and try again.");
                var rows = Source(asset, editableOnly: true);
                if (parts[0] == "probabilityPreserveAge" && parts.Length == 3)
                {
                    var foliageTypes = new Dictionary<ObjectPrefab, int>();
                    var pendingFoliage = rows.Where(row => row != null && !row.m_PreserveAge &&
                        Kind(row, foliageTypes) == 1).ToArray();
                    if (!int.TryParse(parts[2], out var expectedFoliage) || pendingFoliage.Length != expectedFoliage)
                        throw new InvalidOperationException("The eligible foliage count changed. Review it and try again.");
                    if (pendingFoliage.Length == 0) return;
                    if (pendingFoliage.Distinct().Count() != pendingFoliage.Length)
                        throw new InvalidOperationException("The eligible foliage does not have unique source rows.");

                    UpdateAsset(asset, inspector, () =>
                    {
                        foreach (var row in pendingFoliage) row.m_PreserveAge = true;
                    }, () =>
                    {
                        foreach (var row in pendingFoliage) row.m_PreserveAge = false;
                    });
                    revision++;
                    status = $"Enabled Preserve Age on {pendingFoliage.Length} foliage placements.";
                    return;
                }

                if (parts[0] == "probabilityRestore" && parts.Length == 2)
                {
                    if (!state.canRestore)
                        throw new InvalidOperationException("The changed placements no longer match the last probability edit.");
                    var changes = previous[asset];
                    Write(asset, inspector, changes, restore: true);
                    previous.Remove(asset);
                    revision++;
                    status = $"Restored {changes.Length} previous {(changes.Length == 1 ? "value" : "values")}.";
                    return;
                }

                var applyingCopy = parts[0] == "probabilityReplaceAll";
                if ((applyingCopy ? !copied.HasValue : parts[0] != "probabilityApply") || parts.Length != 4 ||
                    !int.TryParse(parts[2], out var mask) || mask < 1 || mask > 3 ||
                    !int.TryParse(parts[3], out var expected))
                    throw new InvalidOperationException("Choose an object type and try again.");

                int applied = applyingCopy ? copied.Value : 100;
                var types = new Dictionary<ObjectPrefab, int>();
                var pending = rows.Where(row => row != null && row.m_Probability != applied && (Kind(row, types) & mask) != 0)
                    .Select(row => new Change { Row = row, Prefab = row.m_Object, Previous = row.m_Probability, Applied = applied }).ToArray();
                if (pending.Length != expected)
                    throw new InvalidOperationException("The matching count changed. Review it and try again.");
                if (pending.Length == 0) return;
                if (pending.Select(change => change.Row).Distinct().Count() != pending.Length)
                    throw new InvalidOperationException("The matching placements do not have unique source rows.");

                Write(asset, inspector, pending, restore: false);
                previous[asset] = pending;
                revision++;
                status = $"Set {pending.Length} {(pending.Length == 1 ? "placement" : "placements")} to {applied}%.";
            }
            catch (Exception error)
            {
                status = error.Message;
                Mod.Log.Warn("Probability cleanup: " + error.Message);
            }
        }

        private ObjectSubObjectInfo[] Source(PrefabBase asset, bool editableOnly = false)
        {
            var registry = world.GetExistingSystemManaged<PrefabSystem>();
            if (asset == null || (editableOnly && asset.isReadOnly) || registry == null || !registry.TryGetEntity(asset, out var entity) ||
                !world.EntityManager.Exists(entity)) return null;
            return asset.GetComponent<ObjectSubObjects>()?.m_SubObjects;
        }

        private void Count(ObjectSubObjectInfo[] rows, Dictionary<ObjectPrefab, int> types, int target, out int foliage, out int props)
        {
            foliage = props = 0;
            foreach (var row in rows)
            {
                if (row.m_Probability == target) continue;
                var kind = Kind(row, types);
                if (kind == 1) foliage++;
                if (kind == 2) props++;
            }
        }

        private int Kind(ObjectSubObjectInfo row, Dictionary<ObjectPrefab, int> types)
        {
            var prefab = row.m_Object;
            if (prefab == null) return 0;
            if (types.TryGetValue(prefab, out var kind)) return kind;
            var registry = world.GetExistingSystemManaged<PrefabSystem>();
            var em = world.EntityManager;
            if (registry.TryGetEntity(prefab, out var entity) && em.Exists(entity) && em.HasComponent<ObjectData>(entity))
            {
                var archetype = em.GetComponentData<ObjectData>(entity).m_Archetype;
                if (archetype.Valid)
                    using (var components = archetype.GetComponentTypes(Allocator.Temp))
                    {
                        var foliage = false;
                        var prop = false;
                        var excluded = false;
                        foreach (var component in components)
                        {
                            var type = component.GetManagedType();
                            foliage |= type == typeof(Game.Objects.Tree) || type == typeof(Game.Objects.Plant);
                            prop |= type == typeof(Game.Objects.Object);
                            excluded |= type == typeof(Game.Buildings.Building) || type == typeof(Game.Buildings.ServiceUpgrade) ||
                                type == typeof(Game.Objects.Marker) || type == typeof(Game.Objects.SpawnLocation) || type == typeof(Game.Routes.TakeoffLocation);
                        }
                        kind = foliage ? 1 : prop && !excluded ? 2 : 0;
                    }
            }
            types[prefab] = kind;
            return kind;
        }

        private static bool CanRestore(ObjectSubObjectInfo[] rows, Change[] changes) =>
            changes.All(change => ReferenceEquals(change.Row.m_Object, change.Prefab) && change.Row.m_Probability == change.Applied &&
                rows.Count(row => ReferenceEquals(row, change.Row)) == 1);

        private void Write(PrefabBase asset, InspectorPanelSystem inspector, Change[] changes, bool restore)
        {
            UpdateAsset(asset, inspector, () =>
            {
                foreach (var change in changes) change.Row.m_Probability = restore ? change.Previous : change.Applied;
            }, () =>
            {
                foreach (var change in changes) change.Row.m_Probability = restore ? change.Applied : change.Previous;
            });
        }

        private void UpdateAsset(PrefabBase asset, InspectorPanelSystem inspector, Action apply, Action rollback)
        {
            var registry = world.GetExistingSystemManaged<PrefabSystem>();
            apply();
            try
            {
                world.GetExistingSystemManaged<EditorErrorPanelSystem>()?.OnPrefabModified();
                registry.UpdatePrefab(asset);
                asset.asset?.MarkDirty();
            }
            catch
            {
                rollback();
                registry.UpdatePrefab(asset);
                throw;
            }
            try { RefreshSections?.Invoke(inspector, null); }
            catch (Exception error) { Mod.Log.Warn("Probability inspector refresh: " + error.Message); }
        }
    }
}
