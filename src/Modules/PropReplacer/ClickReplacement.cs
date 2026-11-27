using System;
using Game.Common;
using Game.Prefabs;
using Game.Tools;
using MW.EditorTools.Modules.Targeting;
using Unity.Entities;

namespace MW.EditorTools.Modules.PropReplacer
{
    public sealed partial class PropReplacerSystem
    {
        private sealed class ClickRequest
        {
            internal ToolBaseSystem Tool;
            internal PrefabBase Asset;
            internal PrefabBase Original;
            internal Clip Source;
            internal Entity Target;
            internal bool Batch;
            internal int MatchCount;
            internal bool FromToolMode;
        }

        private ClickRequest clickReplacement;
        private string clickHint="";
        private string nativeSurfaceHint="";
        private int nativeSurfaceHoverFrame=-1;
        internal bool NativeSurfaceGestureAvailable=>Enabled&&context?.EditorAvailable==true;
        internal bool NativeSurfaceViewportInputAvailable
        {
            get
            {
                var raycast=World.GetExistingSystemManaged<ToolRaycastSystem>();
                const RaycastFlags blocked=RaycastFlags.UIDisable|RaycastFlags.ToolDisable|
                    RaycastFlags.FreeCameraDisable|RaycastFlags.DebugDisable;
                return NativeSurfaceGestureAvailable&&!context.DialogBusy&&raycast!=null&&(raycast.raycastFlags&blocked)==0;
            }
        }
        internal void ReportClickReplacement(string message){status=message;Mod.Log.Info(message);}

        internal bool TryBeginFromToolMode(ToolBaseSystem tool)
        {
            var source=ToolModeSource(tool?.GetPrefab());
            if(source==null)return false;
            try{BeginClickReplacement(source,tool);return true;}
            catch(InvalidOperationException error){ReportClickReplacement(error.Message);return false;}
        }

        private static Clip ToolModeSource(PrefabBase prefab)
        {
            Type type;
            if(prefab is EffectPrefab)type=typeof(EffectSource.EffectSettings);
            else if(prefab is NetLanePrefab)type=typeof(ObjectSubLaneInfo);
            else if(prefab is NetPrefab)type=typeof(ObjectSubNetInfo);
            else if(prefab is SpacePrefab)type=typeof(ObjectSubAreaInfo);
            else if(prefab is ObjectPrefab&&!(prefab is BuildingPrefab)&&!(prefab is AssetStampPrefab))type=typeof(ObjectSubObjectInfo);
            else return null;
            return new Clip{Replacement=prefab,RowType=type,Label="Element"};
        }

        internal bool HasToolModeReplacement(ToolBaseSystem tool)=>NativeSurfaceGestureAvailable&&ToolModeSource(tool?.GetPrefab())!=null;

        internal bool TryChangeToolModePrefab(EditorTargetingTool targeting,PrefabBase prefab)
        {
            var request=clickReplacement;
            var nativeTool=targeting.ReplacementNativeTool;
            var source=ToolModeSource(prefab);
            if(!NativeSurfaceGestureAvailable||nativeTool==null||request?.Tool!=targeting||
                source==null||!nativeTool.TrySetPrefab(prefab))return false;
            targeting.SetReplacementPrefab(prefab);
            clickReplacement=new ClickRequest{Tool=targeting,Asset=context.Asset,Source=source,FromToolMode=true};
            return true;
        }

        private void BeginClickReplacement(Clip source,ToolBaseSystem nativeTool=null)
        {
            if(source?.Replacement==null)throw new InvalidOperationException("Choose or copy a replacement first.");
            var targeting=World.GetExistingSystemManaged<EditorTargetingTool>();
            if(targeting==null||!targeting.BeginClickReplacement(PreviewClickReplacement,QueueClickReplacement,
                ()=>NativeSurfaceBatchClick.ShiftHeld,nativeTool))
                throw new InvalidOperationException("Return to Native Select and inspect an editable asset first.");
            clickReplacement=new ClickRequest{Tool=targeting,Asset=context.Asset,Source=source,FromToolMode=nativeTool!=null};
            clickHint="Click an element. Shift+click replaces all matches on the asset. Escape cancels.";
        }

        internal void PreviewClickReplacement(Entity hit)
        {
            var request=clickReplacement;
            if(request==null||request.Target!=Entity.Null||!ReferenceEquals(context?.Asset,request.Asset))return;
            clickHint="Click an element. Shift+click replaces all matches on the asset. Escape cancels.";
            if(hit==Entity.Null||!TryReadClickRow(request,hit,out var row))return;
            clickHint=$"{NativeRowPrefab(row)?.name} → {request.Source.Replacement.name} on {row.Root.name}. Shift+click replaces {MatchingReplacementCount(row)}.";
        }

        internal void QueueClickReplacement(Entity hit,bool batch)
        {
            var request=clickReplacement;
            if(request==null||request.Target!=Entity.Null)return;
            if(!TryReadClickRow(request,hit,out var row)){
                clickHint="Choose a compatible element bound to the inspected asset.";
                if(request.Source.RowType==typeof(ObjectSubNetInfo))
                    Mod.Log.Info("Network Replace click has no unique compatible source row: "+hit);
                return;
            }
            request.Target=hit;request.Asset=row.Root;request.Batch=batch;request.Original=NativeRowPrefab(row);request.MatchCount=MatchingReplacementCount(row);
        }

        internal void QueueNativeSurfaceBatch(AreaToolSystem tool,Entity hit,SurfacePrefab prefab)
        {
            var request=NativeSurfaceRequest(tool,hit,prefab);
            if(!TryReadClickRow(request,hit,out var row)){
                ReportClickReplacement("Select a surface bound directly to the inspected asset before using Shift+click.");return;
            }
            request.MatchCount=MatchingReplacementCount(row);
            request.Original=NativeRowPrefab(row);
            request.Asset=row.Root;
            clickReplacement=request;
        }

        internal void PreviewNativeSurfaceBatch(AreaToolSystem tool,Entity hit,SurfacePrefab prefab)
        {
            nativeSurfaceHoverFrame=UnityEngine.Time.frameCount;
            var request=NativeSurfaceRequest(tool,hit,prefab);
            if(TryReadClickRow(request,hit,out var row)){
                int count=MatchingReplacementCount(row);
                nativeSurfaceHint=$"Shift+click replaces {count} matching {(count==1?"surface":"surfaces")} on {row.Root.name}.";
            }else nativeSurfaceHint="Hover a surface bound to the inspected asset to replace all.";
        }

        private ClickRequest NativeSurfaceRequest(AreaToolSystem tool,Entity hit,SurfacePrefab prefab)=>
            new ClickRequest{Tool=tool,Asset=context?.Asset,Target=hit,Batch=true,FromToolMode=true,
                Source=new Clip{Replacement=prefab,RowType=typeof(ObjectSubAreaInfo),Label="Area"}};

        private string NativeSurfaceHint=>nativeSurfaceHoverFrame>=0&&UnityEngine.Time.frameCount-nativeSurfaceHoverFrame<=1&&
            NativeSurfaceBatchClick.ShiftHeld?nativeSurfaceHint:"";

        private bool TryReadClickRow(ClickRequest request,Entity id,out Row row)
        {
            row=null;
            if(id==Entity.Null||context?.EditorAvailable!=true||context.DialogBusy||
                (!request.FromToolMode&&(request.Asset==null||!ReferenceEquals(context.Asset,request.Asset)))||
                (request.FromToolMode&&request.Asset!=null&&context.Asset!=null&&!ReferenceEquals(context.Asset,request.Asset)))return false;
            var em=World.EntityManager;
            if(!em.Exists(id)||!em.HasComponent<Game.Common.Owner>(id))return false;
            var owner=em.GetComponentData<Game.Common.Owner>(id).m_Owner;
            if(!em.Exists(owner)||em.HasComponent<Game.Common.Owner>(owner)||ReadViewportRowType(id)!=request.Source.RowType)return false;
            try{
                row=ResolveViewportRow(id,request.Source.RowType,true);
                return (request.Asset==null||ReferenceEquals(row.Root,request.Asset))&&row.ReferenceField.FieldType.IsInstanceOfType(request.Source.Replacement)&&
                    (!(request.Tool is AreaToolSystem)||NativeRowPrefab(row) is SurfacePrefab);
            }catch(InvalidOperationException){return false;}
            catch(NotSupportedException){return false;}
        }

        private void ApplyQueuedClickReplacement()
        {
            var request=clickReplacement;
            if(request==null)return;
            var tools=World.GetExistingSystemManaged<ToolSystem>();
            if(!ReferenceEquals(tools?.activeTool,request.Tool)||(!request.FromToolMode&&!ReferenceEquals(context?.Asset,request.Asset))){
                clickReplacement=null;clickHint="";return;
            }
            if(request.Target==Entity.Null)return;
            bool keepActive=request.FromToolMode&&request.Tool is EditorTargetingTool;
            clickReplacement=keepActive ? new ClickRequest{Tool=request.Tool,Asset=context?.Asset,Source=request.Source,FromToolMode=true} : null;
            clickHint="";
            if(!TryReadClickRow(request,request.Target,out var row)||!ReferenceEquals(NativeRowPrefab(row),request.Original)||
                request.Batch&&MatchingReplacementCount(row)!=request.MatchCount){
                ReportClickReplacement("Replacement cancelled. Select an element bound to the inspected asset.");return;
            }
            var previous=clipboard;
            try{
                if(request.Tool is EditorTargetingTool targeting)targeting.PrepareClickReplacement(keepActive);
                else if(!ReferenceEquals(request.Tool.GetPrefab(),request.Source.Replacement))
                    throw new InvalidOperationException("The selected replacement surface changed.");
                if(context.Asset!=null&&!ReferenceEquals(context.Asset,request.Asset))
                    throw new InvalidOperationException("The inspected asset changed.");
                clipboard=request.Source;
                Replace(row,request.Batch);
            }catch(Exception error){ReportClickReplacement("Replacement cancelled: "+error.Message);}
            finally{clipboard=previous;}
        }
    }
}
