using System;
using System.Reflection;
using Game;
using Game.Prefabs;
using Game.Tools;
using HarmonyLib;
using MW.EditorTools.Services;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace MW.EditorTools.Modules.LinePlacement
{
    internal sealed class EndToEndPlacement : IDisposable
    {
        internal enum Availability { Hidden, Off, On, Unsupported }
        private const string Id = "MW.EditorTools.EndToEndPlacement";
        private static EndToEndPlacement current;
        private readonly Harmony harmony = new Harmony(Id);
        private readonly World world;
        private readonly FieldInfo forceUpdate;
        private bool enabled;

        internal EndToEndPlacement(World world)
        {
            this.world = world;
            if (typeof(ObjectToolSystem).Module.ModuleVersionId != VerifiedGameBuild.Beta170Game ||
                !VerifiedGameBuild.Recovery(typeof(ObjectToolSystem).Module.ModuleVersionId, typeof(Entity).Module.ModuleVersionId))
                throw new NotSupportedException("Unverified straight Line Tool build.");

            forceUpdate = AccessTools.Field(typeof(ToolBaseSystem), "m_ForceUpdate");
            var method = AccessTools.DeclaredMethod(typeof(ObjectToolBaseSystem), "CreateDefinitions");
            if (forceUpdate?.FieldType != typeof(bool) || method?.ReturnType != typeof(JobHandle))
                throw new NotSupportedException("The native Line Tool contract changed.");
            try
            {
                harmony.Patch(method,
                    prefix: new HarmonyMethod(typeof(EndToEndPlacement), nameof(PlanDefinitions)),
                    postfix: new HarmonyMethod(typeof(EndToEndPlacement), nameof(DisposePoints)));
                current = this;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private ObjectToolSystem ActiveLine()
        {
            var tools = world.GetExistingSystemManaged<ToolSystem>();
            if (tools == null || !tools.actionMode.IsEditor() || !(tools.activeTool is ObjectToolSystem tool) ||
                tool.actualMode != ObjectToolSystem.Mode.Line || !BrowserCategoryShortcuts.IsSelectedCategory(world, "Props"))
                return null;
            return tool;
        }

        internal int UiState() => (int)GetAvailability();

        private Availability GetAvailability()
        {
            var tool = ActiveLine();
            if (tool == null || tool.prefab == null) return Availability.Hidden;
            var prefabs = world.GetExistingSystemManaged<PrefabSystem>();
            if (prefabs == null || !prefabs.TryGetEntity(tool.prefab, out var prefab) ||
                !TryBounds(world.EntityManager, prefab, out _, out _, out _))
                return Availability.Unsupported;
            return enabled ? Availability.On : Availability.Off;
        }

        internal void Toggle()
        {
            var availability = GetAvailability();
            if (availability != Availability.Off && availability != Availability.On) return;
            forceUpdate.SetValue(ActiveLine(), true);
            enabled = !enabled;
        }

        private static bool TryBounds(EntityManager entities, Entity prefab, out bool xAxis, out float min, out float max)
        {
            xAxis = false;
            min = max = 0;
            if (!entities.Exists(prefab) || !entities.HasComponent<ObjectGeometryData>(prefab) ||
                entities.HasBuffer<PlaceholderObjectElement>(prefab)) return false;
            if (entities.HasComponent<PlaceableObjectData>(prefab) &&
                entities.GetComponentData<PlaceableObjectData>(prefab).m_RotationSymmetry != 0) return false;

            var bounds = entities.GetComponentData<ObjectGeometryData>(prefab).m_Bounds;
            var size = bounds.max - bounds.min;
            xAxis = size.x > size.z;
            min = xAxis ? bounds.min.x : bounds.min.z;
            max = xAxis ? bounds.max.x : bounds.max.z;
            float width = xAxis ? size.z : size.x;
            return math.all(math.isfinite(size)) && math.isfinite(min) && math.isfinite(max) &&
                width >= 0 && max - min >= .01f && max - min > width;
        }

        // Use native single-object placement for one piece and the line endpoints for a run.
        // Keep the original raycast list intact.
        private static bool PlanDefinitions(ObjectToolBaseSystem __instance, Entity objectPrefab,
            Entity transformPrefab, Entity brushPrefab, Entity original, bool editorMode,
            ref NativeList<ControlPoint> controlPoints, ref float distance, ref Snap snap,
            JobHandle inputDeps, ref JobHandle __result, out NativeList<ControlPoint> __state)
        {
            __state = default;
            var hook = current;
            if (hook?.enabled != true || !editorMode || distance <= 0 ||
                !ReferenceEquals(hook.ActiveLine(), __instance) || transformPrefab != Entity.Null ||
                brushPrefab != Entity.Null || original != Entity.Null ||
                !TryBounds(hook.world.EntityManager, objectPrefab, out var xAxis, out var min, out var max))
                return true;

            inputDeps.Complete();
            if (controlPoints.Length != 2) return true;
            var first = controlPoints[0];
            var last = controlPoints[1];
            var delta = last.m_Position - first.m_Position;
            float length = math.length(delta.xz);
            var run = FenceRun.Plan(length, min, max);
            if (run.Count == 0)
            {
                __result = inputDeps;
                return false;
            }

            var direction = delta / length;
            var rotation = quaternion.RotateY(xAxis
                ? math.atan2(-direction.z, direction.x)
                : math.atan2(direction.x, direction.z));
            __state = new NativeList<ControlPoint>(run.NativePointCount, Allocator.TempJob);
            var startPosition = first.m_Position;
            first.m_Position = startPosition + direction * (float)run.First;
            first.m_Rotation = rotation;
            __state.Add(first);
            if (run.NativePointCount == 2)
            {
                last.m_Position = startPosition + direction * (float)run.Last;
                last.m_Rotation = rotation;
                __state.Add(last);
            }
            controlPoints = __state;
            distance = run.NativeDistance;
            snap |= Snap.Upright;
            return true;
        }

        private static void DisposePoints(NativeList<ControlPoint> __state, ref JobHandle __result)
        {
            if (__state.IsCreated) __result = __state.Dispose(__result);
        }

        public void Dispose()
        {
            if (ReferenceEquals(current, this)) current = null;
            harmony.UnpatchAll(Id);
        }
    }
}
