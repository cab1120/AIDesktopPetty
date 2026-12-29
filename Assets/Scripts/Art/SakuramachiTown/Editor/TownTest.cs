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
    const string RunKey="Town.PlayTest";
    public static void BuildPlay(){Build();Play();}
    public static void Play(){
        EditorSceneManager.OpenScene(S);
        SessionState.SetBool(RunKey,true);
        InstallTest();
        EditorApplication.EnterPlaymode();
    }
    static IEnumerator<object> steps;
    static double timeout;
    static int lastFrame;
    [InitializeOnLoadMethod]
    static void InstallTest(){
        if(!Application.isBatchMode||!SessionState.GetBool(RunKey,false))return;
        timeout=EditorApplication.timeSinceStartup+260;
        EditorApplication.update-=Tick;EditorApplication.update+=Tick;
    }
    static void Tick(){
        try{
            if(EditorApplication.timeSinceStartup>timeout) throw new System.TimeoutException("Play Mode");
            if(!Application.isPlaying||Time.frameCount==lastFrame||Time.frameCount<4)return;
            lastFrame=Time.frameCount;
            if(steps==null)steps=Review();
            if(steps.MoveNext())return;
            FinishTest(0);
        }catch(System.Exception e){Debug.LogException(e);FinishTest(1);}
    }
    static void FinishTest(int code){
        SessionState.SetBool(RunKey,false);EditorApplication.update-=Tick;
        Debug.Log("TOWN PLAY RESULT "+code);
        EditorApplication.Exit(code);
    }
    static void Capture(Camera cam,string id,int width=960){
        var prev=cam.targetTexture;var old=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(width,width*9/16,24,RenderTextureFormat.ARGB32);
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        try{
            cam.targetTexture=rt;cam.Render();
            RenderTexture.active=rt;
            image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
            var pixels=image.GetPixels32();
            Check(pixels.Any(x=>x.b>161)&&pixels.Any(x=>x.r<98),"blank capture "+id);
            File.WriteAllBytes(L+id+".png",image.EncodeToPNG());
        }finally{
            cam.targetTexture=prev;RenderTexture.active=old;
            RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(image);
        }
    }
    static IEnumerator<object> Review(){
        var scene=SceneManager.GetActiveScene();
        if(GameObject.Find("Spring Lighting"))VerifyLighting();
        var tp=Single<TownPresentation>(scene);
        var walker=Single<TownWalker>(scene);
        var fly=Single<TownFlyDebug>(scene);
        var door=Single<TownDoorPose>(scene);
        var loop=Single<SakuramachiSceneLoop>(scene);
        var dir=door.director;
        var cam=tp.view;
        Check(Camera.main==cam&&Single<AudioListener>(scene).enabled&&dir.state==PlayState.Playing,"Play startup");
        Check(tp.weather.isActiveAndEnabled&&tp.layers.All(x=>x.isActiveAndEnabled&&x.HasFloat("SpawnRate")),"weather");
        Check(tp.groups.Length==267&&tp.groups.All(g=>g.GetLODs().Length==3&&g.GetLODs().All(l=>l.renderers.Length>0&&l.renderers.All(r=>r))),"LOD");
        var timeline=(TimelineAsset)dir.playableAsset;
        var sound=timeline.GetOutputTracks().OfType<AudioTrack>().SelectMany(t=>t.GetClips()).ToArray();
        Debug.Log("TOWN START "+dir.time+" audio="+string.Join(",",sound.Select(c=>((AudioPlayableAsset)c.asset).clip.name+"@"+c.start))+" "+cam.pixelWidth+"x"+cam.pixelHeight);
        Check(sound.Length==6&&loop.movementLoop&&loop.movementAudio,"audio");
        Check(timeline.GetOutputTracks().All(track=>dir.GetGenericBinding(track)),"track binding");
        var start=walker.transform.position;
        for(int i=0;i<45;i++)walker.Walk(Vector2.up,false,1/60f);
        Debug.Log("TOWN WALK "+start+" -> "+walker.transform.position);
        Check(Vector3.Distance(start,walker.transform.position)>2 && Mathf.Abs(walker.transform.position.y)<1,"walk");
        yield return null;
        Capture(cam,"Home");
        dir.Pause();
        foreach(double t in new[]{0,3,5,10,15,20,20.5,21.25,22,23,25,32,33,34,35,40,45,179.99,0}){
            dir.time=t;dir.Evaluate();yield return null;
            var moving=door.leaves.Where((q,i)=>Vector3.Distance(q.localPosition,door.closed[i])>.001).Count();
            Debug.Log("TOWN RAIL "+t+" x="+loop.train.position.x+" door="+door.Amount+" leaves="+moving+" angle="+loop.gates[0].hinge.localEulerAngles.y);
            Check(loop.train.GetComponentInChildren<MeshRenderer>().enabled==(t>=10&&t<45),"train visibility "+t);
            Check(moving==(t>20.5&&t<34?4:0)&&door.leaves.Skip(4).Select((leaf,i)=>leaf.localPosition==door.closed[i+4]).All(v=>v),"door "+t);
            if(t>=20&&t<=35)Check(Mathf.Abs(loop.train.position.x-5)<.01f,"stop");
            if(t>=5&&t<=20)Check(Quaternion.Angle(loop.gates[0].hinge.localRotation,Quaternion.identity)<.05f,"arm down");
        }
        dir.time=24;dir.Evaluate();
        for(int i=0;i<tp.layers.Length;i++)Check(tp.layers[i].GetFloat("SpawnRate")>0,"petal layer");
        for(int i=0;i<3;i++){
            long triangles=0;
            foreach(var group in tp.groups)foreach(var r in group.GetLODs()[i].renderers) {
                var m=r.GetComponent<MeshFilter>().sharedMesh;
                for(int sub=0;sub<m.subMeshCount;sub++)triangles+=m.GetIndexCount(sub)/3;
            }
            Debug.Log("TOWN TRI "+i+"="+triangles);
        }
        yield return null;
        var controller=walker.GetComponent<CharacterController>();
        controller.enabled=false;
        walker.transform.SetPositionAndRotation(new Vector3(3.03f,1.28f,-8.9f),Quaternion.identity);
        controller.enabled=true;
        Physics.SyncTransforms();
        for(int i=0;i<82;i++)walker.Walk(Vector2.up,false,1/60f);
        Debug.Log("TOWN EDGE "+walker.transform.position);
        Check(walker.transform.position.z< -6.65f&&walker.transform.position.z> -7.5f&&walker.transform.position.y>.7f,"platform boarding");
        walker.FreeCamera(true);
        var eye=cam.transform;
        var origin=eye.localPosition;
        var aim=eye.localRotation;
        try {
            eye.position=new Vector3(8.7f,.87f,-2.63f);
            eye.LookAt(new Vector3(7.65f,.74f,-3.91f));
            Capture(cam,"Wheel",1280);
        } finally {
            eye.localPosition=origin;
            eye.localRotation=aim;
        }
        foreach(var pt in fly.views){
            walker.Frame(pt);
            for(int i=0;i<4;i++)yield return null;
            Capture(cam,pt.name,1280);
            Debug.Log("TOWN VIEW "+pt.name+" "+(tp.Interior??"outside"));
        }
        walker.Frame(fly.views[9]);
        foreach(int level in new[]{0,1,2,-1}){
            tp.ForceLevel(level);
            yield return null;
            if(level>=0)Capture(cam,"Comparison"+level);
        }
        fly.enabled=false;
        Check(!walker.InFlight&&walker.GetComponent<CharacterController>().enabled,"flight restore");
        yield return null;

        var paths=Data("ShopPaths");
        foreach(var shop in tp.shops){
            var t=shop.group.transform;
            var data=paths[t.name];
            var body=walker.GetComponent<CharacterController>();
            Vector3 Point(JToken pt)=>t.TransformPoint(-(float)pt[0],(float)pt[1],(float)data["floor"]+.035f);
            var route=data["route"].Select(Point).ToArray();
            body.enabled=false;walker.transform.SetPositionAndRotation(route[0],Quaternion.identity);body.enabled=true;
            Physics.SyncTransforms();
            int hits=0;
            foreach(var goal in route.Skip(1)){
                for(int step=0;step<170;step++){
                    var diff=goal-walker.transform.position;diff.y=0;
                    if(diff.magnitude<.065f)break;
                    walker.Walk(new Vector2(diff.x,diff.z).normalized,false,1/60f);
                }
                if(Vector3.Distance(goal,walker.transform.position)>.26f){
                    foreach(var hit in Physics.OverlapCapsule(walker.transform.position+Vector3.up*.37f,walker.transform.position+Vector3.up*1.46f,.42f)) Debug.Log("TOWN HIT "+hit.transform.parent?.name+"/"+hit.name+" "+hit.GetType());
                    Debug.LogWarning("TOWN BLOCK "+t.name+" wanted "+goal+" actual "+walker.transform.position);
                    break;
                }
                hits++;
            }
            Debug.Log("TOWN PATH "+t.name+" "+hits+"/"+(route.Length-1));
            Check(hits==route.Length-1,"shop route "+shop.name);
            walker.FreeCamera(true);
            walker.transform.position=shop.room.center-Vector3.up*1.55f;
            for(int i=0;i<10000 && (i<3||tp.Density>0);i++)yield return null;
            Check(tp.layers.All(v=>v.GetFloat("SpawnRate")==0),"indoor VFX");
            Debug.Log("TOWN ROOM "+tp.Interior+" "+tp.Density+" "+shop.exterior.isPlaying+" "+shop.near);
            if(tp.Interior!=shop.name||tp.Density!=0||!shop.exterior.isPlaying||!shop.near)throw new System.Exception("interior "+shop.name);
            walker.ReturnHome();
        }
        for(int i=0;i<10000 && (i<3||tp.Density<1);i++)yield return null;
        Debug.Log("TOWN OUTSIDE "+tp.Density+" "+walker.transform.position+" "+tp.Interior);
        Check(tp.Density==1,"outdoor restore");
        walker.FreeCamera(true);walker.Frame(fly.views[0]);
        cam.enabled=false;
        var target=new RenderTexture(1920,1080,24);cam.targetTexture=target;
        foreach(bool eco in new[]{false,true}){
            tp.SetPerformance(eco);
            for(int i=0;i<18;i++){cam.Render();yield return null;}
            Check(GraphicsSettings.currentRenderPipeline==(eco?tp.fastPipeline:tp.qualityPipeline),"pipeline swap");
            var samples=new List<float>();
            for(int i=0;i<97;i++){cam.Render();yield return null;samples.Add(Time.unscaledDeltaTime*1000);}
            samples.Sort();
            Debug.Log("TOWN PROFILE "+eco+" median="+samples[48]+" p95="+samples[92]+" bias="+QualitySettings.lodBias);
            Debug.Log("TOWN PETALS "+string.Join(",",tp.layers.Select(v=>v.aliveParticleCount+"/"+v.GetFloat("SpawnRate"))));
            Capture(cam,eco?"Eco":"High",1280);
        }
        tp.SetPerformance(false);
        yield return null;
        Check(GraphicsSettings.currentRenderPipeline==tp.qualityPipeline,"restore high");
        cam.targetTexture=null;cam.enabled=true;target.Release();Object.DestroyImmediate(target);
        walker.ReturnHome();
    }
}
