using System;
using System.Reflection;
using Game.Input;
using Game.Prefabs;
using Game.Tools;
using HarmonyLib;
using Unity.Entities;
using Unity.Jobs;
using UnityEngine.InputSystem;

namespace MW.EditorTools.Modules.PropReplacer
{
    internal sealed class NativeSurfaceBatchClick : IDisposable
    {
        private const string Id="MW.EditorTools.SurfaceBatchClick";
        private static NativeSurfaceBatchClick current;
        private readonly Harmony harmony=new Harmony(Id);
        private readonly PropReplacerSystem replacer;
        private readonly PropertyInfo action, actionsEnabled, applyMode;
        private readonly FieldInfo target, hovered, raycastValid, previewPrefab, previewAreas;
        private readonly MethodInfo allow;

        internal NativeSurfaceBatchClick(PropReplacerSystem replacer)
        {
            this.replacer=replacer;
            if(typeof(AreaToolSystem).Module.ModuleVersionId!=new Guid("ecf87db7-8e0a-4360-885b-e78dd9a1e871"))
                throw new NotSupportedException("Native surface Shift+click is unavailable on this game build.");
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            var tool=typeof(AreaToolSystem);
            var baseTool=typeof(ToolBaseSystem);
            action=baseTool.GetProperty("applyAction",flags);
            actionsEnabled=baseTool.GetProperty("actionsEnabled",flags);
            applyMode=baseTool.GetProperty("applyMode",flags);
            target=tool.GetField("m_ReplaceTarget",flags);
            hovered=tool.GetField("m_ReplaceHovered",flags);
            raycastValid=tool.GetField("m_ReplaceRaycastValid",flags);
            previewPrefab=tool.GetField("m_ReplacePrefab",flags);
            previewAreas=tool.GetField("m_TempAreaQuery",flags);
            allow=tool.GetMethod("GetAllowApply",flags, null,Type.EmptyTypes,null);
            var update=tool.GetMethod("UpdateReplace",flags,null,new[]{typeof(JobHandle)},null);
            if(action?.PropertyType!=typeof(IProxyAction)||actionsEnabled?.PropertyType!=typeof(bool)||applyMode?.PropertyType!=typeof(ApplyMode)||
                hovered?.FieldType!=typeof(Entity)||raycastValid?.FieldType!=typeof(bool)||
                target?.FieldType!=typeof(Entity)||previewPrefab?.FieldType!=typeof(AreaPrefab)||
                previewAreas?.FieldType!=typeof(EntityQuery)||allow?.ReturnType!=typeof(bool)||update?.ReturnType!=typeof(JobHandle))
                throw new NotSupportedException("The native surface tool contract changed.");
            current=this;
            try{harmony.Patch(update,prefix:new HarmonyMethod(typeof(NativeSurfaceBatchClick),nameof(BeforeReplace)),
                postfix:new HarmonyMethod(typeof(NativeSurfaceBatchClick),nameof(AfterReplace)));}
            catch{Dispose();throw;}
            Mod.Log.Info("Native surface Shift+click attached to AreaToolSystem.UpdateReplace.");
        }

        internal static bool ShiftHeld => Keyboard.current is Keyboard keyboard &&
            (keyboard.leftShiftKey.isPressed||keyboard.rightShiftKey.isPressed||keyboard.shiftKey.isPressed);
        internal static bool ShiftClickPressed => ShiftHeld && Mouse.current?.leftButton.wasPressedThisFrame==true;

        private static bool BeforeReplace(AreaToolSystem __instance,JobHandle __0,ref JobHandle __result)
        {
            var hook=current;
            if(hook==null||!ShiftHeld||!hook.replacer.NativeSurfaceViewportInputAvailable||
                !(bool)hook.actionsEnabled.GetValue(__instance)||
                (!ShiftClickPressed&&!((IProxyAction)hook.action.GetValue(__instance)).WasPressedThisFrame()))return true;
            try{
                var hit=(Entity)hook.target.GetValue(__instance);
                var replacement=hook.previewPrefab.GetValue(__instance) as SurfacePrefab;
                bool valid=hit!=Entity.Null&&replacement!=null&&ReferenceEquals(replacement,__instance.GetPrefab())&&
                    !((EntityQuery)hook.previewAreas.GetValue(__instance)).IsEmptyIgnoreFilter&&
                    (bool)hook.allow.Invoke(__instance,null);
                hook.applyMode.SetValue(__instance,ApplyMode.Clear);
                hook.target.SetValue(__instance,Entity.Null);
                hook.hovered.SetValue(__instance,Entity.Null);
                hook.raycastValid.SetValue(__instance,false);
                Mod.Log.Info("Native surface Shift+click observed: target="+hit+" replacement="+replacement?.name);
                if(valid)
                    hook.replacer.QueueNativeSurfaceBatch(__instance,hit,replacement);
                else hook.replacer.ReportClickReplacement("Hover a valid bound surface before using Shift+click.");
            }catch(Exception error){hook.replacer.ReportClickReplacement("Surface batch was cancelled: "+error.Message);}
            __result=__0;
            return false;
        }

        private static void AfterReplace(AreaToolSystem __instance)
        {
            var hook=current;
            if(hook==null||!ShiftHeld||!hook.replacer.NativeSurfaceGestureAvailable)return;
            try{
                if(hook.previewPrefab.GetValue(__instance) is SurfacePrefab prefab&&ReferenceEquals(prefab,__instance.GetPrefab()))
                    hook.replacer.PreviewNativeSurfaceBatch(__instance,(Entity)hook.target.GetValue(__instance),prefab);
            }catch(Exception error){Mod.Log.Warn("Surface batch preview unavailable: "+error.Message);}
        }

        public void Dispose()
        {
            if(ReferenceEquals(current,this))current=null;
            harmony.UnpatchAll(Id);
        }
    }
}
