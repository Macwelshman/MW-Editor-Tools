using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;
namespace MW.EditorTools.Modules.BulldozerRecovery {
    internal sealed partial class BulldozerTrace {
        private Dictionary<Entity,AreaCompanionNetwork> CaptureAreaLaneImages(AreaImage[] areas,bool allowInvalidLocal=false){
            var em=world.EntityManager;var result=new Dictionary<Entity,AreaCompanionNetwork>();
            foreach(var area in areas)if(em.HasBuffer<Game.Net.SubLane>(area.Original)&&em.GetBuffer<Game.Net.SubLane>(area.Original,true).Length>0)
                result.Add(area.Original,CaptureAreaNetwork(area.Original,allowInvalidLocal,objectAnchors:false));
            return result;
        }
        private bool MapAreaLanes(BoundCompanions expected,BoundCompanions actual,Dictionary<Entity,Entity> map,bool seeds,bool nativeRestoration=false,bool strictLocal=true,bool explain=false,AreaImage[] terrainAreas=null){
            if(expected.AreaLanes.Count!=actual.AreaLanes.Count)return false;
            foreach(var pair in expected.AreaLanes){
                var source=expected.Areas.Single(a=>a.Original==pair.Key);
                var matches=actual.Areas.Where(a=>AreaEqual(source,a)).ToArray();
                if(matches.Length!=1||!actual.AreaLanes.TryGetValue(matches[0].Original,out var graph))return false;
                var comparison=terrainAreas==null?graph:ProjectGeneratedAreaLaneHeights(pair.Value,graph,source,
                    terrainAreas.Single(area=>area.Original==matches[0].Original),nativeRestoration);
                if(!pair.Value.TryMap(comparison,seeds,out var lanes,strictLocal,nativeRestoration)){
                    if(explain){
                        var unchanged=new HashSet<Entity>(graph.Items.Select(item=>item.Id));
                        var prior=new HashSet<Entity>(pair.Value.Items.Select(item=>item.Id));
                        Mod.Log.Info("Generated lanes for "+source.Prefab.name+" before="+prior.Count+" after="+unchanged.Count+
                            " removed="+string.Join("; ",pair.Value.Items.Where(item=>!unchanged.Contains(item.Id)).Take(6).Select(DescribeGeneratedLane))+
                            " added="+string.Join("; ",graph.Items.Where(item=>!prior.Contains(item.Id)).Take(6).Select(DescribeGeneratedLane))+
                            " reason="+pair.Value.ExplainMismatch(comparison,seeds,strictLocal,nativeRestoration));
                    }
                    return false;
                }
                if(nativeRestoration&&!NetworkSettled(graph))return false;
                if(nativeRestoration&&pair.Value.Items.Any(i=>i.HasLocal&&!AreaCompanionNetwork.CanRestoreLocal(i.Local,graph.Items.Single(a=>a.Id==lanes[i.Id]).Local)))return false;
                if(!CompanionSourcesValid(pair.Value.Items.Select(i=>i.Id),graph.Items.Select(i=>i.Id)))return false;
                foreach(var lane in lanes)if(!EntityReferenceMap.Add(map,lane.Key,lane.Value))return false;
            }
            return true;
        }
        private static AreaCompanionNetwork ProjectGeneratedAreaLaneHeights(AreaCompanionNetwork before,AreaCompanionNetwork after,
            AreaImage source,AreaImage resampled,bool nativeRestoration){
            if(source.Nodes.Length!=resampled.Nodes.Length||(!nativeRestoration&&before.Owner!=after.Owner))return after;
            var shifts=source.Nodes.Select((node,i)=>resampled.Nodes[i].m_Position.y-node.m_Position.y).ToArray();
            float low=math.min(0,shifts.Min()),high=math.max(0,shifts.Max());
            if(low==0&&high==0)return after;
            var original=before.Items.ToDictionary(item=>item.Id);
            bool Generated(AreaCompanionNetwork.Item item)=>item.HasLane&&!item.HasNode&&!item.HasEdge&&!item.HasLocal&&
                item.HasConnection&&item.HasSecondary&&item.HasCurve;
            bool PointMatches(float3 a,float3 b)=>math.lengthsq(a.xz-b.xz)<1e-8f&&
                b.y-a.y>=low-1e-4f&&b.y-a.y<=high+1e-4f;
            var items=after.Items.Select(live=>{
                if(!Generated(live)||live.Owner!=after.Owner)return live;
                bool Matches(AreaCompanionNetwork.Item old){
                    if(!Generated(old)||old.Owner!=before.Owner||!ReferenceEquals(old.Prefab,live.Prefab))return false;
                    var a=old.Curve.m_Bezier;var b=live.Curve.m_Bezier;
                    return PointMatches(a.a,b.a)&&PointMatches(a.b,b.b)&&PointMatches(a.c,b.c)&&PointMatches(a.d,b.d)&&
                        math.isfinite(old.Curve.m_Length)&&math.isfinite(live.Curve.m_Length)&&
                        math.abs(old.Curve.m_Length-live.Curve.m_Length)<=2*(high-low)+1e-4f;
                }
                AreaCompanionNetwork.Item expected;
                if(nativeRestoration){
                    var candidates=before.Items.Where(Matches).ToArray();
                    if(candidates.Length!=1)return live;
                    expected=candidates[0];
                }else if(!original.TryGetValue(live.Id,out expected)||!Matches(expected))return live;
                // Match only the derived heights against the old geometry. The
                // strict graph comparison still checks lane identity and fields.
                var copy=live.DetachedCopy();copy.Curve=expected.Curve;return copy;
            }).ToArray();
            return new AreaCompanionNetwork{Owner=after.Owner,ConnectedRoad=after.ConnectedRoad,Anchors=after.Anchors,
                Items=items,RootNets=after.RootNets,RootLanes=after.RootLanes};
        }
        private static string DescribeGeneratedLane(AreaCompanionNetwork.Item item)=>
            AreaCompanionNetwork.Describe(item)+(item.HasLane?" endpoints="+item.Lane.m_StartNode.GetOwnerIndex()+
                "/"+item.Lane.m_MiddleNode.GetOwnerIndex()+"/"+item.Lane.m_EndNode.GetOwnerIndex():"");
        private NestedNode[][] AdaptDeletedAreaConnections(NestedNode[][] before,NestedNode[][] actual,BoundCompanions current,Dictionary<Entity,Entity> map){
            if(!areaCapture||!boundBefore.AreaLanes.TryGetValue(deletedArea,out var deleted))return before;
            var removed=new HashSet<Entity>(deleted.Items.Where(i=>i.HasLane).Select(i=>i.Id));
            var retained=new HashSet<Entity>(current.AreaLanes.Values.SelectMany(g=>g.Items).Where(i=>i.HasLane).Select(i=>i.Id));
            return AdaptConnectionImages(before,actual,removed,retained,map);
        }
        private static NestedNode[][] AdaptConnectionImages(NestedNode[][] before,NestedNode[][] actual,HashSet<Entity> removed,HashSet<Entity> retained,Dictionary<Entity,Entity> map,HashSet<Entity> regeneratedCurves=null){
            return before.Select((group,g)=>group.Select((node,n)=>{
                if(node.SpawnAccess.Matches(actual[g][n].SpawnAccess,map))return node;
                var image=node.SpawnAccess.AfterAreaDeletion(actual[g][n].SpawnAccess,removed,retained,map,regeneratedCurves,
                    (old,oldT,live,liveT)=>Unity.Mathematics.math.distancesq(
                        Colossal.Mathematics.MathUtils.Position(old.m_Bezier,oldT),
                        Colossal.Mathematics.MathUtils.Position(live.m_Bezier,liveT))<0.0001f);
                if(image==null)return node;
                var copy=node.DetachedCopy();copy.SpawnAccess=image;return copy;
            }).ToArray()).ToArray();
        }
    }
}
