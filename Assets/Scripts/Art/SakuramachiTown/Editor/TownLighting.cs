using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Collections.Generic;
using System.Linq;
using Sakuramachi.Town;
using Object=UnityEngine.Object;

public static partial class TownBuild {
    const string V7Path=A+"Lighting/";
    static Transform lighting;
    static readonly List<Vector3> points=new List<Vector3>();
    static void Grid(Vector3 center,float width,float depth,float spacing){
        int nx=Mathf.CeilToInt(width/spacing),nz=Mathf.CeilToInt(depth/spacing);
        for(int i=0;i<=nx;i++)for(int j=0;j<=nz;j++)
            foreach(float y in new[]{.36f,1.44f,2.47f})
                points.Add(center+new Vector3(width*(i/(float)nx-.5f),y,depth*(j/(float)nz-.5f)));
    }
    static void Probe(string id, Vector3 p,Vector3 size,int resolution=128){
        var t=Node("Reflection "+id,lighting);t.position=p;
        var rp=t.gameObject.AddComponent<ReflectionProbe>();
        rp.mode=ReflectionProbeMode.Baked;rp.resolution=resolution;rp.size=size;
        rp.boxProjection=true;rp.nearClipPlane=.15f;rp.farClipPlane=155;
        rp.importance=size.y<5?8:2;rp.hdr=true;
    }
    static void Region(string id,Vector3 center,Vector3 size,Color tint,float exposure,float blend){
        var t=Node(id,lighting);t.position=center;
        var box=t.gameObject.AddComponent<BoxCollider>();box.size=size;box.isTrigger=true;
        var volume=t.gameObject.AddComponent<Volume>();volume.isGlobal=false;volume.priority=3;
        volume.blendDistance=blend;
        var path=V7Path+id+".asset";
        var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if(!profile){
            profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,path);
            var c=profile.Add<ColorAdjustments>();c.colorFilter.Override(tint);c.postExposure.Override(exposure);
            AssetDatabase.AddObjectToAsset(c,profile);EditorUtility.SetDirty(profile);
        }
        volume.sharedProfile=profile;
    }
    [MenuItem("Tools/Sakuramachi Town/Bake occlusion for current town")]
    public static void Occlusion(){
        if(Application.isBatchMode)EditorSceneManager.OpenScene(S);
        Check(SceneManager.GetActiveScene().path==S,"Open SakuramachiTown first");
        Check(GameObject.Find("Spring Lighting"),"Run lighting upgrade first");
        StaticOcclusionCulling.Compute();
        Debug.Log("V7 visibility bytes="+StaticOcclusionCulling.umbraDataSize);
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
    }
    static void VerifyLighting(){
        var renderers=Object.FindObjectsOfType<MeshRenderer>();
        var cubes=Object.FindObjectsOfType<ReflectionProbe>();
        int mapped=renderers.Count(x=>x.lightmapIndex>=0&&x.lightmapIndex<LightmapSettings.lightmaps.Length);
        var sky=LightmapSettings.lightProbes;
        int count=sky==null?0:sky.count;
        var regions=Object.FindObjectsOfType<Volume>().Count(v=>!v.isGlobal&&v.sharedProfile);
        Debug.Log("V7 maps="+LightmapSettings.lightmaps.Length+" assigned="+mapped+" probes="+count+" reflections="+cubes.Count(x=>x.bakedTexture)+" volumes="+regions+" visibility="+StaticOcclusionCulling.umbraDataSize);
        Check(cubes.Length==25&&cubes.All(x=>x.bakedTexture)&&count>0&&mapped>0&&regions==14,"Incomplete V7 lighting");
    }

    // Large composite trim contributes bounce, while the probe field lights its many tiny surfaces.
    static void ChartLighting(){
        var edited=new HashSet<Mesh>();
        foreach(var renderer in Object.FindObjectsOfType<MeshRenderer>()){
            if(!GameObjectUtility.AreStaticEditorFlagsSet(renderer.gameObject,StaticEditorFlags.ContributeGI))continue;
            var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
            if(!AssetDatabase.GetAssetPath(mesh).StartsWith(V7Path+"UV/"))continue;
            if(mesh.vertexCount>240 || renderer.name.StartsWith("Roof")){
                renderer.scaleInLightmap=0;
                renderer.receiveGI=ReceiveGI.LightProbes;
                continue;
            }
            renderer.scaleInLightmap=mesh.vertexCount<=32?1:1.5f;
            if(!edited.Add(mesh))continue;
            // Preserve contiguous charts where possible, then repack their bounds in a padded grid.
            var uv=mesh.uv2;
            var index=mesh.triangles;
            var sets=Enumerable.Range(0,uv.Length).ToArray();
            int Root(int n){while(sets[n]!=n)n=sets[n];return n;}
            for(int i=0;i<index.Length;i+=3){
                sets[Root(index[i+1])]=Root(index[i]);
                sets[Root(index[i+2])]=Root(index[i]);
            }
            var charts=Enumerable.Range(0,uv.Length).GroupBy(i=>Root(i)).ToArray();
            int nx=Mathf.CeilToInt(Mathf.Sqrt(charts.Length)),ny=Mathf.CeilToInt(charts.Length/(float)nx);
            for(int j=0;j<charts.Length;j++){
                var chart=charts[j];
                var lo=new Vector2(chart.Min(i=>uv[i].x),chart.Min(i=>uv[i].y));
                var hi=new Vector2(chart.Max(i=>uv[i].x),chart.Max(i=>uv[i].y));
                foreach(int i in chart){
                    var u=Mathf.InverseLerp(lo.x,hi.x,uv[i].x);var v=Mathf.InverseLerp(lo.y,hi.y,uv[i].y);
                    uv[i]=new Vector2((j%nx+.14f+.72f*u)/nx,(j/nx+.14f+.72f*v)/ny);
                }
            }
            mesh.uv2=uv;EditorUtility.SetDirty(mesh);
        }
        Debug.Log("V7 repacked "+edited.Count+" static meshes");
    }
    [MenuItem("Tools/Sakuramachi Town/Refresh V7 indirect lighting")]
    public static void Refine(){
        if(Application.isBatchMode)EditorSceneManager.OpenScene(S);
        Check(SceneManager.GetActiveScene().path==S&&GameObject.Find("Spring Lighting"),"Open upgraded town");
        ChartLighting();
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        BakeNow();
        Occlusion();
        if(Application.isBatchMode)Play();
    }
    public static void Upgrade(){
        var scene=EditorSceneManager.OpenScene(S);
        town=Single<TownPresentation>(scene);
        var previous=GameObject.Find("Spring Lighting");
        if(previous)Object.DestroyImmediate(previous);
        lighting=Node("Spring Lighting");points.Clear();
        foreach(var shop in town.shops){
            var b=shop.room;var sz=b.size;
            Grid(b.center-Vector3.up*1.55f,sz.x-1.1f,sz.z-1.1f,2);
            Probe(shop.name,b.center,sz);
            bool warm=shop.name=="Kissaten"||shop.name=="Izakaya";
            Region("Room "+shop.name,b.center,sz-Vector3.one*.45f,warm?new Color(1,.927f,.84f):new Color(1,.986f,.969f),warm?.08f:.135f,1.15f);
        }
        Grid(new Vector3(4,1,-9),36,3,3);
        Grid(new Vector3(-20,0,-5),5,12,2.6f);
        Grid(new Vector3(1,0,12),30,13,4);
        Grid(new Vector3(0,0,64),10,82,5);
        Grid(new Vector3(0,0,-5),211,1,7);
        for(int k=-1;k<=1;k++){
            Probe("station"+k,new Vector3(5+k*14,2.5f,-7),new Vector3(19,10,16),256);
            Probe("plaza"+k,new Vector3(k*24,2,18),new Vector3(31,12,20),256);
        }
        for(int i=0;i<4;i++)Probe("main"+i,new Vector3(0,2,31+22*i),new Vector3(24,14,27),256);
        foreach(int sign in new[]{-1,1}){
            Grid(new Vector3(sign*32,0,60),26,64,8);
            Probe("homes"+sign,new Vector3(sign*32,2,54),new Vector3(39,14,72));
        }
        foreach(var pt in Single<TownFlyDebug>(scene).views.Where(t=>new[]{"31_Roji","10_Shrine","54_Hanami","06_River","40_Bridge","45_Satoyama"}.Contains(t.name))){
            var pos=pt.position;
            if(Physics.Raycast(pos+Vector3.up*.4f,Vector3.down,out var hit,120,~0,QueryTriggerInteraction.Ignore))pos.y=hit.point.y+1.7f;
            bool blue=pt.name.Contains("River")||pt.name.Contains("Bridge");
            Probe(pt.name,pos,new Vector3(33,17,34),blue?256:128);
            Grid(pos-Vector3.up*1.7f,12,12,5);
            Region("Air "+pt.name,pos,new Vector3(15,9,17),blue?new Color(.938f,.98f,1):new Color(1,.955f,.971f),blue?.07f:-.045f,5);
        }
        Region("Station daylight",new Vector3(4,2,-9),new Vector3(36,5,5),new Color(.982f,.967f,1),.09f,2);
        lighting.gameObject.AddComponent<LightProbeGroup>().probePositions=points.Distinct().ToArray();
        var pipe=new SerializedObject(town.qualityPipeline);
        foreach(string key in new[]{"m_ReflectionProbeBlending","m_ReflectionProbeBoxProjection"})pipe.FindProperty(key).boolValue=true;
        pipe.ApplyModifiedPropertiesWithoutUndo();
        int count=0;var uv=new Dictionary<Mesh,Mesh>();
        const string folder=V7Path+"UV";
        if(!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder(V7Path.TrimEnd('/'),"UV");
        var train=Single<AIDesktopPetty.Art.Scenes.SakuramachiSceneLoop>(scene).train;
        foreach(var r in Object.FindObjectsOfType<MeshRenderer>()){
            if(r.transform.IsChildOf(train)||r.name.Contains("GateArm")||r.name.Contains("Lens"))continue;
            var name=r.name.Split('.')[0];
            var group=r.GetComponentInParent<LODGroup>();
            bool proxy=group && (r.transform.IsChildOf(group.transform.Find("View_1"))||r.transform.IsChildOf(group.transform.Find("View_2")));
            if(proxy)continue;
            var flags=StaticEditorFlags.OccludeeStatic;
            if(r.bounds.size.sqrMagnitude>2 && !name.StartsWith("Noren"))flags|=StaticEditorFlags.ReflectionProbeStatic;
            if(!group)flags|=StaticEditorFlags.BatchingStatic;
            var mf=r.GetComponent<MeshFilter>();
            if(mf&&mf.sharedMesh&&mf.sharedMesh.vertexCount<5500&&
                " Shell UpperBlock Roof ShopFloor Platform PlatformTrim Foundation Asphalt Wall FenceBase StationRoof Deck ".Contains(" "+name+" ")){
                var mesh=mf.sharedMesh;
                if(!mesh.HasVertexAttribute(VertexAttribute.TexCoord1)){
                    if(!uv.TryGetValue(mesh,out var copy)){
                        var path=folder+"/Surface"+uv.Count+".asset";
                        copy=Object.Instantiate(mesh);
                        Unwrapping.GenerateSecondaryUVSet(copy);
                        if(!copy.HasVertexAttribute(VertexAttribute.TexCoord1)){Object.DestroyImmediate(copy);continue;}
                        copy=Persist(copy,path);uv.Add(mesh,copy);
                    }
                    mf.sharedMesh=copy;
                }
                flags|=StaticEditorFlags.ContributeGI;
                if(name=="Shell"||name=="UpperBlock"||name=="Wall")flags|=StaticEditorFlags.OccluderStatic;
                r.receiveGI=ReceiveGI.Lightmaps;count++;
            }
            GameObjectUtility.SetStaticEditorFlags(r.gameObject,flags);
        }
        ChartLighting();
        var settings=new LightingSettings {name="Town indirect",bakedGI=true,realtimeGI=false,
            lightmapper=LightingSettings.Lightmapper.ProgressiveCPU,mixedBakeMode=MixedLightingMode.IndirectOnly,
            lightmapResolution=4,lightmapMaxSize=1024,directSampleCount=8,indirectSampleCount=32,
            environmentSampleCount=16,maxBounces=2};
        Lightmapping.lightingSettings=Persist(settings,V7Path+"Town.lighting");
        LightmapSettings.lightmapsMode=LightmapsMode.NonDirectional;
        foreach(var light in Object.FindObjectsOfType<Light>())light.lightmapBakeType=LightmapBakeType.Mixed;
        AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(scene);
        Debug.Log("V7 prepared lightmaps="+count+" uv="+uv.Count+" probes="+points.Count);
        BakeNow();
        Occlusion();
    }
    public static void BakeNow(){
        if(!GameObject.Find("Spring Lighting"))EditorSceneManager.OpenScene(S);
        Check(Lightmapping.Bake(),"bake failed");
        AssetDatabase.SaveAssets();EditorSceneManager.SaveOpenScenes();
        Debug.Log("V7 baked "+LightmapSettings.lightmaps.Length+" probes "+LightmapSettings.lightProbes?.count+" cubes "+Object.FindObjectsOfType<ReflectionProbe>().Count(x=>x.bakedTexture));
    }
}