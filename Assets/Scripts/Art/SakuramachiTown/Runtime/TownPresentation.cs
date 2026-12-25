using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.VFX;

namespace Sakuramachi.Town
{
    [DefaultExecutionOrder(300)]
    public sealed class TownPresentation : MonoBehaviour
    {
        [System.Serializable] public class Shop {
            public string name;
            public Bounds room;
            public LODGroup group;
            public ParticleSystem exterior;
            [System.NonSerialized] public bool near;
        }
        public Camera view;
        public Light sun;
        public Volume grade;
        public SakuraWeatherController weather;
        public SakuraWeatherProfile high,low;
        public VisualEffect[] layers;
        public LODGroup[] groups;
        public Shop[] shops;
        public bool performance;
        public int ForcedLevel { get; private set; }=-1;
        public string Interior { get; private set; }
        public float Density { get; private set; }=1;
        float initialBias,average;
        RenderPipelineAsset saved;
        public UniversalRenderPipelineAsset qualityPipeline,fastPipeline;
        bool show,started;
        float savedEco;
        void OnEnableRuntime(){
            weather.SetTargetCamera(view);
            SetPerformance(performance);
        }
        void OnEnable() {
            initialBias=QualitySettings.lodBias;
            saved=QualitySettings.renderPipeline;
            savedEco=Shader.GetGlobalFloat("_TownEco");
            if(started)OnEnableRuntime();
        }
        void Start(){
            started=true;
            OnEnableRuntime();
        }
        public void SetPerformance(bool value) {
            performance=value;
            QualitySettings.renderPipeline=value?fastPipeline:qualityPipeline;
            QualitySettings.lodBias=value?.74f:1.18f;
            grade.weight=value?0:1;
            view.GetUniversalAdditionalCameraData().renderPostProcessing=!value;
            sun.shadows=value?LightShadows.Hard:LightShadows.Soft;
            weather.SetProfile(value?low:high);
            Shader.SetGlobalFloat("_TownEco",value?1:0);
            ApplyPetals(Density);
        }
        void ApplyPetals(float f) {
            var profile=performance?low:high;
            for(int i=0;i<layers.Length;i++){
                var p=i==0?profile.background:i==1?profile.midground:profile.foreground;
                layers[i].SetFloat("SpawnRate",p.spawnRate*f);
                layers[i].SetFloat("PetalSizeMin",p.petalSizeMin*f);
                layers[i].SetFloat("PetalSizeMax",p.petalSizeMax*f);
            }
        }
        public void ForceLevel(int level) {
            ForcedLevel=Mathf.Clamp(level,-1,2);
            foreach(var g in groups)g.ForceLOD(ForcedLevel);
            foreach(var s in shops)if(s.near)s.group.ForceLOD(0);
        }
        void Update() {
            if(Input.GetKeyDown(KeyCode.F2))SetPerformance(!performance);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(Input.GetKeyDown(KeyCode.F1))show=!show;
            if(Input.GetKeyDown(KeyCode.F3))ForceLevel(ForcedLevel==2?-1:ForcedLevel+1);
            average=Mathf.Lerp(average,Time.unscaledDeltaTime,.06f);
#endif
        }
        void LateUpdate() {
            var pos=view.transform.position;
            Interior=null;
            float outdoor=1;
            foreach(var s in shops){
                float dist=Mathf.Sqrt(s.room.SqrDistance(pos));
                bool near=dist<(s.near?6:4);
                if(near!=s.near) { s.near=near; s.group.ForceLOD(near?0:ForcedLevel); }
                if(dist<.01f) Interior=s.name;
                outdoor=Mathf.Min(outdoor,Mathf.Clamp01(dist/1.4f));
                if(dist<2 && !s.exterior.isPlaying)s.exterior.Play();
                else if(dist>2.5f && s.exterior.isPlaying)s.exterior.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            float next=Mathf.MoveTowards(Density,outdoor,Time.unscaledDeltaTime*3);
            if(next==Density)return;
            if(Density==0 && next>0)foreach(var v in layers)v.Play();
            Density=next;
            ApplyPetals(next);
            if(next==0)foreach(var v in layers){v.Reinit();v.Stop();}

        }
        void OnDisable() {
            if(groups!=null)foreach(var g in groups)if(g)g.ForceLOD(-1);
            if(shops!=null)foreach(var s in shops)s.near=false;
            QualitySettings.lodBias=initialBias;
            if(QualitySettings.renderPipeline==qualityPipeline || QualitySettings.renderPipeline==fastPipeline)QualitySettings.renderPipeline=saved;
            Shader.SetGlobalFloat("_TownEco",savedEco);
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void OnGUI() {
            if(show)GUI.Box(new Rect(14,14,440,65),
               "SAKURAMACHI   /   "+(performance?"ECO":"HIGH")+"    "+(1000*average).ToString("F1")+" ms   LOD "+(ForcedLevel<0?"Auto":ForcedLevel.ToString())+
               "\nF2 Quality     F3 LOD     R Home      "+(Interior??"Outdoors")+"\nPetals "+Density.ToString("P0")+"    "+groups.Length+" groups");
        }
#endif
    }
}