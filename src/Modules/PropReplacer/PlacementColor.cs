using System;
using System.Linq;
using Game.Prefabs;
using Game.Rendering;
using MW.EditorTools.History;

namespace MW.EditorTools.Modules.PropReplacer
{
    public sealed partial class PropReplacerSystem
    {
        public sealed partial class State
        {
            public bool placementColor, canPastePlacementColor, canReplaceAllPlacementColors;
            public int placementColorNumber, placementColorCount, placementColorRevision;
            public string placementColorClipboard="", placementColorStatus="";
        }

        private ObjectPrefab placementColorSource;
        private byte copiedPlacementColor;
        private int placementColorRevision, placementColorSelection, placementColorCount;
        private byte observedPlacementColor;
        private string placementColorStatus="";

        private int PlacementColorMaximum(ObjectSubObjectInfo placement)
        {
            if(!(placement?.m_Object is StaticObjectPrefab prefab)||prefab.Has<PlaceholderObject>())return 0;
            var registry=World.GetExistingSystemManaged<PrefabSystem>();
            return registry!=null&&registry.TryGetEntity(prefab,out var entity)
                ? RenderingUtils.GetMaxColorVariationNumber(World.EntityManager,entity) : 0;
        }

        private void PublishPlacementColor(State state,Row nativeRow)
        {
            var placement=nativeRow?.Value as ObjectSubObjectInfo;
            if(PlacementColorMaximum(placement)<=0)return;
            if(placementColorSelection!=nativeSelectionRevision||observedPlacementColor!=placement.m_ColorVariation||
                placementColorCount!=publishedNativeMatchCount){
                placementColorSelection=nativeSelectionRevision;observedPlacementColor=placement.m_ColorVariation;
                placementColorCount=publishedNativeMatchCount;placementColorRevision++;
                placementColorStatus="";
            }
            bool compatible=ReferenceEquals(placement.m_Object,placementColorSource)&&PasteBlockReason.Length==0&&
                !FoliageFailedFor(nativeRow.Root)&&!FoliageReplacementPending&&ReplacementHistoryReady;
            state.placementColor=true;
            state.placementColorNumber=placement.m_ColorVariation;
            state.placementColorRevision=placementColorRevision;
            state.placementColorCount=placementColorCount;
            state.canPastePlacementColor=compatible&&placement.m_ColorVariation!=copiedPlacementColor;
            state.canReplaceAllPlacementColors=compatible&&placementColorCount>1&&
                nativeRow.List.OfType<ObjectSubObjectInfo>().Any(p=>ReferenceEquals(p.m_Object,placementColorSource)&&p.m_ColorVariation!=copiedPlacementColor);
            state.placementColorClipboard=placementColorSource==null?"":placementColorSource.name+" · "+(copiedPlacementColor==0?"Random":"Variation "+copiedPlacementColor);
            state.placementColorStatus=placementColorStatus;
        }

        private bool HandlePlacementColor(string command)
        {
            if(command==null||!command.StartsWith("placementColor|",StringComparison.Ordinal))return false;
            try{
                var parts=command.Split('|');
                var entity=NativeElementEntity();
                var row=ReadNativeElement(entity);
                var placement=row?.Value as ObjectSubObjectInfo;
                int maximum=PlacementColorMaximum(placement);
                if(parts.Length!=3||!int.TryParse(parts[2],out var revision)||revision!=placementColorRevision||
                    maximum<=0||!SameNativeRow(entity,row)||placement.m_ColorVariation!=observedPlacementColor||
                    (ReferenceEquals(row.Root,context.Asset)?MatchingReplacementCount(row):0)!=placementColorCount)
                    throw new InvalidOperationException("The selected placement changed. Select it again.");
                if(parts[1]=="copy"){
                    if(placement.m_ColorVariation>maximum)throw new InvalidOperationException("This variation is no longer available.");
                    placementColorSource=placement.m_Object;copiedPlacementColor=placement.m_ColorVariation;placementColorRevision++;
                    placementColorStatus="";
                }else if(parts[1]=="paste"||parts[1]=="batch"){
                    if(!ReferenceEquals(placement.m_Object,placementColorSource)||copiedPlacementColor>maximum)
                        throw new InvalidOperationException("Select a placement of the copied prefab.");
                    if(parts[1]=="batch"&&placementColorCount<2)throw new InvalidOperationException("Select an asset with multiple matching placements.");
                    ApplyPlacementColor(row,parts[1]=="batch");
                }
            }catch(Exception error){placementColorStatus=error.Message;Mod.Log.Warn("Placement color: "+error.Message);}
            return true;
        }

        private void ApplyPlacementColor(Row row,bool batch)
        {
            if(PasteBlockReason.Length>0||FoliageFailedFor(row.Root)||FoliageReplacementPending||!ReplacementHistoryReady)
                throw new InvalidOperationException("Finish pending editor operations before changing the placement variation.");
            var before=PrefabSnapshot.Take(row.ListField.GetValue(row.Owner));
            var rows=(ObjectSubObjectInfo[])before.Materialize();
            var changed=0;
            for(int i=0;i<rows.Length;i++){
                var placement=rows[i];
                if(placement==null||(!batch&&i!=row.Index)||!ReferenceEquals(placement.m_Object,placementColorSource)||
                    placement.m_ColorVariation==copiedPlacementColor)continue;
                placement.m_ColorVariation=copiedPlacementColor;changed++;
            }
            if(changed==0)return;
            var after=PrefabSnapshot.Take(rows);
            var guards=ReplacementGuards(row).Sum(guard=>guard.Values.Sum(value=>value.Weight));
            if(before.Weight+after.Weight+guards>500000)throw new NotSupportedException("Placement color Undo exceeds the snapshot budget.");
            var prefab=placementColorSource;
            var selected=context.Asset;
            BeforeWrite?.Invoke();
            WritePlacementColors(row,after,before);
            if(RecordUndo!=null)RecordPlacementColor(row,before,after,prefab,selected);
            placementColorStatus=changed==1?"Updated one placement.":$"Updated {changed} placements.";
        }

        private void RecordPlacementColor(Row row,PrefabSnapshot before,PrefabSnapshot after,PrefabBase prefab,PrefabBase selected)
        {
            var captured=ReplacementGuards(row);
            Func<bool> valid=()=>context?.EditorAvailable==true&&(context.Asset==null||ReferenceEquals(context.Asset,selected)||
                ReferenceEquals(context.Asset,row.Root)||ReferenceEquals(context.Asset,prefab));
            Func<bool> ready=()=>valid()&&!context.DialogBusy&&before.ReferencesValid&&after.ReferencesValid&&
                after.Matches(row.ListField.GetValue(row.Owner))&&captured.All(guard=>guard.Matches());
            RecordUndo(new ReplacementUndoAction("placement color variation",ready,()=>{
                if(!ready())return false;
                WritePlacementColors(row,before,after);
                return true;
            },valid));
        }

        private void WritePlacementColors(Row row,PrefabSnapshot desired,PrefabSnapshot rollback)
        {
            bool dirty=row.Root.isDirty;
            try{
                row.ListField.SetValue(row.Owner,desired.Materialize());
                row.Root.isDirty=true;
                Refresh(row.Root,row.Ancestors);
            }catch{
                row.ListField.SetValue(row.Owner,rollback.Materialize());
                row.Root.isDirty=dirty;
                Refresh(row.Root,row.Ancestors);
                throw;
            }
        }
    }
}
