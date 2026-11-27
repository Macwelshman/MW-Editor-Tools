using Game;
using Game.Common;
using Game.Prefabs;
using Game.Rendering;
using System.Collections.Generic;
using Unity.Entities;

namespace MW.EditorTools.Modules.PropReplacer {
 // Isolated from recovery patches; submit the refresh at its native consumer.
 public sealed partial class SurfaceRenderSystem : GameSystemBase {
  private PropReplacerSystem replacer;
  private readonly HashSet<Entity> overlayRefresh=new HashSet<Entity>();
  internal void Initialize(PropReplacerSystem value){
   replacer=value;value.QueueAreaOverlayRefresh=overlayRefresh.UnionWith;Enabled=true;value.SetSurfaceRenderer(true);
  }
  internal void Release(){
   if(replacer!=null){replacer.SetSurfaceRenderer(false);replacer.QueueAreaOverlayRefresh=null;}
   overlayRefresh.Clear();replacer=null;Enabled=false;
  }
  protected override void OnUpdate(){
   replacer?.FlushSurfaceRender();
   if(overlayRefresh.Count==0)return;
   var areas=World.GetExistingSystemManaged<AreaBufferSystem>();
   var em=EntityManager;
   foreach(var id in overlayRefresh){
    if(!em.Exists(id)||em.HasComponent<Deleted>(id)||!em.HasComponent<Game.Areas.Space>(id)||!em.HasComponent<PrefabRef>(id))continue;
    var prefab=em.GetComponentData<PrefabRef>(id).m_Prefab;
    if(!em.HasComponent<AreaGeometryData>(prefab))continue;
    if(!em.HasComponent<BatchesUpdated>(id))em.AddComponent<BatchesUpdated>(id);
    areas?.SetAreaTypeDirty(em.GetComponentData<AreaGeometryData>(prefab).m_Type);
   }
   overlayRefresh.Clear();
  }
 }
}
