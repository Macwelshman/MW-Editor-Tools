using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using MW.EditorTools.History;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace MW.EditorTools.Modules.BulldozerRecovery {
    internal sealed partial class BulldozerTrace {
        private sealed class NetworkEntry {
            internal NetworkEntry RollbackOf;
            internal Record BoundRecord;
            internal PrefabBase Asset,TargetPrefab;
            internal Entity Owner,Target,OwnerPrefab;
            internal bool Lane,Move,AreaMove,MarkerMove;
            internal bool DirectBoundDeletion;
            internal AreaMoveEntry AreaMoveEntry;
            internal EffectEntry EffectEntry;
            internal Game.Objects.Transform Transform;
            internal Payload Before,After;
            internal AreaCompanionNetwork Network,AfterNetwork,RestoreFrom;
            internal NestedNode[][] Props,AfterProps;
            internal Record PropRestore;
            internal BoundCompanions CompanionMap;
            internal AreaImage[] Areas,AfterAreas;
            internal AreaCompanionEffect[] Effects;
            internal Dictionary<PrefabBase,Payload> References;
        }
        private readonly LastDeletion<NetworkEntry> networkHistory=new LastDeletion<NetworkEntry>();
        private NetworkEntry networkPending;
        private bool networkInApply,networkAccepted,networkRestoring,networkDisabled;
        private int networkFrame,networkStable,networkLastFrame=-1;
        private bool NetworkBusy=>networkPending!=null;
        private void ClearNetwork(){if(networkPending!=null)FinishBikeObservation("network cleared",networkPending);networkPending=null;networkHistory.Clear();networkInApply=networkAccepted=networkRestoring=false;networkStable=0;}
        private void FailNetwork(string reason){if(TryRollbackFence(reason))return;if(networkPending?.BoundRecord!=null){disabled|=networkRestoring;ClearRecord();}else if(networkPending?.EffectEntry!=null){effectDisabled|=networkRestoring;effectHistory.Clear();}else if(networkPending?.AreaMove==true){areaMoveDisabled|=networkRestoring;areaMoveHistory.Clear();}else if(networkPending?.Move==true){moveDisabled|=networkRestoring;moveHistory.Clear();}networkDisabled|=networkRestoring;ClearNetwork();Status=reason;Mod.Log.Warn(reason);}
        private bool NetworkOwnerValid(NetworkEntry entry,bool settled=true) {
            var em=world.EntityManager;
            return context.EditorAvailable&&entry.Asset!=null&&!entry.Asset.isReadOnly&&(entry.DirectBoundDeletion||Root==null||ReferenceEquals(Root,entry.Asset))&&
                em.Exists(entry.Owner)&&!em.HasComponent<Game.Common.Deleted>(entry.Owner)&&!em.HasComponent<Game.Common.Owner>(entry.Owner)&&
                em.HasComponent<PrefabRef>(entry.Owner)&&ReferenceEquals(world.GetExistingSystemManaged<PrefabSystem>().GetPrefab<PrefabBase>(em.GetComponentData<PrefabRef>(entry.Owner)),entry.Asset)&&
                em.HasComponent<Game.Objects.Transform>(entry.Owner)&&em.GetComponentData<Game.Objects.Transform>(entry.Owner).Equals(entry.Transform)&&
                (!settled||(!em.HasComponent<SaveInstance>(entry.Owner)&&!((IDictionary)updateMap.GetValue(world.GetExistingSystemManaged<PrefabSystem>())).Contains(entry.Asset)))&&
                entry.References.All(p=>NestedReferenceMatches(p.Key,p.Value));
        }
        private bool NetworkCompanionsMatch(NetworkEntry entry,bool sources) {
            if(!entry.DirectBoundDeletion)
                return AreasMatch(entry.Areas,entry.Owner)
                    ? NetworkNonAreaCompanionsMatch(entry,sources)
                    : ReferenceMapBlocked("bound network companion areas differ");
            var companions=CaptureAreaReferenceView(entry.CompanionMap,entry.Owner,networkRestoring);
            if(!networkRestoring&&!NormalizeNetworkDeletionAreas(entry,companions))return false;
            return NetworkNonAreaCompanionsMatch(entry,sources,companions);
        }
        private bool NormalizeNetworkDeletionAreas(NetworkEntry entry,BoundCompanions actual){
            if(entry.Areas.Length!=actual.Areas.Length)return ReferenceMapBlocked("bound network companion area count differs");
            var used=new HashSet<Entity>();
            var normalized=new List<AreaImage>();
            var terrain=world.GetExistingSystemManaged<TerrainSystem>();
            var heightData=terrain!=null?terrain.GetHeightData(false):default;
            foreach(var expected in entry.Areas){
                var samePolygon=actual.Areas.Where(area=>!used.Contains(area.Original)&&
                    (AreaEqual(expected,area.WithLocal(expected.Local))||
                     terrain!=null&&NetworkAreaGroundProjection(expected,area,ref heightData,networkRestoring?entry.Transform:(Game.Objects.Transform?)null))).ToArray();
                if(samePolygon.Length!=1){
                    var sameOwnerArea=actual.Areas.FirstOrDefault(area=>area.Original==expected.Original)??
                        actual.Areas.FirstOrDefault(area=>ReferenceEquals(area.Prefab,expected.Prefab)&&area.Nodes.Length==expected.Nodes.Length);
                    return ReferenceMapBlocked("bound network area geometry or metadata differs: "+expected.Prefab.name+
                        (sameOwnerArea==null?" (original area identity absent)":"; "+AreaGeometry.Explain(expected.Nodes,expected.Local,sameOwnerArea.Nodes,sameOwnerArea.Local)+
                            "; metadata "+expected.Metadata+" / "+sameOwnerArea.Metadata));
                }
                var live=samePolygon[0];
                if(!expected.Local.SequenceEqual(live.Local)){
                    var saved=AreaMovePolicy.SavedPositions(expected.Nodes,expected.Local,entry.Transform.m_Position,entry.Transform.m_Rotation);
                    if(!AreaMovePolicy.RegeneratedCache(expected.Local,live.Local,saved))
                        return ReferenceMapBlocked("bound network area cache is not the native saved projection: "+expected.Prefab.name+
                            "; "+AreaGeometry.Explain(expected.Nodes,expected.Local,live.Nodes,live.Local,saved));
                }
                used.Add(live.Original);
                var comparison=live.WithLocal(expected.Local);
                comparison.Nodes=expected.Nodes;
                normalized.Add(comparison);
            }
            actual.NativeAreas=actual.Areas;
            if(!networkRestoring)entry.AfterAreas=actual.Areas;
            actual.Areas=normalized.ToArray();
            return true;
        }
        private static bool NetworkAreaGroundProjection(AreaImage expected,AreaImage actual,ref TerrainHeightData terrain,Game.Objects.Transform? restoredOwner=null){
            if(expected.Nodes.Length!=actual.Nodes.Length||expected.Local.Length!=actual.Local.Length)return false;
            var metadata=actual.WithLocal(expected.Local);
            metadata.Nodes=expected.Nodes;
            if(!AreaEqual(expected,metadata))return false;
            for(int i=0;i<expected.Nodes.Length;i++){
                var old=expected.Nodes[i];var live=actual.Nodes[i];
                if(old.Equals(live))continue;
                if(expected.Local[i].m_ParentMesh!=-1||actual.Local[i].m_ParentMesh!=-1||
                    old.m_Elevation!=float.MinValue||live.m_Elevation!=float.MinValue||
                    Unity.Mathematics.math.lengthsq(old.m_Position.xz-live.m_Position.xz)>=1e-8f)return false;
                float ground=TerrainUtils.SampleHeight(ref terrain,live.m_Position);
                if(Unity.Mathematics.math.isfinite(ground)&&Unity.Mathematics.math.abs(ground-live.m_Position.y)<1e-4f)continue;
                if(!restoredOwner.HasValue)return false;
                // The rebuilt polygon can retain its exact authored cache while
                // lot grading settles. The native sub-centimeter save threshold
                // only applies to a ground vertex with that unchanged cache.
                if(expected.Local[i].Equals(actual.Local[i])&&Unity.Mathematics.math.abs(old.m_Position.y-live.m_Position.y)<.01f)continue;
                var owner=restoredOwner.Value;
                var authored=owner.m_Position+Unity.Mathematics.math.mul(owner.m_Rotation,expected.Local[i].m_Position);
                if(Unity.Mathematics.math.distancesq(authored,live.m_Position)>=1e-8f)return false;
            }
            return true;
        }
        private bool NetworkNonAreaCompanionsMatch(NetworkEntry entry,bool sources,BoundCompanions areaView=null) {
            if(!AreaCompanionEffect.Matches(entry.Effects,CaptureAreaEffects(entry.Owner)))return ReferenceMapBlocked("bound network companion effects differ");
            // Always derive the after-image from the immutable original capture.
            // Native marker reconnection can finish after the three-frame record gate.
            bool directDeletion=entry.BoundRecord==null&&!entry.Move&&!entry.AreaMove&&entry.EffectEntry==null;
            var expected=networkRestoring||directDeletion?entry.Props:entry.AfterProps??entry.Props;
            bool projectedDeletion=false;
            var actual=CaptureAreaProps(entry.Owner,groundProof:entry.DirectBoundDeletion,nativeNetworkCompanion:entry.DirectBoundDeletion);var mapped=MatchForest(expected,actual);
            string groundRefusal=null;
            if(mapped==null&&entry.DirectBoundDeletion&&(networkRestoring||!world.EntityManager.Exists(entry.Target))){
                expected=ProjectRetainedGroundProps(entry,expected,actual,out groundRefusal);
                if(expected!=null)mapped=MatchForest(expected,actual);
            }
            if(mapped==null)return ReferenceMapBlocked("bound network companion prop placements do not map"+
                (groundRefusal==null?"":"; "+groundRefusal));
            if(!NetworkOwnerValid(entry))return ReferenceMapBlocked("bound network owner or references are unsettled");
            if(entry.DirectBoundDeletion&&mapped.Select(g=>g[0].Local.m_PrefabSubIndex).Distinct().Count()!=mapped.Length)
                return ReferenceMapBlocked("bound network companion props share a source row");
            var referenceMap=EntityReferenceMap.WithOwnerPrefab(new Dictionary<Entity,Entity>(),entry.Owner,entry.OwnerPrefab,world.EntityManager.GetComponentData<PrefabRef>(entry.Owner).m_Prefab);
            if(networkRestoring||entry.AfterNetwork!=null){
                var graph=CaptureAreaNetwork(entry.Owner,networkRestoring,entry.Network.Anchors.Length>0||entry.EffectEntry!=null);
                if(networkRestoring)graph=NetworkRestorationView(entry,graph);
                if(!(networkRestoring?entry.Network:entry.AfterNetwork).TryMap(graph,false,out var links,false,true,networkRestoring&&(entry.BoundRecord!=null||entry.MarkerMove),networkRestoring?NetworkCurveWitness(entry):null))
                    return ReferenceMapBlocked("bound network companion references do not map to the recorded network");
                foreach(var link in links)if(!EntityReferenceMap.Add(referenceMap,link.Key,link.Value))
                    return ReferenceMapBlocked("bound network companion references conflict");
                EntityReferenceMap.CopyDirections(links,referenceMap);
            }
            var areaImages=areaView??(entry.CompanionMap!=null?CaptureAreaReferenceView(entry.CompanionMap,entry.Owner,networkRestoring):null);
            if(entry.CompanionMap!=null&&!MapAreaLanes(entry.CompanionMap,areaImages,referenceMap,false,networkRestoring,!networkRestoring,
                explain:entry.DirectBoundDeletion&&Time.frameCount-networkFrame>=120,
                terrainAreas:areaImages?.NativeAreas))
                return ReferenceMapBlocked("bound network generated area lanes differ");
            if(!networkRestoring&&directDeletion&&!world.EntityManager.Exists(entry.Target)){
                var live=CaptureAreaNetwork(entry.Owner,false,entry.Network.Anchors.Length>0);
                if(!NetworkSettled(live))return ReferenceMapBlocked("retained network entities are still updating");
                if(!NetworkDeletionPolicy.Matches(entry.Network,entry.Target,live))
                    return ReferenceMapBlocked(Time.frameCount-networkFrame>=120
                        ? "retained network graph differs: "+NetworkDeletionPolicy.ExplainMismatch(entry.Network,entry.Target,live)
                        : "retained network graph differs");
                {
                    var removed=new HashSet<Entity>(entry.Network.Items.Where(i=>i.HasLane&&!live.Items.Any(a=>a.Id==i.Id)).Select(i=>i.Id));
                    var retained=new HashSet<Entity>(live.Items.Where(i=>i.HasLane).Select(i=>i.Id).Concat(areaImages?.AreaLanes.Values.SelectMany(g=>g.Items).Where(i=>i.HasLane).Select(i=>i.Id)??Enumerable.Empty<Entity>()));
                    var originalLanes=entry.Network.Items.Concat(entry.CompanionMap?.AreaLanes.Values.SelectMany(g=>g.Items)??Enumerable.Empty<AreaCompanionNetwork.Item>())
                        .Where(i=>i.HasLane&&i.HasCurve).ToLookup(i=>i.Id);
                    var changedCurves=new HashSet<Entity>(live.Items.Concat(areaImages?.AreaLanes.Values.SelectMany(g=>g.Items)??Enumerable.Empty<AreaCompanionNetwork.Item>())
                        .Where(i=>i.HasLane&&i.HasCurve&&originalLanes[i.Id].Any(old=>!old.Curve.Equals(i.Curve))).Select(i=>i.Id));
                    expected=AdaptConnectionImages(expected,mapped,removed,retained,referenceMap,changedCurves);
                    int mismatch=Enumerable.Range(0,expected.Length).Where(i=>!NestedGroupAtIndex(expected[i],mapped[i],
                        NetworkCompanionIndex(entry,expected[i][0],mapped[i][0]),referenceMap)).DefaultIfEmpty(-1).First();
                    if(mismatch>=0) {
                        var e=expected[mismatch][0];var a=mapped[mismatch][0];
                        return ReferenceMapBlocked("retained deletion prop differs: "+e.Prefab.name+
                            " data="+e.Data.Matches(a.Data)+" cache="+e.Local.m_Position+"/"+a.Local.m_Position+
                            " cache rotation="+e.Local.m_Rotation+"/"+a.Local.m_Rotation+
                            " cache index="+e.Local.m_PrefabSubIndex+"/"+a.Local.m_PrefabSubIndex+
                            NestedCompanionDifference(e,a,referenceMap));
                    }
                    projectedDeletion=true;
                }
            }
            if(networkRestoring&&entry.DirectBoundDeletion&&expected.Select((g,i)=>g.Length==mapped[i].Length).All(v=>v))
                expected=AdaptNetworkRebuiltAttachments(expected,mapped,referenceMap);
            if(!AddForestMap(expected,mapped,referenceMap))return ReferenceMapBlocked("bound network retained prop references conflict");
            bool valid=expected.Select((g,i)=>NestedGroupAtIndex(g,mapped[i],NetworkCompanionIndex(entry,g[0],mapped[i][0]),referenceMap)).All(v=>v)&&
                (!sources||(CompanionSourcesValid(entry.Props.SelectMany(GroupSources),actual.SelectMany(GroupSources))&&
                    CompanionSourcesValid(entry.Areas.Select(a=>a.Original),CaptureAreas(entry.Owner).Select(a=>a.Original))&&
                    CompanionSourcesValid(entry.Effects.Select(e=>e.Original),CaptureAreaEffects(entry.Owner).Select(e=>e.Original))));
            if(valid&&projectedDeletion)entry.AfterProps=expected;
            if(!valid&&entry.DirectBoundDeletion){
                int first=Enumerable.Range(0,expected.Length).Where(i=>!NestedGroupAtIndex(expected[i],mapped[i],
                    NetworkCompanionIndex(entry,expected[i][0],mapped[i][0]),referenceMap)).DefaultIfEmpty(-1).First();
                if(first>=0)return ReferenceMapBlocked("bound network retained prop differs: "+expected[first][0].Prefab.name+
                    " (row "+mapped[first][0].Local.m_PrefabSubIndex+")");
                return ReferenceMapBlocked("bound network retained companion entity identity differs");
            }
            return valid;
        }
        private NestedNode[][] ProjectRetainedGroundProps(NetworkEntry entry,NestedNode[][] expected,NestedNode[][] actual,out string refusal){
            refusal="retained prop count differs";
            if(expected.Length!=actual.Length)return null;
            var em=world.EntityManager;
            var terrain=world.GetExistingSystemManaged<TerrainSystem>();
            refusal="terrain data unavailable";
            if(terrain==null)return null;
            var heights=terrain.GetHeightData(false);
            var rows=entry.Asset.GetComponent<ObjectSubObjects>()?.m_SubObjects;
            var ownerPrefab=em.GetComponentData<PrefabRef>(entry.Owner).m_Prefab;
            var projected=new NestedNode[expected.Length][];
            for(int i=0;i<expected.Length;i++){
                var group=expected[i];
                int exact=actual.Count(candidate=>SameNestedPlacement(group[0],candidate[0]));
                if(exact==1){projected[i]=group;continue;}
                var node=group[0];
                refusal=node.Prefab.name+" has ambiguous placement, changed entity identity or nested children";
                var live=actual.SingleOrDefault(candidate=>candidate[0].Original==node.Original);
                if(exact!=0||group.Length!=1||live?.Length!=1)return null;
                var current=live[0];
                var before=node.Data.Transform;var after=current.Data.Transform;
                refusal=node.Prefab.name+" owner, horizontal placement, heading or compiled ground source differs";
                if(node.Owner!=entry.Owner||current.Owner!=entry.Owner||!ReferenceEquals(node.Prefab,current.Prefab)||
                    Unity.Mathematics.math.distancesq(before.m_Position.xz,after.m_Position.xz)>=1e-8f||
                    !PropReplacer.FoliageRebuildPolicy.SameGroundHeading(before.m_Rotation,after.m_Rotation)||
                    ResolveGroundAreaCompanion(rows,current,entry.Transform,ownerPrefab,em.GetComponentData<PrefabRef>(current.Original).m_Prefab)<0)return null;
                refusal=node.Prefab.name+" native terrain placement differs";
                if(!MatchesNetworkGroundPlacement(entry,current,ref heights,allowAuthoredPose:networkRestoring)&&
                    !(networkRestoring&&entry.AfterProps!=null&&entry.AfterProps.Any(saved=>saved.Length==1&&saved[0].Original==node.Original&&
                        SameNestedPlacement(saved[0],current)&&saved[0].Local.m_Position.Equals(current.Local.m_Position)))) {
                    refusal+=" before="+before.m_Position+" live="+after.m_Position+" cache="+current.Local.m_Position+
                        " after deletion="+entry.AfterProps?.FirstOrDefault(saved=>saved[0].Original==node.Original)?[0].Data.Transform.m_Position;
                    return null;
                }
                var local=node.Local;
                local.m_PrefabSubIndex=current.Local.m_PrefabSubIndex;
                refusal=node.Prefab.name+" native local pose or other cache fields differ";
                if(Unity.Mathematics.math.distancesq(local.m_Position.xz,current.Local.m_Position.xz)>=1e-8f||
                    !PropReplacer.FoliageRebuildPolicy.SameGroundHeading(local.m_Rotation,current.Local.m_Rotation))return null;
                local.m_Position=current.Local.m_Position;local.m_Rotation=current.Local.m_Rotation;
                if(!local.Equals(current.Local))return null;
                var copy=node.DetachedCopy();
                copy.Local=local;
                copy.Data=new MainPropData(after,node.Data.Seed,node.Data.Surface,node.Data.Colours,node.Data.CustomColours);
                projected[i]=new[]{copy};
            }
            refusal=null;
            return projected;
        }
        private bool MatchesNetworkGroundPlacement(NetworkEntry entry,NestedNode node,ref TerrainHeightData heights,bool allowAuthoredPose=false){
            var em=world.EntityManager;
            var waterSystem=world.GetExistingSystemManaged<WaterSystem>();
            var ui=world.GetExistingSystemManaged<MW.EditorTools.UI.EditorToolsUISystem>();
            if(waterSystem==null||ui==null)return false;
            var water=waterSystem.GetSurfaceData(out var waterDependency);
            waterDependency.Complete();
            ui.GetGroundPlacementLookups(out var placeables,out var geometry);
            var prefab=em.GetComponentData<PrefabRef>(node.Original).m_Prefab;
            var local=node.Local;
            var authored=new Game.Objects.Transform{
                m_Position=entry.Transform.m_Position+Unity.Mathematics.math.mul(entry.Transform.m_Rotation,local.m_Position),
                m_Rotation=Unity.Mathematics.math.mul(entry.Transform.m_Rotation,local.m_Rotation)
            };
            var actual=node.Data.Transform;
            if(allowAuthoredPose&&PropReplacer.FoliageRebuildPolicy.SamePose(actual.m_Position,actual.m_Rotation,authored.m_Position,authored.m_Rotation))return true;
            var elevation=node.HasElevation?node.Elevation:default;
            bool adjustRotation;
            var fitted=Game.Objects.ObjectUtils.AdjustPosition(authored,ref elevation,prefab,out adjustRotation,ref heights,ref water,ref placeables,ref geometry);
            return PropReplacer.FoliageRebuildPolicy.SamePose(actual.m_Position,actual.m_Rotation,fitted.m_Position,fitted.m_Rotation);
        }
        private static int NetworkCompanionIndex(NetworkEntry entry,NestedNode expected,NestedNode current) =>
            entry.DirectBoundDeletion?current.Local.m_PrefabSubIndex:
                BoundDescriptorIndex.ResolveNative(entry.Asset.GetComponent<ObjectSubObjects>()?.m_SubObjects,expected.Prefab,expected.Local,entry.Transform,expected.Data.Transform);
        private bool BeginNetwork(BulldozeToolSystem tool) {
            var em=world.EntityManager;var points=(NativeList<ControlPoint>)controlPoints.GetValue(tool);
            if(!points.IsCreated)return false;
            var targets=points.AsArray().ToArray().Select(p=>p.m_OriginalEntity).Where(id=>id!=Entity.Null).Distinct().ToArray();
            if(!targets.Any(id=>em.Exists(id)&&(em.HasComponent<Game.Net.Edge>(id)||em.HasComponent<Game.Net.Node>(id)||em.HasComponent<Game.Net.Lane>(id))))return false;
            try {
                if(AutomaticCaptureAllowed?.Invoke()!=true||networkDisabled||Busy||context.DialogBusy||NestedTestRunning)throw new NotSupportedException("Enable recovery and wait for the current operation.");
                if(tool.actualMode!=BulldozeToolSystem.Mode.SubElements&&tool.actualMode!=BulldozeToolSystem.Mode.Everything)throw new NotSupportedException("Use Sub-elements or Everything for bound lanes/networks.");
                Mod.Log.Info("Network control-point originals: "+string.Join(",",targets.Select(t=>t.ToString())));
                if(targets.Length==0||targets.Any(id=>!em.Exists(id)||!em.HasComponent<Game.Common.Owner>(id)))throw new NotSupportedException("Only directly bound network/lane segments are supported; standalone networks, junction-only and generated-lane deletion are unavailable.");
                var owner=em.GetComponentData<Game.Common.Owner>(targets[0]).m_Owner;
                if(targets.Any(id=>em.GetComponentData<Game.Common.Owner>(id).m_Owner!=owner))throw new NotSupportedException("Network control points belong to different owners.");
                if(!em.Exists(owner)||em.HasComponent<Game.Common.Owner>(owner)||!em.HasComponent<PrefabRef>(owner)||!em.HasComponent<Game.Objects.Transform>(owner))throw new NotSupportedException("The segment must belong directly to the edited asset.");
                var asset=world.GetExistingSystemManaged<PrefabSystem>().GetPrefab<PrefabBase>(em.GetComponentData<PrefabRef>(owner));
                if(asset==null||asset.isReadOnly||asset is AssetStampPrefab||asset.components.Any(c=>c is ActivityLocation)||
                    asset.components.Any(c=>(c is ObjectSubNets&&c.GetType()!=typeof(ObjectSubNets))||(c is ObjectSubLanes&&c.GetType()!=typeof(ObjectSubLanes)))||
                    asset.components.Count(c=>c is ObjectSubNets)>1||asset.components.Count(c=>c is ObjectSubLanes)>1)throw new NotSupportedException("Unsupported network asset/component shape.");
                var network=CaptureAreaNetwork(owner);if(!NetworkSettled(network))throw new NotSupportedException("Wait for native network updates to finish.");
                var id=NetworkTargetSelection.Resolve(targets,network);
                if(id==Entity.Null)throw new NotSupportedException("Selection does not resolve to one directly bound segment; multi-segment and junction-only deletion are unavailable.");
                LogMainEntity("network target",id,true);var target=network.Items.SingleOrDefault(i=>i.Id==id);
                if(target==null||!network.RootNets.Contains(id)||!target.HasCurve)throw new NotSupportedException("The segment has no stable editable source curve.");
                var lane=target.Container is NetLanePrefab;var prefab=lane?target.Container:target.Prefab;
                if(target.HasContainer&&!lane)throw new NotSupportedException("Unsupported network editor container.");
                if(!lane&&!(prefab is NetPrefab))throw new NotSupportedException("Network prefab is not serializable by the editor.");
                var entry=new NetworkEntry{Asset=asset,Owner=owner,OwnerPrefab=em.GetComponentData<PrefabRef>(owner).m_Prefab,Target=id,TargetPrefab=prefab,Lane=lane,DirectBoundDeletion=true,Transform=em.GetComponentData<Game.Objects.Transform>(owner),
                    Before=Capture(asset),CompanionMap=CaptureBoundCompanions(owner,true),Network=network,Props=CaptureAreaProps(owner,groundProof:true,nativeNetworkCompanion:true),Areas=CaptureAreas(owner),Effects=CaptureAreaEffects(owner)};
                entry.References=entry.Props.SelectMany(GroupReferences).Concat(entry.Areas.SelectMany(a=>new[]{a.Prefab,a.Container})).Concat(entry.Effects.SelectMany(e=>new[]{e.Prefab,e.Container}))
                    .Concat(network.Items.SelectMany(i=>new[]{i.Prefab,i.Container})).Where(p=>p!=null).Distinct().ToDictionary(p=>p,Capture);
                if(entry.Before.Weight+entry.References.Values.Sum(p=>p.Weight)>250000||!entry.Before.Matches(asset)||!NetworkOwnerValid(entry)||!NetworkCompanionsMatch(entry,true)||!NetworkRowsMatchGraph(entry.Before,network))throw new NotSupportedException("Network/companion source does not match the writable asset or exceeds the capture budget.");
                ClearMain();ClearRecord();ClearStandaloneArea();session.Reset();armed=nestedArmed=nestedForestArmed=lastArmed=false;armedAsset=null;areaCapture=false;
                networkPending=entry;networkFrame=Time.frameCount;networkStable=0;networkLastFrame=-1;networkInApply=true;networkAccepted=networkRestoring=false;
                Status="Capturing bound "+(lane?"lane":"network")+" deletionâ€¦";Mod.Log.Info(Status+" target="+id+" prefab="+prefab.name+" graph="+network.Items.Length);
            }catch(Exception error){FailNetwork("Lane/network Undo unavailable: "+error.Message);if(!(error is NotSupportedException))Mod.Log.Warn(error.ToString());}
            return true;
        }
        private static NestedNode[][] AdaptNetworkRebuiltAttachments(NestedNode[][] expected,NestedNode[][] actual,
            Dictionary<Entity,Entity> map) => expected.Select((group,g)=>group.Select((node,n)=>{
                var projected=node.SpawnAccess.AfterNetworkRebuild(actual[g][n].SpawnAccess,map,(a,at,b,bt)=>
                    Unity.Mathematics.math.distancesq(Colossal.Mathematics.MathUtils.Position(a.m_Bezier,at),
                        Colossal.Mathematics.MathUtils.Position(b.m_Bezier,bt))<0.0001f);
                if(ReferenceEquals(projected,node.SpawnAccess))return node;
                var copy=node.DetachedCopy();copy.SpawnAccess=projected;return copy;
            }).ToArray()).ToArray();
        private static AreaCompanionNetwork NetworkRestorationView(NetworkEntry entry,AreaCompanionNetwork live) {
            if(!entry.DirectBoundDeletion||entry.RollbackOf!=null||!entry.Before.Matches(entry.Asset))return live;
            var projected=entry.Network.ProjectRebuiltPedestrianEdges(live);
            var adjustedEdges=new HashSet<int>(projected.Items.Where(edge=>edge.HasEdge&&
                !edge.Curve.Equals(live.Items.Single(item=>item.Id==edge.Id).Curve)).Select(edge=>edge.Id.Index));
            return entry.Network.ProjectRebuiltPedestrianHeights(projected,adjustedEdges);
        }
        private static Game.Objects.Transform? NetworkCurveWitness(NetworkEntry entry) {
            if(entry.MarkerMove)return entry.Transform;
            // Direct fence/network deletion restoration has the same guarded owner
            // pose and exact source image. Other recovery stages keep their policies.
            return entry.BoundRecord==null&&!entry.Move&&!entry.AreaMove&&entry.EffectEntry==null&&
                entry.TargetPrefab is NetPrefab&&entry.Before.Matches(entry.Asset)?(Game.Objects.Transform?)entry.Transform:null;
        }
        private static T[] NetworkRows<T>(Payload image,string key)=>image.Values.TryGetValue(key,out var rows)?(T[])rows.Materialize():Array.Empty<T>();
        private static bool NetworkRowsMatchGraph(Payload image,AreaCompanionNetwork graph) {
            var roots=graph.Items.Where(i=>i.Owner==graph.Owner&&i.HasEdge&&graph.RootNets.Contains(i.Id)).ToArray();
            var lanes=roots.Where(i=>i.Container is NetLanePrefab).ToArray();var nets=roots.Where(i=>!(i.Container is NetLanePrefab)).ToArray();
            var laneRows=NetworkRows<ObjectSubLaneInfo>(image,"ObjectSubLanes.m_SubLanes");var netRows=NetworkRows<ObjectSubNetInfo>(image,"ObjectSubNets.m_SubNets");
            return laneRows!=null&&netRows!=null&&laneRows.Length==lanes.Length&&netRows.Length==nets.Length&&
                laneRows.All(r=>NetworkDescriptorPolicy.LaneMatches(r,r))&&netRows.All(r=>r!=null&&!ReferenceEquals(r.m_NetPrefab,null)&&AreaNetDescriptorPolicy.Matches(r,r))&&
                NetworkDescriptorPolicy.Set(laneRows.Select(r=>r?.m_LanePrefab).ToArray(),lanes.Select(i=>i.Container as NetLanePrefab).ToArray(),ReferenceEquals)&&
                NetworkDescriptorPolicy.Set(netRows.Select(r=>r?.m_NetPrefab).ToArray(),nets.Select(i=>i.Prefab as NetPrefab).ToArray(),ReferenceEquals);
        }
        private static bool NetworkPayloadRemoval(NetworkEntry entry,Payload after,bool explain=false) {
            bool Refuse(string detail){if(explain)Mod.Log.Info("Bound network source removal refused: "+detail);return false;}
            var before=entry.Before;
            if(!before.Components.Where(c=>!NetworkComponent(c)).SequenceEqual(after.Components.Where(c=>!NetworkComponent(c))))return Refuse("non-network component shape");
            if(before.Components.Where(c=>!NetworkComponent(c)).Any(c=>c.active!=before.Active[Array.IndexOf(before.Components,c)]))return Refuse("non-network component activation");
            foreach(var c in after.Components.Where(NetworkComponent))if(!before.Components.Contains(c)||c.active!=before.Active[Array.IndexOf(before.Components,c)])return Refuse("network component shape or activation");
            var ancillary=before.Fields.Where(f=>!NetworkComponent(f.Owner)&&!NetworkAncillaryMatches(entry,f)).ToArray();
            if(ancillary.Length>0)return Refuse(string.Join(", ",ancillary.Select(f=>f.Owner.GetType().Name+"."+f.Field.Name)));
            if(before.Fields.Where(f=>f.Owner is ObjectSubNets&&f.Field.Name!="m_SubNets").Any(f=>!f.Data.Matches(f.Field.GetValue(f.Owner))))return Refuse("network component residual fields");
            var bn=NetworkRows<ObjectSubNetInfo>(before,"ObjectSubNets.m_SubNets");var an=NetworkRows<ObjectSubNetInfo>(after,"ObjectSubNets.m_SubNets");
            var bl=NetworkRows<ObjectSubLaneInfo>(before,"ObjectSubLanes.m_SubLanes");var al=NetworkRows<ObjectSubLaneInfo>(after,"ObjectSubLanes.m_SubLanes");
            bool tracksRemovedRow=entry.Lane?
                AreaNetDescriptorPolicy.MatchesSet(bn,an)&&NetworkDescriptorPolicy.Removed(bl,al,r=>r!=null&&ReferenceEquals(r.m_LanePrefab,entry.TargetPrefab),NetworkDescriptorPolicy.LaneMatches):
                NetworkDescriptorPolicy.Set(bl,al,NetworkDescriptorPolicy.LaneMatches)&&NetworkDescriptorPolicy.Removed(bn,an,r=>r!=null&&ReferenceEquals(r.m_NetPrefab,entry.TargetPrefab),AreaNetDescriptorPolicy.Matches);
            return tracksRemovedRow||Refuse("expected one matching source row removal, nets "+bn.Length+" -> "+an.Length+", lanes "+bl.Length+" -> "+al.Length);
        }
        private static bool NetworkComponent(ComponentBase c)=>c is ObjectSubNets||c is ObjectSubLanes;
        private static bool NetworkAncillaryMatches(NetworkEntry entry,FieldValue field) {
            if(field.Owner is ObjectSubObjects&&field.Field.Name=="m_SubObjects")return BoundDescriptorIndex.NativeRows(
                (ObjectSubObjectInfo[])field.Data.Materialize(),(ObjectSubObjectInfo[])field.Field.GetValue(field.Owner),
                entry.Props.Select(g=>g[0].Prefab).ToArray(),entry.Props.Select(g=>g[0].Local).ToArray(),entry.Props.Select(g=>g[0].Data.Transform).ToArray(),entry.Transform,
                sourceIndicesProved:entry.DirectBoundDeletion,nativeTreeAges:entry.DirectBoundDeletion?entry.Props.Select(g=>g[0].HasTree
                    ? (float?)Game.Objects.ObjectUtils.CalculateTreeAge(g[0].Tree) : null).ToArray():null);
            if(field.Owner is ObjectSubAreas&&field.Field.Name==nameof(ObjectSubAreas.m_SubAreas)){
                var current=(ObjectSubAreaInfo[])field.Field.GetValue(field.Owner);
                if(field.Data.Matches(current))return true;
                var original=(ObjectSubAreaInfo[])field.Data.Materialize();
                if(!AreaRemovalPolicy.RetainedReferencesMatch(original,current))return false;
                if(entry.DirectBoundDeletion)return NetworkAreaSourcesMatch(entry,current);
                return AreaMovePolicy.Sources(current,entry.Areas.Select(area=>area.Prefab as AreaPrefab).ToArray(),
                    entry.Areas.Select(area=>area.Local).ToArray());
            }
            return AreaAncillaryMatches(field);
        }
        private static bool NetworkAreaSourcesMatch(NetworkEntry entry,ObjectSubAreaInfo[] rows) {
            if(entry.AfterAreas==null||entry.Areas.Length!=rows.Length||entry.AfterAreas.Length!=rows.Length)return false;
            var used=new HashSet<int>();
            var inverse=Unity.Mathematics.math.inverse(entry.Transform.m_Rotation);
            Unity.Mathematics.float3 Relative(Unity.Mathematics.float3 point) =>
                Unity.Mathematics.math.mul(inverse,point-entry.Transform.m_Position);
            foreach(var before in entry.Areas){
                var live=entry.AfterAreas.SingleOrDefault(area=>area.Original==before.Original);
                if(live==null||before.Local.Length!=live.Local.Length)return false;
                var candidates=Enumerable.Range(0,rows.Length).Where(i=>!used.Contains(i)&&
                    ReferenceEquals(rows[i].m_AreaPrefab,before.Prefab)&&rows[i].m_NodePositions.Length==live.Local.Length&&
                    Enumerable.Range(0,live.Local.Length).All(j=>VertexMatches(rows[i],j,before,live))).ToArray();
                if(candidates.Length!=1)return false;
                used.Add(candidates[0]);
            }
            return true;

            bool VertexMatches(ObjectSubAreaInfo row,int index,AreaImage before,AreaImage live){
                var point=row.m_NodePositions[index];
                var cache=live.Local[index];
                if((row.m_ParentMeshes?[index]??-1)!=cache.m_ParentMesh)return false;
                var oldWorld=Relative(before.Nodes[index].m_Position);
                var newWorld=Relative(live.Nodes[index].m_Position);
                var oldCache=before.Local[index].m_Position;
                bool Near(Unity.Mathematics.float3 value)=>Unity.Mathematics.math.distancesq(point,value)<1e-8f;
                if(Near(oldWorld)||Near(newWorld)||Near(cache.m_Position)||Near(oldCache))return true;
                if(cache.m_ParentMesh!=-1||before.Nodes[index].m_Elevation!=float.MinValue||
                    live.Nodes[index].m_Elevation!=float.MinValue||Unity.Mathematics.math.distancesq(point.xz,cache.m_Position.xz)>=1e-8f)return false;
                // SaveInstance can read the polygon during the terrain update.
                // Only accept an intermediate height at the proved same XZ.
                var heights=new[]{oldWorld.y,newWorld.y,oldCache.y,cache.m_Position.y};
                return point.y>=heights.Min()-1e-4f&&point.y<=heights.Max()+1e-4f;
            }
        }
        private bool NetworkSettled(AreaCompanionNetwork graph) {
            var em=world.EntityManager;
            return graph.Items.All(i=>em.Exists(i.Id)&&!em.HasComponent<Temp>(i.Id)&&!em.HasComponent<Game.Common.Created>(i.Id)&&!em.HasComponent<Game.Common.Updated>(i.Id)&&!em.HasComponent<Game.Common.Deleted>(i.Id));
        }
        private bool CanNetworkUndo {
            get{try{
                var e=networkHistory.Latest;if(e==null)return false;
                if(networkDisabled||Busy||context.DialogBusy)return NetworkBlocked("recovery busy, disabled or dialog open");
                if(!NetworkOwnerValid(e))return NetworkBlocked("owner, referenced prefab or pending native update differs");
                if(!NetworkCompanionsMatch(e,true))return NetworkBlocked("recorded retained companion graph or typed values differ");
                var actual=CaptureAreaNetwork(e.Owner);
                if(!NetworkSettled(actual))return NetworkBlocked("retained network graph is still updating");
                if(!e.AfterNetwork.TryMap(actual,true,out _))return NetworkBlocked("recorded after graph: "+e.AfterNetwork.ExplainMismatch(actual,true));
                if(world.EntityManager.Exists(e.Target))return NetworkBlocked("deleted target identity still exists");
                if(!e.After.Matches(e.Asset)){
                    // Late SaveInstance normalization is admissible only under the
                    // same complete deleted-target/retained-live-state proof as capture.
                    var after=Capture(e.Asset);
                    if(!NetworkPayloadRemoval(e,after)||!NetworkRowsMatchGraph(after,actual))return NetworkBlocked("recorded source after-image changed beyond native normalization");
                    AdoptNetworkAncillary(e,after);e.After=after;
                }
                networkBlockReason=null;return true;
            }catch(Exception error){return NetworkBlocked(error.Message);}}
        }
        private static void AdoptNetworkAncillary(NetworkEntry entry,Payload after){
            // Caller has already proved unchanged live companions and exact native
            // source normalization. Never adopt the deleted segment's own list.
            foreach(var key in new[]{"ObjectSubObjects.m_SubObjects","ObjectSubAreas.m_SubAreas","EffectSource.m_Effects",entry.Lane?"ObjectSubNets.m_SubNets":"ObjectSubLanes.m_SubLanes"})
                if((!entry.DirectBoundDeletion||(key!="ObjectSubAreas.m_SubAreas"&&key!="ObjectSubObjects.m_SubObjects"))&&entry.Before.Values.ContainsKey(key)&&after.Values.TryGetValue(key,out var value)){
                    entry.Before.Values[key]=value;foreach(var field in entry.Before.Fields.Where(f=>f.Owner.GetType().Name+"."+f.Field.Name==key))field.Data=value;
                }
        }
        private string networkBlockReason;
        private bool NetworkBlocked(string reason){if(reason!=networkBlockReason){networkBlockReason=reason;Mod.Log.Info("Network Undo blocked: "+reason);}return false;}
        private void EndNetworkApply(){if(!networkInApply)return;networkInApply=false;if(!networkAccepted)FailNetwork("Native lane/network deletion denied; no Undo entry.");}
        private void AlignNetwork(Payload target,NetworkEntry entry) {
            AlignEffectSource(target,entry);
            // Remove absent types first, then insert missing types in target order.
            // Native assets need not list ObjectSubNets before ObjectSubLanes.
            foreach(var type in new[]{typeof(ObjectSubNets),typeof(ObjectSubLanes)}.OrderBy(t=>Array.FindIndex(target.Components,c=>c.GetType()==t))) {
                var expected=target.Components.SingleOrDefault(c=>c.GetType()==type);var current=entry.Asset.components.SingleOrDefault(c=>c.GetType()==type);
                if(ReferenceEquals(expected,null)){if(current is ObjectSubNets)ApplyPrefabsSystem.RemoveComponent<ObjectSubNets>(entry.Asset);else if(current is ObjectSubLanes)ApplyPrefabsSystem.RemoveComponent<ObjectSubLanes>(entry.Asset);continue;}
                if(current==null){current=type==typeof(ObjectSubNets)?(ComponentBase)entry.Asset.AddComponent<ObjectSubNets>():entry.Asset.AddComponent<ObjectSubLanes>();
                    entry.Asset.components.Remove(current);entry.Asset.components.Insert(Math.Min(Array.IndexOf(target.Components,expected),entry.Asset.components.Count),current);
                    foreach(var image in new[]{entry.Before,entry.After}){for(int i=0;i<image.Components.Length;i++)if(ReferenceEquals(image.Components[i],expected))image.Components[i]=current;foreach(var field in image.Fields.Where(f=>ReferenceEquals(f.Owner,expected)))field.Owner=current;}
                }else if(!ReferenceEquals(current,expected))throw new InvalidOperationException("Network component identity changed.");
            }
            if(!target.Shape(entry.Asset))throw new InvalidOperationException("Network component order changed.");
        }
        private void UndoNetwork() {
            if(!CanNetworkUndo)return;StartBoundRestoration(networkHistory.Latest);
        }
        private void StartBoundRestoration(NetworkEntry entry,bool repairRead=false) {
            BeginBikeUndo(entry);
            using var preparationTiming=ObserveBikeRestore(entry,"undo-prepare");
            retainedReferenceRefusal=null;
            var prepared=TimeBikeRestore(entry,"prepare-before",()=>entry.Before.Prepare());var rollback=TimeBikeRestore(entry,"prepare-rollback",()=>entry.After.Prepare());entry.RestoreFrom=TimeBikeRestore(entry,"capture-network",()=>CaptureAreaNetwork(entry.Owner,repairRead,(entry.Network.Anchors.Length>0||entry.EffectEntry!=null)));
            if(entry.EffectEntry==null&&!entry.AreaMove){
                using var alignmentTiming=ObserveBikeRestore(entry,"align-source-roots");
                var originalProps=entry.Props;
                // Materialize the same immutable source image once for the entire
                // forest. Each root still resolves uniquely against the full rows.
                var targetRows=NetworkRows<ObjectSubObjectInfo>(entry.Before,"ObjectSubObjects.m_SubObjects");
                entry.Props=entry.Props.Select(group=>group.Select((node,index)=>{
                    if(index!=0||(entry.DirectBoundDeletion&&node.GroundSourceProved))return node;var copy=node.DetachedCopy();
                    // The target source may differ from the currently installed after-source
                    // for a moved root, so read the prepared target payload's rows.
                    copy.Local=BoundDescriptorIndex.ForNativeSource(targetRows,copy.Prefab,copy.Local,entry.Transform,copy.Data.Transform);return copy;
                }).ToArray()).ToArray();
                AlignSpawnAnchorExpectations(entry,originalProps);
            }
            entry.PropRestore=new Record{Area=true,FollowNativeOwner=entry.DirectBoundDeletion,Asset=entry.Asset,Owner=entry.Owner,OwnerPrefab=entry.OwnerPrefab,ReferenceNetwork=entry.Network,ReferenceRebuiltObjects=(entry.BoundRecord!=null||entry.MarkerMove),ReferenceMarkerOwner=NetworkCurveWitness(entry),ReferenceAreas=entry.CompanionMap,DirectNetworkRestore=entry.DirectBoundDeletion?entry:null,ForestBefore=entry.Props,ForestFrom=TimeBikeRestore(entry,"capture-retained-props",()=>CaptureAreaProps(entry.Owner,groundProof:entry.DirectBoundDeletion,nativeNetworkCompanion:entry.DirectBoundDeletion)),Nested=entry.Props.FirstOrDefault(),NestedReferences=entry.References};
            nestedSeedsRestored=false;restoringUndo=true;restoreFrame=Time.frameCount;
            networkPending=entry;networkRestoring=true;networkFrame=Time.frameCount;networkStable=0;networkLastFrame=-1;
            try {
                if(entry.BoundRecord?.Last==true)AlignLast(entry.Before,entry.Asset);
                AlignNetwork(entry.Before,entry);entry.Before.Apply(prepared);
                if(!entry.Before.Matches(entry.Asset))throw new InvalidOperationException("Restored lane/network source differs.");
                entry.PropRestore.ReferenceMarkerOwner=NetworkCurveWitness(entry);
                world.GetExistingSystemManaged<PrefabSystem>().UpdatePrefab(entry.Asset,Entity.Null);entry.Asset.asset?.MarkDirty();
                Status=entry.MarkerMove?(entry.TargetPrefab?.name=="BikeRack01"?"Restoring bound bike rack move…":"Restoring bound marker move…"):entry.BoundRecord!=null?"Restoring bound spawn/access deletionâ€¦":entry.EffectEntry!=null?"Restoring bound effect "+(entry.EffectEntry.Move?"move":"deletion")+"â€¦":entry.AreaMove?"Restoring bound area/surface editâ€¦":entry.Move?"Restoring bound prop moveâ€¦":"Restoring bound "+(entry.Lane?"lane":"network")+"â€¦";Mod.Log.Info(Status);
            }catch(Exception error){
                try{if(entry.BoundRecord?.Last==true)AlignLast(entry.After,entry.Asset);AlignNetwork(entry.After,entry);entry.After.Apply(rollback);world.GetExistingSystemManaged<PrefabSystem>().UpdatePrefab(entry.Asset,Entity.Null);}catch(Exception rollbackError){Mod.Log.Warn("Network source rollback failed: "+rollbackError.Message);}
                FailNetwork("Lane/network Undo failed; reload the disposable editor session without saving: "+error.Message);
            }
        }
        private void TickNetworkRecovery() {
            if(!context.EditorAvailable){ClearNetwork();return;}
            if(networkPending==null){
                if(networkHistory.Latest!=null&&!NetworkOwnerValid(networkHistory.Latest,false)){
                    Mod.Log.Info("Network Undo entry cleared: owner identity, transform, referenced prefab or editor context changed; inspector="+(Root?.name??"none")+" asset="+networkHistory.Latest.Asset.name);
                    networkHistory.Clear();
                }
                return;
            }
            if(networkInApply)return;var entry=networkPending;using var tickTiming=ObserveBikeRestore(entry,"restore-tick");var em=world.EntityManager;bool valid=false;string reason="owner, pending native edit, or companion graph differs";
            try {
                if(networkRestoring&&entry.AreaMove&&NetworkOwnerValid(entry)&&(!entry.Props.Any()||nestedSeedsRestored||RestoreForestValues(entry.PropRestore)))RestoreAreaMoveCaches(entry);
                // LocalCurveCache may be nonfinite after native reconstruction.
                // Companion reads must reach the existing complete graph proof
                // and finite-cache repair below before demanding strict caches.
                if(!NetworkOwnerValid(entry))reason="owner or native prefab finalization is pending";
                else if(networkRestoring&&entry.Props.Length>0&&!nestedSeedsRestored&&!RestoreForestValues(entry.PropRestore))reason="retained prop/reference preflight did not validate";
                else if(!NetworkCompanionsMatch(entry,true))reason="retained area/effect/prop companions did not validate";
                else {
                    var actual=CaptureAreaNetwork(entry.Owner,networkRestoring,(entry.Network.Anchors.Length>0||entry.EffectEntry!=null));
                    if(!NetworkSettled(actual))throw new NotSupportedException("Native network graph is updating.");
                    reason="network graph or source descriptors differ";
                    if(networkRestoring) {
                        bool source=entry.Before.Matches(entry.Asset);
                        var comparison=NetworkRestorationView(entry,actual);
                        bool mapped=entry.Network.TryMap(comparison,false,out var map,false,true,(entry.BoundRecord!=null||entry.MarkerMove),NetworkCurveWitness(entry));
                        var badCache=mapped?entry.Network.Items.FirstOrDefault(i=>i.HasLocal&&!AreaCompanionNetwork.CanRestoreLocal(i.Local,actual.Items.Single(a=>a.Id==map[i.Id]).Local)):null;
                        bool contained=CompanionSourcesValid(entry.RestoreFrom.Items.Select(i=>i.Id),actual.Items.Select(i=>i.Id));
                        bool explain=Time.frameCount-networkFrame>=120;
                        if(!source)reason="source fields differ: "+string.Join(",",entry.Before.Fields.Where(f=>!f.Data.Matches(f.Field.GetValue(f.Owner))).Select(f=>f.Owner.GetType().Name+"."+f.Field.Name));
                        else if(!mapped)reason=explain?"restoration preflight: "+entry.Network.ExplainMismatch(comparison,false,false,true,(entry.BoundRecord!=null||entry.MarkerMove),NetworkCurveWitness(entry)):"restoration topology/typed mapping differs";
                        else if(badCache!=null)reason=explain?"finite local cache differs: expected "+AreaCompanionNetwork.Describe(badCache)+" actual "+AreaCompanionNetwork.Describe(actual.Items.Single(a=>a.Id==map[badCache.Id])):"finite local cache differs";
                        else if(!contained)reason="surviving original entity is outside the regenerated graph";
                        if(source&&mapped&&badCache==null&&contained) {
                            if(!RepairNetworkCaches(entry,actual,map))throw new NotSupportedException("Complete network/area cache repair preflight differs.");
                            var final=CaptureAreaNetwork(entry.Owner,false,(entry.Network.Anchors.Length>0||entry.EffectEntry!=null));var finalComparison=NetworkRestorationView(entry,final);bool networkExact=entry.Network.TryMap(finalComparison,true,out _,true,true,(entry.BoundRecord!=null||entry.MarkerMove),NetworkCurveWitness(entry));valid=networkExact&&(!entry.AreaMove||AreaMoveRestored(entry.AreaMoveEntry))&&(entry.EffectEntry==null||EffectBoundRestored(entry.EffectEntry));
                            if(!valid&&explain)reason=networkExact?"restored area geometry/metadata or its generated companions differ":"strict final graph: "+entry.Network.ExplainMismatch(finalComparison,true,true,true,(entry.BoundRecord!=null||entry.MarkerMove),NetworkCurveWitness(entry));
                        }
                    }else if(em.Exists(entry.Target)) reason="deleted network target identity still exists";
                    else if(!NetworkDeletionPolicy.Matches(entry.Network,entry.Target,actual)) {
                        reason=Time.frameCount-networkFrame>=120?"deletion graph: "+NetworkDeletionPolicy.ExplainMismatch(entry.Network,entry.Target,actual):"retained deletion graph differs";
                    }else {
                        var after=Capture(entry.Asset);
                        if(!NetworkPayloadRemoval(entry,after,Time.frameCount-networkFrame>=120))reason="deleted network source row or ancillary fields differ";
                        else if(!NetworkRowsMatchGraph(after,actual))reason="remaining network source rows do not match the live graph";
                        else {
                            if(entry.After==null||!entry.After.Matches(entry.Asset)){entry.After=after;entry.AfterNetwork=actual;networkStable=0;}
                            valid=entry.AfterNetwork.TryMap(actual,true,out _);
                            if(!valid)reason="recorded deletion after-graph has not settled";
                        }
                    }
                }
            }catch(NotSupportedException error){valid=false;reason=error.Message;}
            catch(Exception error){if(networkPending?.EffectEntry!=null){FailNetwork("Effect recovery failed; reload without saving: "+error.Message);return;}else if(networkPending?.AreaMove==true){FailNetwork("Area move recovery failed; reload without saving: "+error.Message);return;}FailNetwork("Lane/network recovery failed; reload without saving: "+error.Message);Mod.Log.Warn(error.ToString());return;}
            if(!valid)networkStable=0;else if(networkLastFrame!=Time.frameCount){networkLastFrame=Time.frameCount;networkStable++;}
            if(networkStable>=3) {
                if(networkRestoring&&entry.RollbackOf!=null){
                    networkHistory.Clear();networkPending=null;networkRestoring=false;networkStable=0;
                    Status="Fence Undo failed; the recorded deleted-fence state and companions were recovered. Prop Undo is available for new actions.";Mod.Log.Warn(Status);return;
                }
                if(networkRestoring){bool consumed=entry.BoundRecord!=null?CompleteSpawnDeletion(entry):entry.EffectEntry!=null?effectHistory.Undo(e=>ReferenceEquals(e.BoundBefore,entry)):entry.AreaMove?areaMoveHistory.Undo(e=>ReferenceEquals(e.BoundBefore,entry)):entry.Move?moveHistory.Undo(e=>ReferenceEquals(e.BoundBefore,entry)):networkHistory.Undo(e=>ReferenceEquals(e,entry));if(!consumed){FailNetwork("Recovery slot changed; reload without saving.");return;}Status=entry.MarkerMove?(entry.TargetPrefab?.name=="BikeRack01"?"Undid bound bike rack move; source, graph and companions verified.":"Undid bound marker move; source, graph and companions verified."):entry.BoundRecord!=null?"Undid bound spawn/access deletion; source, graph and companions verified.":entry.EffectEntry!=null?"Undid bound effect "+(entry.EffectEntry.Move?"move":"deletion")+"; source, placement and companions verified.":entry.AreaMove?"Undid bound area/surface edit; source, geometry and companions verified.":entry.Move?"Undid bound prop move; source, graph and companions verified.":"Undid bound "+(entry.Lane?"lane":"network")+" deletion; graph and companions verified.";}
                else{
                    // Only ancillary lists proved unchanged in the complete live
                    // graph may adopt SaveInstance's normalized representation.
                    // The deleted segment's source list stays in its before-image.
                    AdoptNetworkAncillary(entry,entry.After);
                    networkHistory.Record(entry);Status="Bound "+(entry.Lane?"lane":"network")+" deletion ready to Undo.";
                }
                Mod.Log.Info(Status+" asset="+entry.Asset.name);tickTiming?.Dispose();FinishBikeObservation("completed",entry);networkPending=null;networkRestoring=false;networkStable=0;
            }else if(Time.frameCount-networkFrame>120){var kind=entry.BoundRecord!=null?"Bound spawn/access":entry.EffectEntry!=null?"Bound effect":entry.AreaMove?"Bound area/surface move":entry.Move?"Bound prop move":"Lane/network";Mod.Log.Info(kind+" validation timeout: "+reason+" target="+entry.Target+" source="+entry.Asset.name);FailNetwork(networkRestoring?kind+" Undo did not validate; reload the disposable editor session without saving.":kind+" deletion did not validate; no Undo entry recorded.");}
        }
    }
}
