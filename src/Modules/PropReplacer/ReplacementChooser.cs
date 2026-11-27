using System;
using System.Linq;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;

namespace MW.EditorTools.Modules.PropReplacer
{
    public sealed partial class PropReplacerSystem
    {
        private PrefabBase chooserAsset, chooserOriginal;
        private Row chooserDestination;
        private Entity chooserEntity;
        private PrefabBase[] chooserResults=Array.Empty<PrefabBase>();
        private int chooserRevision;
        private bool IsCurrentAssetSurface(Row row) => row!=null && ReferenceEquals(row.Root,context?.Asset) &&
            row.Value is ObjectSubAreaInfo && NativeRowPrefab(row) is SurfacePrefab;

        private static int MatchingReplacementCount(Row row)
        {
            var original=NativeRowPrefab(row);
            return row.List.Cast<object>().Count(value => value!=null && value.GetType()==row.Value.GetType() &&
                ReferenceEquals(row.ReferenceField.GetValue(value),original));
        }

        private bool ChooserMatches(Row row) => row!=null && chooserDestination!=null &&
            ReferenceEquals(context?.Asset,chooserAsset) && NativeElementEntity()==chooserEntity &&
            ReferenceEquals(row.Root,chooserDestination.Root) && ReferenceEquals(row.Value,chooserDestination.Value) &&
            ReferenceEquals(NativeRowPrefab(row),chooserOriginal) && row.Index==chooserDestination.Index;

        private void PublishReplacementChoices(State state,Row row)
        {
            if(!ChooserMatches(row)){chooserDestination=null;chooserResults=Array.Empty<PrefabBase>();return;}
            state.chooserRevision=chooserRevision;
            state.choices=chooserResults.Select(prefab=>prefab.name).ToArray();
            if(IsCurrentAssetSurface(row))
                state.chooserSurfaceCount=MatchingReplacementCount(row);
        }

        private bool HandleReplacementChoice(string command)
        {
            if(command==null)return false;
            if(command=="closeChoices"){chooserDestination=null;chooserResults=Array.Empty<PrefabBase>();return true;}
            bool search=command.StartsWith("searchChoices|",StringComparison.Ordinal);
            bool batch=command.StartsWith("applySurfaceBatch|",StringComparison.Ordinal);
            bool viewport=command.StartsWith("useChoiceInViewport|",StringComparison.Ordinal);
            bool apply=batch||viewport||command.StartsWith("applyChoice|",StringComparison.Ordinal);
            if(command!="openChoices"&&!search&&!apply)return false;
            var entity=NativeElementEntity();
            var row=ReadNativeElement(entity)??Chosen(ResolveRows());
            if(command=="openChoices"){
                if(row==null)throw new InvalidOperationException("Select a destination element first.");
                chooserDestination=row;chooserAsset=context.Asset;chooserOriginal=NativeRowPrefab(row);chooserEntity=entity;
                chooserResults=Array.Empty<PrefabBase>();chooserRevision++;
                return true;
            }
            if(!ChooserMatches(row))throw new InvalidOperationException("The destination changed. Open the replacement chooser again.");
            if(search){
                var term=command.Substring("searchChoices|".Length).Trim();
                if(term.Length>120)throw new InvalidOperationException("Search using up to 120 characters.");
                chooserResults=term.Length==0?Array.Empty<PrefabBase>():FindReplacementChoices(row,term);
                chooserRevision++;
                return true;
            }
            var parts=command.Split('|');
            if(parts.Length!=(batch?4:3)||!int.TryParse(parts[1],out var revision)||revision!=chooserRevision||
                !int.TryParse(parts[2],out var index)||index<0||index>=chooserResults.Length)
                throw new InvalidOperationException("The replacement choices changed. Select an alternative again.");
            if(batch&&(!IsCurrentAssetSurface(row)||
                !int.TryParse(parts[3],out var count)||count<2||MatchingReplacementCount(row)!=count))
                throw new InvalidOperationException("The matching surfaces changed. Review the count before replacing all.");
            var candidate=chooserResults[index];
            if(candidate==null||!World.GetExistingSystemManaged<PrefabSystem>().TryGetEntity(candidate,out _))
                throw new InvalidOperationException("The replacement prefab is no longer available.");
            if(viewport){
                BeginClickReplacement(new Clip{RowType=row.Value.GetType(),Replacement=candidate,Label=row.Label});
                chooserDestination=null;chooserResults=Array.Empty<PrefabBase>();return true;
            }
            var previous=clipboard;
            try{
                clipboard=new Clip{RowType=row.Value.GetType(),Replacement=candidate,Label=row.Label};
                Replace(row,batch);
                chooserDestination=null;chooserResults=Array.Empty<PrefabBase>();
            }finally{clipboard=previous;}
            return true;
        }

        private PrefabBase[] FindReplacementChoices(Row row,string term)
        {
            var registry=World.GetExistingSystemManaged<PrefabSystem>();
            using(var query=World.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<PrefabData>()))
            using(var entities=query.ToEntityArray(Allocator.Temp)){
                var matches=new System.Collections.Generic.List<PrefabBase>();
                foreach(var id in entities){
                    if(!registry.TryGetPrefab<PrefabBase>(id,out var prefab)||prefab==null||
                        prefab.name.IndexOf(term,StringComparison.OrdinalIgnoreCase)<0||
                        ReferenceEquals(prefab,chooserOriginal)||!row.ReferenceField.FieldType.IsInstanceOfType(prefab))continue;
                    if(row.Value is ObjectSubAreaInfo&&prefab.GetType()!=chooserOriginal.GetType())continue;
                    matches.Add(prefab);
                }
                return matches.Distinct().OrderBy(prefab=>prefab.name,StringComparer.OrdinalIgnoreCase).Take(40).ToArray();
            }
        }
    }
}
