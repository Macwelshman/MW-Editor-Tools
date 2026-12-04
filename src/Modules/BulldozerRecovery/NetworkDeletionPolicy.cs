using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;

namespace MW.EditorTools.Modules.BulldozerRecovery {
    // A deletion may remove the selected edge, its generated descendants and
    // newly orphaned endpoints. Every retained value and link remains exact.
    internal static class NetworkDeletionPolicy {
        internal static bool Matches(AreaCompanionNetwork before, Entity target, AreaCompanionNetwork after) => Matches(before,target,after,false,out _);
        internal static string ExplainMismatch(AreaCompanionNetwork before,Entity target,AreaCompanionNetwork after) {
            return Matches(before,target,after,true,out var reason)?"matched":reason;
        }
        private static bool Refused(out string reason,string value) {reason=value;return false;}
        private static bool Matches(AreaCompanionNetwork before, Entity target, AreaCompanionNetwork after,bool explain,out string reason) {
            reason=null;
            if(before==null||after==null||before.Owner!=after.Owner||!before.Items.Any(i=>i.Id==target&&i.HasEdge)||
                after.Items.Any(i=>i.Id==target)||before.Items.Select(i=>i.Id).Distinct().Count()!=before.Items.Length||after.Items.Select(i=>i.Id).Distinct().Count()!=after.Items.Length)return Refused(out reason,"invalid owner, target or duplicate network identity");
            var old=before.Items.ToDictionary(i=>i.Id);
            if(after.Items.Any(i=>!old.ContainsKey(i.Id)))return Refused(out reason,"unexpected new retained network identity");
            var allowed=new HashSet<Entity>{target};
            bool changed;
            do {
                changed=false;
                foreach(var item in before.Items)
                    if(allowed.Contains(item.Owner)||(item.HasLane&&new[]{item.Lane.m_StartNode,item.Lane.m_MiddleNode,item.Lane.m_EndNode}
                        .Any(p=>allowed.Any(id=>id.Index==p.GetOwnerIndex()))))changed|=allowed.Add(item.Id);
            }while(changed);
            var edge=old[target].Edge;
            foreach(var endpoint in new[]{edge.m_Start,edge.m_End}) {
                if(!old.TryGetValue(endpoint,out var node)||!node.HasNode)continue;
                if(!before.Items.Any(i=>!allowed.Contains(i.Id)&&((i.HasEdge&&(i.Edge.m_Start==endpoint||i.Edge.m_End==endpoint))||
                    (i.HasLane&&new[]{i.Lane.m_StartNode,i.Lane.m_MiddleNode,i.Lane.m_EndNode}.Any(p=>p.GetOwnerIndex()==endpoint.Index)))))allowed.Add(endpoint);
            }
            var survivors=after.Items.ToDictionary(i=>i.Id);
            var live=new HashSet<Entity>(survivors.Keys);
            if(before.Items.Any(i=>!live.Contains(i.Id)&&!allowed.Contains(i.Id)))return Refused(out reason,"unrelated network companion removed");
            var expected=new AreaCompanionNetwork{Owner=before.Owner,ConnectedRoad=before.ConnectedRoad,Anchors=before.Anchors.Where(a=>after.Anchors.Any(b=>b.Id==a.Id)).ToArray(),RootNets=before.RootNets.Where(live.Contains).ToArray(),
                RootLanes=before.RootLanes.Where(l=>live.Contains(l.m_SubLane)).ToArray(),Items=before.Items.Where(i=>live.Contains(i.Id)).Select(i=>{
                    // Preserve every captured typed lane field. Only links to the
                    // proved deleted target/descendants/orphan endpoints are pruned.
                    var retained=i.DetachedCopy();
                    var current=survivors[i.Id];
                    if(i.HasNode&&(i.Id==edge.m_Start||i.Id==edge.m_End)&&CanProjectTerminalHeading(current,survivors))
                        retained.Node.m_Rotation=current.Node.m_Rotation;
                    if(TerminalPedestrianLaneExtends(i,current,edge,survivors))
                        retained.Curve=current.Curve;
                    retained.Connections=i.Connections.Where(live.Contains).ToArray();
                    retained.SubNets=i.SubNets.Where(live.Contains).ToArray();
                    retained.SubLanes=i.SubLanes.Where(l=>live.Contains(l.m_SubLane)).ToArray();
                    return retained;
                }).ToArray()};
            if(!expected.TryMap(after,true,out var map))return Refused(out reason,explain?expected.ExplainMismatch(after,true):"retained network typed data or links differ");
            if(map.Any(pair=>pair.Key!=pair.Value))return Refused(out reason,"retained network identity remapped");
            return true;
        }
        private static bool CanProjectTerminalHeading(AreaCompanionNetwork.Item node,Dictionary<Entity,AreaCompanionNetwork.Item> after) {
            if(!node.HasNode||node.Connections.Length!=1)return false;
            if(!after.TryGetValue(node.Connections[0],out var edge)||!edge.HasEdge||!edge.HasCurve||edge.Owner!=node.Owner)return false;
            var curve=edge.Curve.m_Bezier;
            float3 tangent;
            if(edge.Edge.m_Start==node.Id)tangent=curve.b-curve.a;
            else if(edge.Edge.m_End==node.Id)tangent=curve.c-curve.d;
            else return false;
            var rotation=node.Node.m_Rotation.value;
            if(!math.all(math.isfinite(rotation))||math.abs(math.lengthsq(rotation)-1)>1e-5f||
                math.abs(rotation.x)>1e-5f||math.abs(rotation.z)>1e-5f)return false;
            var heading=math.mul(node.Node.m_Rotation,new float3(0,0,1));
            return math.abs(math.dot(heading.xz,math.normalizesafe(tangent.xz)))>=0.99999f;
        }
        // Removing a neighboring path can extend a native pedestrian lane to the
        // newly exposed terminal. Compare only the straight extension of that lane.
        private static bool TerminalPedestrianLaneExtends(AreaCompanionNetwork.Item before,
            AreaCompanionNetwork.Item after,Game.Net.Edge removed,Dictionary<Entity,AreaCompanionNetwork.Item> live) {
            if(!before.HasPedestrian||!after.HasPedestrian||!before.HasLane||!after.HasLane||
                !before.HasCurve||!after.HasCurve||before.HasLocal||after.HasLocal||before.Owner!=after.Owner||
                !live.TryGetValue(before.Owner,out var edge)||!edge.HasEdge||!edge.HasCurve)return false;
            var old=before.Curve.m_Bezier;
            var current=after.Curve.m_Bezier;
            bool Extends(Entity endpoint,float3 fixedDelta,float3 fixedEnd,float3 end,float3 delta,float3 innerNear,float3 innerFar) {
                if((endpoint!=removed.m_Start&&endpoint!=removed.m_End)||!live.TryGetValue(endpoint,out var node)||
                    !node.HasNode||node.Connections.Length!=1||node.Connections[0]!=edge.Id)return false;
                var direction=math.normalizesafe((end-fixedEnd).xz);
                var extension=math.length(delta.xz);
                return math.distance(end,node.Node.m_Position)<0.002f&&math.length(fixedDelta)<0.0002f&&
                    math.length(innerNear-delta/3)<0.002f&&math.length(innerFar-delta*2/3)<0.002f&&
                    math.dot(direction,math.normalizesafe(delta.xz))>=0.99999f&&
                    math.abs(after.Curve.m_Length-before.Curve.m_Length-extension)<0.002f;
            }
            var a=current.a-old.a;var b=current.b-old.b;var c=current.c-old.c;var d=current.d-old.d;
            return Extends(edge.Edge.m_End,a,current.a,current.d,d,b,c)||Extends(edge.Edge.m_Start,d,current.d,current.a,a,c,b)||
                Extends(edge.Edge.m_Start,a,current.a,current.d,d,b,c)||Extends(edge.Edge.m_End,d,current.d,current.a,a,c,b);
        }
    }
}
