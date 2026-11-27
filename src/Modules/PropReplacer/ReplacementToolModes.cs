using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Game.Tools;
using Game.Prefabs;
using Game.UI.InGame;
using HarmonyLib;
using MW.EditorTools.Modules.Targeting;

namespace MW.EditorTools.Modules.PropReplacer
{
    internal sealed class ReplacementToolModes : IDisposable
    {
        private const string Id="MW.EditorTools.ReplacementToolModes";
        internal const int ReplaceMode=7091;
        private static ReplacementToolModes current;
        private readonly Harmony harmony=new Harmony(Id);
        private readonly PropReplacerSystem replacer;
        private readonly FieldInfo tools;
        private readonly HashSet<Type> reported=new HashSet<Type>();

        internal ReplacementToolModes(PropReplacerSystem replacer)
        {
            this.replacer=replacer;
            if(!VerifiedGameBuild.Game(typeof(ToolBaseSystem).Module.ModuleVersionId))
                throw new NotSupportedException("Unverified Tool Modes API build.");
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            tools=typeof(ToolUISystem).GetField("m_ToolSystem",flags);
            var select=typeof(ToolUISystem).GetMethod("SelectToolMode",flags,null,new[]{typeof(int)},null);
            var activate=typeof(ToolSystem).GetMethod("ActivatePrefabTool",flags,null,new[]{typeof(PrefabBase)},null);
            if(tools?.FieldType!=typeof(ToolSystem)||select?.ReturnType!=typeof(void)||activate?.ReturnType!=typeof(bool))
                throw new NotSupportedException("The Tool Modes UI contract changed.");
            current=this;
            try{
                foreach(var type in new[]{typeof(ToolBaseSystem),typeof(ObjectToolSystem),typeof(AreaToolSystem),typeof(NetToolSystem)}){
                    var modes=type.GetMethod("GetUIModes",flags|BindingFlags.DeclaredOnly,null,new[]{typeof(List<ToolMode>)},null);
                    if(modes?.ReturnType!=typeof(void))throw new MissingMethodException(type.Name,"GetUIModes");
                    harmony.Patch(modes,postfix:new HarmonyMethod(typeof(ReplacementToolModes),nameof(AddReplaceMode)));
                }
                harmony.Patch(select,prefix:new HarmonyMethod(typeof(ReplacementToolModes),nameof(SelectReplaceMode)));
                harmony.Patch(activate,prefix:new HarmonyMethod(typeof(ReplacementToolModes),nameof(KeepReplaceMode)));
                var activeTool=AccessTools.PropertyGetter(typeof(ToolSystem),nameof(ToolSystem.activeTool));
                var presentation=new HarmonyMethod(typeof(ReplacementToolModes),nameof(UseNativeToolForOptions));
                foreach(var method in typeof(ToolUISystem).GetMethods(flags|BindingFlags.DeclaredOnly)){
                    if(method==select||method.Name=="BindActiveTool"||method.Name=="BindToolModes"||
                        method.Name=="SelectTool"||method.GetMethodBody()==null)continue;
                    if(PatchProcessor.GetOriginalInstructions(method).Any(instruction=>instruction.Calls(activeTool)))
                        harmony.Patch(method,transpiler:presentation);
                }
            }catch{Dispose();throw;}
        }

        private static void AddReplaceMode(ToolBaseSystem __instance,List<ToolMode> __0)
        {
            if(current?.replacer.HasToolModeReplacement(__instance)!=true||__0.Exists(mode=>mode.index==ReplaceMode))return;
            if(__instance is NetToolSystem)__0.RemoveAll(mode=>mode.name=="Replace");
            __0.Add(new ToolMode("MWReplace",ReplaceMode));
            if(current.reported.Add(__instance.GetType()))Mod.Log.Info("Replace added to Tool Modes for "+__instance.GetType().Name+".");
        }

        private static bool SelectReplaceMode(ToolUISystem __instance,int __0)
        {
            var hook=current;
            if(hook?.tools.GetValue(__instance) is ToolSystem system){
                if(system.activeTool is EditorTargetingTool targeting&&targeting.ReplacementNativeTool!=null){
                    if(__0==ReplaceMode)return false;
                    system.activeTool=targeting.ReplacementNativeTool;
                }else if(__0==ReplaceMode&&system.activeTool!=null)
                    hook.replacer.TryBeginFromToolMode(system.activeTool);
            }
            return __0!=ReplaceMode;
        }

        // Option bindings use native tool types for controls such as snapping, age
        // and elevation. Mode bindings still read the actual replacement tool.
        private static IEnumerable<CodeInstruction> UseNativeToolForOptions(IEnumerable<CodeInstruction> instructions)
        {
            var getter=AccessTools.PropertyGetter(typeof(ToolSystem),nameof(ToolSystem.activeTool));
            var native=AccessTools.Method(typeof(ReplacementToolModes),nameof(GetNativeOptionsTool));
            foreach(var instruction in instructions){
                if(instruction.Calls(getter)){
                    instruction.opcode=System.Reflection.Emit.OpCodes.Call;
                    instruction.operand=native;
                }
                yield return instruction;
            }
        }

        private static ToolBaseSystem GetNativeOptionsTool(ToolSystem system)
        {
            var active=system.activeTool;
            return (active as EditorTargetingTool)?.ReplacementNativeTool ?? active;
        }

        private static bool KeepReplaceMode(ToolSystem __instance,PrefabBase __0,ref bool __result)
        {
            if(!(__instance.activeTool is EditorTargetingTool targeting)||
                current?.replacer.TryChangeToolModePrefab(targeting,__0)!=true)return true;
            __result=true;
            return false;
        }

        public void Dispose()
        {
            if(ReferenceEquals(current,this))current=null;
            harmony.UnpatchAll(Id);
        }
    }
}
