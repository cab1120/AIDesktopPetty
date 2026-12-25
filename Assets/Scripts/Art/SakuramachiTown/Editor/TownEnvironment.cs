using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.VFX;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Sakuramachi.Town;
using AIDesktopPetty.Art.Scenes;
using Object=UnityEngine.Object;

public static partial class TownBuild {
    static TownPresentation.Shop Shop(Transform t,LODGroup group) {
        var spec=shops[t.name];
        float w=(float)spec["W"],d=(float)spec["D"];
        var front=t.TransformDirection(Vector3.down);
        var size=new Vector3(w,3,d);
        if(Mathf.Abs(front.x)>.5f)size=new Vector3(d,3,w);
        var lamp=Node("Shop bounce",t).gameObject.AddComponent<Light>();
        lamp.transform.position=t.position+Vector3.up*2.55f;
        lamp.type=LightType.Point;lamp.range=5.7f;lamp.intensity=1.12f;
        lamp.color=new Color(1,.825f,.68f);
        var node=Node("Outdoor drift",t);
        node.position=t.position+front*(d*.5f+2.6f)+Vector3.up*3.4f;
        node.rotation=Quaternion.LookRotation(Vector3.down,front);
        var ps=node.gameObject.AddComponent<ParticleSystem>();
        ps.Stop();
        var main=ps.main;main.playOnAwake=false;main.startLifetime=6;main.startSpeed=.64f;
        main.startSize=new ParticleSystem.MinMaxCurve(.025f,.069f);
        main.startRotation=new ParticleSystem.MinMaxCurve(0,6.28f);
        var em=ps.emission;em.rateOverTime=14;
        var shape=ps.shape;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(w,2.2f,.6f);
        var noise=ps.noise;noise.enabled=true;noise.strength=.24f;noise.frequency=.53f;noise.scrollSpeed=.36f;
        var spin=ps.rotationOverLifetime;spin.enabled=true;spin.z=2.1f;
        var pr=ps.GetComponent<ParticleSystemRenderer>();
        string path=A+"Materials/OutsidePetal.mat";
        var petal=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!petal){
            petal=new Material(Shader.Find("SakuramachiTown/Spring"));
            petal.SetColor("_BaseColor",new Color(1,.71f,.85f));
            petal.SetFloat("_Cull",0);
            petal=Persist(petal,path);
        }
        pr.sharedMaterial=petal;
        return new TownPresentation.Shop{name=t.name,group=group,exterior=ps,room=new Bounds(t.position+Vector3.up*1.55f,size)};
    }
    static ScriptableRendererData ContactShadows(ScriptableRendererData source){
        const string path=A+"Profiles/Spring Renderer.asset";
        var copy=AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(path);
        if(!copy){
            copy=Object.Instantiate(source);copy.name="Spring Renderer";
            AssetDatabase.CreateAsset(copy,path);
        }
        copy.rendererFeatures.RemoveAll(f=>!f||f.name=="ScreenSpaceAmbientOcclusion");
        var ink=copy.rendererFeatures.OfType<TownInk>().FirstOrDefault();
        if(!ink){
            ink=ScriptableObject.CreateInstance<TownInk>();ink.name="Spring pen";
            ink.ink=Shader.Find("Hidden/SakuramachiTown/Ink");
            AssetDatabase.AddObjectToAsset(ink,copy);copy.rendererFeatures.Add(ink);
        }
        Check(ink.ink,"Ink shader");
        var effect=copy.rendererFeatures.Find(f=>f&&f.name=="Town contact shadows");
        if(!effect){
            var type=typeof(UniversalRenderPipelineAsset).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion",true);
            effect=(ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
            effect.name="Town contact shadows";
            AssetDatabase.AddObjectToAsset(effect,copy);copy.rendererFeatures.Add(effect);
        }
        var config=new SerializedObject(effect);
        var settings=config.FindProperty("m_Settings");
        settings.FindPropertyRelative("AfterOpaque").boolValue=true;
        settings.FindPropertyRelative("Source").intValue=0;
        settings.FindPropertyRelative("Intensity").floatValue=.38f;
        settings.FindPropertyRelative("Radius").floatValue=.085f;
        settings.FindPropertyRelative("SampleCount").intValue=8;
        config.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(effect);
        var state=new SerializedObject(copy);
        var ids=state.FindProperty("m_RendererFeatureMap");
        ids.arraySize=copy.rendererFeatures.Count;
        for(int i=0;i<ids.arraySize;i++){
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(copy.rendererFeatures[i],out string _,out long local);
            ids.GetArrayElementAtIndex(i).longValue=local;
        }
        state.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(copy);
        return copy;
    }
    static UniversalRenderPipelineAsset Pipeline(bool fast){
        var asset=Object.Instantiate((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline);
        asset.name=fast?"Town Performance":"Town Spring";
        asset.renderScale=fast?.82f:1;
        asset.shadowDistance=fast?36:92;asset.shadowCascadeCount=fast?1:3;
        asset.useSRPBatcher=true;
        var so=new SerializedObject(asset);
        if(fast) {
            string fastPath=A+"Profiles/Lightweight Renderer.asset";
            var slot=so.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0);
            var light=Object.Instantiate((ScriptableRendererData)slot.objectReferenceValue);
            light.name="Lightweight Renderer";
            light.rendererFeatures.Clear();
            slot.objectReferenceValue=Persist(light,fastPath);
        }else {
            var entry=so.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0);
            entry.objectReferenceValue=ContactShadows((ScriptableRendererData)entry.objectReferenceValue);
        }
        so.FindProperty("m_MainLightShadowmapResolution").intValue=fast?1024:4096;
        so.FindProperty("m_AdditionalLightsRenderingMode").intValue=1;
        so.FindProperty("m_MainLightShadowsSupported").boolValue=true;
        so.FindProperty("m_SoftShadowsSupported").boolValue=!fast;
        so.ApplyModifiedPropertiesWithoutUndo();
        return Persist(asset,A+"Profiles/"+asset.name+".asset");
    }
    static void EnvironmentAndCamera(){
        town.qualityPipeline=Pipeline(false);town.fastPipeline=Pipeline(true);
        var sun=town.sun=Node("Afternoon light").gameObject.AddComponent<Light>();
        sun.transform.rotation=Quaternion.Euler(49,-39,0);
        sun.type=LightType.Directional;sun.intensity=1.02f;sun.color=new Color(1,.973f,.957f);
        sun.shadows=LightShadows.Soft;sun.shadowStrength=.86f;sun.shadowBias=.46f;sun.shadowNormalBias=.34f;
        RenderSettings.sun=sun;
        var clouds=Get<Material>("Assets/Art/Skybox/BeautifulSky/CubeMap/Materials/Sky_Anime_01_Day_a.mat");
        var sky=new Material(Shader.Find("SakuramachiTown/SpringSky"));
        sky.SetTexture("_Tex",clouds.GetTexture("_Tex"));
        RenderSettings.skybox=Persist(sky,A+"Lighting/SpringSky.mat");
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.75f,.845f,1);
        RenderSettings.ambientEquatorColor=new Color(.74f,.74f,.8f);
        RenderSettings.ambientGroundColor=new Color(.51f,.45f,.49f);
        RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;
        RenderSettings.fogColor=new Color(.75f,.845f,.96f);RenderSettings.fogStartDistance=33;RenderSettings.fogEndDistance=490;
        town.grade=Node("Spring grade").gameObject.AddComponent<Volume>();town.grade.isGlobal=true;
        string path=A+"Lighting/Spring.asset";
        var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if(!profile){
            profile=ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile,path);
            var b=profile.Add<Bloom>();b.threshold.Override(.94f);b.intensity.Override(.175f);b.scatter.Override(.59f);
            var c=profile.Add<ColorAdjustments>();c.contrast.Override(5);c.saturation.Override(4);
            var v=profile.Add<Vignette>();v.intensity.Override(.105f);
            foreach(var sub in profile.components)AssetDatabase.AddObjectToAsset(sub,profile);
            EditorUtility.SetDirty(profile);
        }
        if(profile.TryGet<ColorAdjustments>(out var colors)){
            colors.saturation.Override(-6);colors.contrast.Override(-2);EditorUtility.SetDirty(colors);
        }
        town.grade.sharedProfile=profile;
        var rig=Node("Walker");var body=rig.gameObject.AddComponent<CharacterController>();
        body.height=1.76f;body.radius=.28f;body.center=Vector3.up*.9f;body.stepOffset=.28f;body.skinWidth=.035f;
        var player=rig.gameObject.AddComponent<TownWalker>();
        player.spawn=Node("Home");player.spawn.position=new Vector3(0,.28f,27);
        player.spawn.rotation=Quaternion.Euler(0,180,0);
        rig.SetPositionAndRotation(player.spawn.position,player.spawn.rotation);
        var cam=town.view=player.view=Node("Town Camera",rig).gameObject.AddComponent<Camera>();
        cam.tag="MainCamera";cam.transform.localPosition=Vector3.up*1.60f;
        cam.fieldOfView=58;cam.nearClipPlane=.045f;cam.farClipPlane=550;cam.allowHDR=true;
        cam.gameObject.AddComponent<AudioListener>();
        var extra=cam.GetUniversalAdditionalCameraData();extra.renderPostProcessing=true;
        extra.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
        var views=Node("Review points");
        rig.gameObject.AddComponent<TownFlyDebug>().views=
          "29_Avenue 21_Mart 118_Tool6 113_Brew6 31_Roji 04_Plaza 110_Hanami 111_Boarding 19_Lowered 54_Hanami 40_Bridge 79_Core 112_Wash6 114_Ya6 115_Drug6 116_Tea6 117_Pay6 52_Street 10_Shrine 45_Satoyama 06_River".Split(' ').Select(k=>{
            var data=look["cams"][k];var pt=Node(k,views);
            pt.SetPositionAndRotation(Vec(data[0])+(k=="21_Mart"?new Vector3(-2.65f,0,0):Vector3.zero),Quaternion.LookRotation(Vec(data[1])));return pt;
          }).ToArray();
    }
}
