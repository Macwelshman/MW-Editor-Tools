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
            public int revision, foliage, props;
            public bool writable, canRestore;
        }

        private sealed class Change
        {
            public ObjectSubObjectInfo Row;
            public ObjectPrefab Prefab;
            public int Previous;
        }

        private readonly World world;
        private readonly Dictionary<PrefabBase, Change[]> previous = new Dictionary<PrefabBase, Change[]>();
        private PrefabBase current;
        private int revision;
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
            var state = new State { asset = asset?.name, writable = ready && rows != null, revision = revision, status = status };
            if (rows == null) return state;
            Count(rows, out state.foliage, out state.props);
            state.canRestore = state.writable && previous.TryGetValue(asset, out var changes) && CanRestore(rows, changes);
            return state;
        }

        internal void Execute(PrefabBase asset, bool ready, InspectorPanelSystem inspector, string command)
        {
            try
            {
                var parts = command.Split('|');
                var state = Read(asset, ready);
                if (!state.writable || parts.Length < 2 || !int.TryParse(parts[1], out var requestedRevision) || requestedRevision != revision)
                    throw new InvalidOperationException("Select an editable asset and try again.");

                var rows = Source(asset);
                if (parts[0] == "probabilityRestore" && parts.Length == 2)
                {
                    if (!state.canRestore)
                        throw new InvalidOperationException("The changed placements no longer match the last cleanup.");
                    var changes = previous[asset];
                    Write(asset, inspector, changes, restore: true);
                    previous.Remove(asset);
                    status = $"Restored {changes.Length} previous {(changes.Length == 1 ? "value" : "values")}.";
                    return;
                }

                if (parts[0] != "probabilityApply" || parts.Length != 4 ||
                    !int.TryParse(parts[2], out var mask) || mask < 1 || mask > 3 ||
                    !int.TryParse(parts[3], out var expected))
                    throw new InvalidOperationException("Choose an object type and try again.");

                var types = new Dictionary<ObjectPrefab, int>();
                var pending = rows.Where(row => row != null && row.m_Probability != 100 && (Kind(row, types) & mask) != 0)
                    .Select(row => new Change { Row = row, Prefab = row.m_Object, Previous = row.m_Probability }).ToArray();
                if (pending.Length != expected)
                    throw new InvalidOperationException("The matching count changed. Review it and try again.");
                if (pending.Length == 0) return;
                if (pending.Select(change => change.Row).Distinct().Count() != pending.Length)
                    throw new InvalidOperationException("The matching placements do not have unique source rows.");

                Write(asset, inspector, pending, restore: false);
                previous[asset] = pending;
                status = $"Set {pending.Length} to 100%.";
            }
            catch (Exception error)
            {
                status = error.Message;
                Mod.Log.Warn("Probability cleanup: " + error.Message);
            }
        }

        private ObjectSubObjectInfo[] Source(PrefabBase asset)
        {
            var registry = world.GetExistingSystemManaged<PrefabSystem>();
            if (asset == null || asset.isReadOnly || registry == null || !registry.TryGetEntity(asset, out var entity) ||
                !world.EntityManager.Exists(entity)) return null;
            return asset.GetComponent<ObjectSubObjects>()?.m_SubObjects;
        }

        private void Count(ObjectSubObjectInfo[] rows, out int foliage, out int props)
        {
            foliage = props = 0;
            var types = new Dictionary<ObjectPrefab, int>();
            foreach (var row in rows)
            {
                if (row == null || row.m_Probability == 100) continue;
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
            changes.All(change => ReferenceEquals(change.Row.m_Object, change.Prefab) && change.Row.m_Probability == 100 &&
                rows.Count(row => ReferenceEquals(row, change.Row)) == 1);

        private void Write(PrefabBase asset, InspectorPanelSystem inspector, Change[] changes, bool restore)
        {
            var registry = world.GetExistingSystemManaged<PrefabSystem>();
            foreach (var change in changes) change.Row.m_Probability = restore ? change.Previous : 100;
            try
            {
                world.GetExistingSystemManaged<EditorErrorPanelSystem>()?.OnPrefabModified();
                registry.UpdatePrefab(asset);
                asset.asset?.MarkDirty();
            }
            catch
            {
                foreach (var change in changes) change.Row.m_Probability = restore ? 100 : change.Previous;
                registry.UpdatePrefab(asset);
                throw;
            }
            try { RefreshSections?.Invoke(inspector, null); }
            catch (Exception error) { Mod.Log.Warn("Probability inspector refresh: " + error.Message); }
        }
    }
}
