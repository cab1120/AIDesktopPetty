using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Collections.Generic;
namespace Daps15 {
 // Spring's AfterOpaque contact effect multiplies areas already shaded with
 // the face SDF and the local hair mask. Recover part of the original colour
 // only on visible character fragments. The Spring pen and grading run later.
 public sealed class TownContact : ScriptableRenderPass, System.IDisposable {
  struct Part { public Renderer r; public Material m; public int index, pass; }
  readonly List<Part> parts=new List<Part>();
  readonly D15Light owner;
  readonly Plane[] planes=new Plane[6];
  public bool active=true;
  public int executions;
  public TownContact(D15Light model){
   owner=model;
   renderPassEvent=(RenderPassEvent)((int)RenderPassEvent.AfterRenderingOpaques+1);
   foreach(var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
    var set=r.sharedMaterials;
    for(int i=0;i<set.Length;i++){
     var m=set[i]; if(!m||m.shader.name!="Daps15/InkCotton")continue;
     int id=Mathf.RoundToInt(m.GetFloat("_Finish"));
     // Skin above the neckline, fringe, bow, white cotton and eye layers.
     if(id!=1&&id!=2&&id!=3&&id!=6&&id!=10&&m.GetFloat("_Look")<6)continue;
     int pass=m.FindPass("SpringContact");
     if(pass>=0)parts.Add(new Part{r=r,m=m,index=i,pass=pass});
    }
   }
   RenderPipelineManager.beginCameraRendering+=Schedule;
  }
  public void Dispose(){RenderPipelineManager.beginCameraRendering-=Schedule;parts.Clear();}
  void Schedule(ScriptableRenderContext ctx,Camera cam){
   if(!active||!owner||!owner.softenTownContact||!owner.gameObject.activeInHierarchy||
      !cam||cam.cameraType!=CameraType.Game||parts.Count==0)return;
   var pipe=GraphicsSettings.currentRenderPipeline;
   if(!pipe||pipe.name!="Town Spring"||!cam.TryGetComponent<UniversalAdditionalCameraData>(out var data)
        ||data.renderType!=CameraRenderType.Base||!data.renderPostProcessing)return;
   GeometryUtility.CalculateFrustumPlanes(cam,planes);
   foreach(var x in parts)if(Eligible(x,cam)){
    data.scriptableRenderer.EnqueuePass(this);break;
   }
  }
  bool Eligible(Part x,Camera cam){
   return x.r&&x.m&&x.r.enabled&&x.r.gameObject.activeInHierarchy&&!x.r.forceRenderingOff&&
          ((cam.cullingMask & (1<<x.r.gameObject.layer))!=0)&&GeometryUtility.TestPlanesAABB(planes,x.r.bounds);
  }
  public override void Execute(ScriptableRenderContext ctx,ref RenderingData data){
   if(!owner||!active)return;
   var cmd=CommandBufferPool.Get("D17 / Spring contact balance");
   try{
    foreach(var x in parts)if(Eligible(x,data.cameraData.camera)) cmd.DrawRenderer(x.r,x.m,x.index,x.pass);
    ctx.ExecuteCommandBuffer(cmd); executions++;
   }finally{CommandBufferPool.Release(cmd);}
  }
 }
}
