using System;
using System.Collections.Generic;
using System.Linq;
using Game.Prefabs;
using Game.Tools;
using MW.EditorTools.History;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace MW.EditorTools.Modules.PropReplacer
{
    public sealed partial class PropReplacerSystem
    {
        private sealed class FoliagePlacement
        {
            internal Entity Owner;
            internal PrefabBase Prefab, OriginalPrefab;
            internal int Index;
            internal Game.Objects.Transform Pose;
            internal bool ExpectMesh, ExpectBounds, GroundAligned, OriginalMesh, OriginalBounds;
        }

        private List<FoliagePlacement> foliagePlan;
        private int foliageCheckFrame, foliageStable;
        private readonly HashSet<PrefabBase> unverifiedFoliageAssets = new HashSet<PrefabBase>();
        private bool foliageRollingBack;
        private bool FoliageFailedFor(PrefabBase asset) => asset != null && unverifiedFoliageAssets.Contains(asset);
        private Row foliageRow;
        private PrefabSnapshot foliageBefore, foliageAfter;
        internal bool FoliageReplacementPending => foliagePlan != null;

        private static bool IsFoliageArchetype(EntityArchetype archetype)
        {
            if (!archetype.Valid) return false;
            using (var types = archetype.GetComponentTypes(Allocator.Temp))
                return types.Any(type => type.GetManagedType() == typeof(Game.Objects.Plant) ||
                    type.GetManagedType() == typeof(Game.Objects.Tree));
        }

        private List<FoliagePlacement> PlanFoliageReplacement(Row row, bool batch, PrefabBase original,
            PrefabBase destination = null, int[] onlyIndices = null)
        {
            var plan = new List<FoliagePlacement>();
            if (!(row.Value is ObjectSubObjectInfo)) return plan;
            destination = destination ?? clipboard.Replacement;
            var em = World.EntityManager;
            var registry = World.GetExistingSystemManaged<PrefabSystem>();
            if (!registry.TryGetEntity(original, out var from) || !registry.TryGetEntity(destination, out var to) ||
                !em.HasComponent<ObjectData>(from) || !em.HasComponent<ObjectData>(to)) return plan;
            bool fromFoliage = IsFoliageArchetype(em.GetComponentData<ObjectData>(from).m_Archetype);
            bool toFoliage = IsFoliageArchetype(em.GetComponentData<ObjectData>(to).m_Archetype);
            if (!fromFoliage && !toFoliage) return plan;

            var rows = ((ObjectSubObjects)row.Owner).m_SubObjects;
            var changed = new HashSet<int>(onlyIndices ?? Enumerable.Range(0, rows.Length)
                .Where(i => ReferenceEquals(rows[i]?.m_Object, original) && (batch || i == row.Index)));
            using (var query = em.CreateEntityQuery(ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<Game.Objects.SubObject>()))
            using (var owners = query.ToEntityArray(Allocator.Temp))
            foreach (var owner in owners)
            {
                if (em.HasComponent<Game.Common.Deleted>(owner) || em.HasComponent<Temp>(owner) ||
                    !ReferenceEquals(registry.GetPrefab<PrefabBase>(em.GetComponentData<PrefabRef>(owner)), row.Root)) continue;
                if (!FoliageSettled(owner) || !em.HasComponent<Game.Objects.Transform>(owner))
                    throw new InvalidOperationException("Wait for the foliage owner to finish updating.");

                var indices = new HashSet<int>();
                var ownerPrefab = em.GetComponentData<PrefabRef>(owner).m_Prefab;
                SubObject[] compiled = null;
                if (em.HasBuffer<SubObject>(ownerPrefab))
                {
                    using (var values = em.GetBuffer<SubObject>(ownerPrefab, true).ToNativeArray(Allocator.Temp))
                        compiled = values.ToArray();
                }
                var originalGround = ViewportPropSource.GroundSources(rows, original, compiled, from);
                var destinationGround = ViewportPropSource.GroundSources(rows, destination, compiled, to);
                using (var children = em.GetBuffer<Game.Objects.SubObject>(owner, true).ToNativeArray(Allocator.Temp))
                foreach (var child in children)
                {
                    var id = child.m_SubObject;
                    if (!em.Exists(id) || !em.HasComponent<PrefabRef>(id)) continue;
                    var prefabId = em.GetComponentData<PrefabRef>(id).m_Prefab;
                    if (prefabId != from && (!toFoliage || prefabId != to)) continue;
                    if (!FoliageSettled(id) || !em.HasComponent<LocalTransformCache>(id) ||
                        !em.HasComponent<Game.Objects.Transform>(id) || !em.HasComponent<Game.Common.Owner>(id) ||
                        em.GetComponentData<Game.Common.Owner>(id).m_Owner != owner || OwnerLinks(owner, id) != 1)
                        throw new InvalidOperationException("A foliage placement is still updating or has ambiguous ownership.");

                    var prefab = prefabId == from ? original : destination;
                    int index = ResolveViewportObjectIndex(row.Root, prefab, id, owner);
                    bool replaced = prefabId == from && changed.Contains(index);
                    if (!replaced && prefabId == from && !fromFoliage) continue;
                    if (!indices.Add(index)) throw new InvalidOperationException("Foliage placement matches more than one live object.");
                    var pose = em.GetComponentData<Game.Objects.Transform>(id);
                    var local = em.GetComponentData<LocalTransformCache>(id);
                    var ground = prefabId == from ? originalGround : destinationGround;
                    bool mesh = em.HasBuffer<Game.Rendering.MeshBatch>(id) &&
                        em.GetBuffer<Game.Rendering.MeshBatch>(id, true).Length > 0;
                    bool bounds = em.HasComponent<Game.Rendering.CullingInfo>(id) &&
                        em.GetComponentData<Game.Rendering.CullingInfo>(id).m_Radius > 0;
                    if (!math.all(math.isfinite(pose.m_Position)) || !math.all(math.isfinite(pose.m_Rotation.value)))
                        throw new InvalidOperationException("Foliage placement has an invalid transform.");
                    plan.Add(new FoliagePlacement
                    {
                        Owner = owner, Prefab = replaced ? destination : prefab, OriginalPrefab = prefab, Index = index, Pose = pose,
                        GroundAligned = ground != null && ground[index] && local.m_PrefabSubIndex == index &&
                            local.m_ParentMesh == -1 && local.m_Position.y == 0,
                        ExpectMesh = (!replaced || toFoliage) && mesh, OriginalMesh = mesh,
                        ExpectBounds = (!replaced || toFoliage) && bounds, OriginalBounds = bounds
                    });
                    if (plan.Count > 1024) throw new NotSupportedException("Foliage verification exceeds its placement budget.");
                }
            }
            return plan;
        }

        private bool FoliageSettled(Entity id)
        {
            var em = World.EntityManager;
            return em.Exists(id) && !em.HasComponent<Temp>(id) && !em.HasComponent<Game.Common.Created>(id) &&
                !em.HasComponent<Game.Common.Updated>(id) && !em.HasComponent<Game.Common.Deleted>(id);
        }

        private void WatchNativeFoliage(List<FoliagePlacement> plan, Row row, PrefabSnapshot before)
        {
            if (plan.Count == 0) return;
            foliagePlan = plan;
            foliageRow = row;
            foliageBefore = before;
            foliageAfter = PrefabSnapshot.Take(row.ListField.GetValue(row.Owner));
            foliageCheckFrame = UnityEngine.Time.frameCount;
            foliageStable = 0;
            foliageRollingBack = false;
        }

        private void CheckFoliageWitnesses()
        {
            if (foliagePlan == null || UnityEngine.Time.frameCount == foliageCheckFrame) return;
            if (context?.EditorAvailable != true) { foliagePlan = null; return; }
            var em = World.EntityManager;
            var registry = World.GetExistingSystemManaged<PrefabSystem>();
            bool timedOut = UnityEngine.Time.frameCount - foliageCheckFrame > 180;
            bool complete = true;
            int logged = 0;
            foreach (var group in foliagePlan.GroupBy(placement => placement.Owner))
            {
                if (!FoliageSettled(group.Key) || !em.HasBuffer<Game.Objects.SubObject>(group.Key))
                {
                    complete = false;
                    if (timedOut && logged++ < 8) Mod.Log.Warn("Foliage owner did not settle: " + group.Key);
                    continue;
                }
                var children = em.GetBuffer<Game.Objects.SubObject>(group.Key, true);
                var byPrefab = new Dictionary<PrefabBase, List<Entity>>();
                foreach (var child in children)
                {
                    var id = child.m_SubObject;
                    if (!FoliageSettled(id) || !em.HasComponent<PrefabRef>(id) ||
                        !em.HasComponent<Game.Objects.Transform>(id) || !em.HasComponent<Game.Common.Owner>(id) ||
                        em.GetComponentData<Game.Common.Owner>(id).m_Owner != group.Key) continue;
                    var prefab = registry.GetPrefab<PrefabBase>(em.GetComponentData<PrefabRef>(id));
                    if (prefab == null) continue;
                    if (!byPrefab.TryGetValue(prefab, out var entries)) byPrefab.Add(prefab, entries = new List<Entity>());
                    entries.Add(id);
                }
                var matched = new HashSet<Entity>();
                foreach (var placement in group)
                {
                    string issue;
                    if (!byPrefab.TryGetValue(placement.Prefab, out var entries)) issue = "expected prefab missing";
                    else
                    {
                        var id = Entity.Null;
                        bool ambiguous = false;
                        foreach (var candidate in entries)
                        {
                            var pose = em.GetComponentData<Game.Objects.Transform>(candidate);
                            bool samePose = SameFoliagePose(pose, placement.Pose);
                            if (!samePose && placement.GroundAligned && em.HasComponent<LocalTransformCache>(candidate))
                            {
                                var local = em.GetComponentData<LocalTransformCache>(candidate);
                                samePose = local.m_ParentMesh == -1 && local.m_Position.y == 0 &&
                                    FoliageRebuildPolicy.SameGroundPose(pose.m_Position, pose.m_Rotation,
                                        placement.Pose.m_Position, placement.Pose.m_Rotation);
                            }
                            if (!samePose) continue;
                            if (id != Entity.Null) { ambiguous = true; break; }
                            id = candidate;
                        }
                        if (ambiguous || id != Entity.Null && !matched.Add(id)) issue = "placement is ambiguous";
                        else if (id == Entity.Null)
                        {
                            if (timedOut)
                            {
                                var nearest = entries.Select(candidate => em.GetComponentData<Game.Objects.Transform>(candidate))
                                    .OrderBy(pose => math.distancesq(pose.m_Position, placement.Pose.m_Position)).First();
                                issue = $"pose differs: expected {placement.Pose.m_Position} {placement.Pose.m_Rotation}; nearest {nearest.m_Position} {nearest.m_Rotation}";
                            }
                            else issue = "pose differs";
                        }
                        else if (placement.ExpectMesh && (!em.HasBuffer<Game.Rendering.MeshBatch>(id) || em.GetBuffer<Game.Rendering.MeshBatch>(id, true).Length == 0)) issue = "mesh batch missing";
                        else if (placement.ExpectBounds && (!em.HasComponent<Game.Rendering.CullingInfo>(id) || em.GetComponentData<Game.Rendering.CullingInfo>(id).m_Radius <= 0)) issue = "render bounds missing";
                        else continue;
                    }
                    complete = false;
                    if (timedOut && logged++ < 8) Mod.Log.Warn($"Foliage verification {foliageRow.Root.name} row {placement.Index}, {placement.Prefab.name}, owner {placement.Owner}: {issue}");
                }
            }
            foliageStable = complete ? foliageStable + 1 : 0;
            if (foliageStable >= 3)
            {
                Mod.Log.Info("Native foliage regeneration verified. Placements=" + foliagePlan.Count);
                foliagePlan = null;
                if (foliageRollingBack) status = "The foliage replacement was rolled back. You can continue editing.";
                foliageRollingBack = false;
            }
            else if (timedOut)
            {
                if (!foliageRollingBack)
                try
                {
                    if (foliageRow.Root != null && foliageAfter.Matches(foliageRow.ListField.GetValue(foliageRow.Owner)))
                    {
                        BeforeWrite?.Invoke();
                        foliageRow.ListField.SetValue(foliageRow.Owner, foliageBefore.Materialize());
                        Refresh(foliageRow.Root, foliageRow.Ancestors);
                        if (!foliageBefore.Matches(foliageRow.ListField.GetValue(foliageRow.Owner)))
                            throw new InvalidOperationException("Restored foliage source did not verify.");
                        foreach (var placement in foliagePlan)
                        {
                            placement.Prefab = placement.OriginalPrefab;
                            placement.ExpectMesh = placement.OriginalMesh;
                            placement.ExpectBounds = placement.OriginalBounds;
                        }
                        foliageRollingBack = true;
                        foliageCheckFrame = UnityEngine.Time.frameCount;
                        foliageStable = 0;
                        status = "Foliage replacement did not verify. Restoring the previous placement.";
                        Mod.Log.Warn(status);
                        return;
                    }
                }
                catch (Exception error) { Mod.Log.Error(error, "Native foliage rollback failed."); }
                unverifiedFoliageAssets.Add(foliageRow.Root);
                foliagePlan = null;
                foliageRollingBack = false;
                status = "Foliage rollback could not be verified for this asset. Reload it before editing it again.";
                Mod.Log.Warn(status);
            }
        }

        private static bool SameFoliagePose(Game.Objects.Transform left, Game.Objects.Transform right) =>
            FoliageRebuildPolicy.SamePose(left.m_Position, left.m_Rotation, right.m_Position, right.m_Rotation);
    }
}
