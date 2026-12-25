using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Sakuramachi.Town
{
    // Draw after glass. Read a separate copy so the source is never bound for writing.
    public sealed class TownInk : ScriptableRendererFeature
    {
        public Shader ink;
        Material paint;
        Pen pass;
        public override void Create(){
            CoreUtils.Destroy(paint);
            if(!ink)return;
            paint=CoreUtils.CreateEngineMaterial(ink);
            pass=new Pen(paint);
        }
        public override void AddRenderPasses(ScriptableRenderer renderer,ref RenderingData data){
            if(!paint||data.cameraData.cameraType!=CameraType.Game)return;
            renderer.EnqueuePass(pass);
        }
        protected override void Dispose(bool disposing){CoreUtils.Destroy(paint);}
        sealed class Pen : ScriptableRenderPass {
            readonly Material mat;
            readonly int temp=Shader.PropertyToID("_TownInkFrame");
            public Pen(Material m){
                mat=m;renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }
            public override void Execute(ScriptableRenderContext context,ref RenderingData data){
                var cmd=CommandBufferPool.Get("Spring contour");
                var desc=data.cameraData.cameraTargetDescriptor;
                desc.depthBufferBits=0;desc.msaaSamples=1;
                var color=data.cameraData.renderer.cameraColorTarget;
                cmd.GetTemporaryRT(temp,desc,FilterMode.Bilinear);
                cmd.Blit(color,temp,mat,0);
                cmd.Blit(temp,color);
                cmd.ReleaseTemporaryRT(temp);
                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
            }
        }
    }
}