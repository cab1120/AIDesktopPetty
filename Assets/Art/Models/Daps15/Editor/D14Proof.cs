using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Object=UnityEngine.Object;
namespace Daps15 {
 public static class D14Proof {
  public const string SamplePath="Assets/Art/Models/Daps15/Data/D14Sample.json";
  public static void Run(GameObject go,string dir,Action<string> log) {
   var ex=go.GetComponent<D14Expression>();
   var dyn=go.GetComponent<D14Motion>();
   var p=go.AddComponent<D14SamplePlayer>();
   p.Prepare(AssetDatabase.LoadAssetAtPath<TextAsset>(SamplePath));p.showExpressions=false;
   var ts=go.GetComponentsInChildren<Transform>();
   foreach(var tr in ts)tr.gameObject.layer=30;
   var head=ts.Single(t=>t.name=="J_Bip_C_Head");
   var left=ts.Single(t=>t.name=="J_Bip_L_UpperArm").position-ts.Single(t=>t.name=="J_Bip_R_UpperArm").position;
   Vector3 back=Vector3.Cross(left,Vector3.up).normalized;
   if(Vector3.Dot(back,ts.Single(t=>t.name=="Pony2").position-head.position)<0)back=-back;
   var front=-back;
   log("Head "+head.position.ToString("F5")+" left "+left+" front "+front);
   var cam=new GameObject("ProofCamera").AddComponent<Camera>();var key=new GameObject("ProofKey").AddComponent<Light>();
   var renderers=go.GetComponentsInChildren<SkinnedMeshRenderer>();
   var snapshots=new List<Mesh>();
   try {
    foreach(var r in renderers){
     r.enabled=false;
     var data=new Mesh();snapshots.Add(data);var temp=new GameObject("CPU");temp.layer=30;temp.transform.SetParent(r.transform,false);temp.AddComponent<MeshFilter>().sharedMesh=data;
     temp.AddComponent<MeshRenderer>().sharedMaterials=r.sharedMaterials;
    }
    key.type=LightType.Directional;key.intensity=1.0f;key.cullingMask=1<<30;
    cam.enabled=false;cam.cullingMask=1<<30;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.89f,.92f,.96f);
    cam.orthographic=true;cam.nearClipPlane=.05f;cam.farClipPlane=10;cam.allowHDR=false;cam.allowMSAA=true;
    void Capture(string name,float yaw,float size=.91f,float h=.84f,int w=768,int hh=1080) {
     var v=Quaternion.AngleAxis(yaw,Vector3.up)*front;
     for(int z=0;z<renderers.Length;z++)renderers[z].BakeMesh(snapshots[z]);
     var ctr=size<.3f?head.position+Vector3.up*h:Vector3.up*h+Vector3.Project(ts.Single(t=>t.name=="J_Bip_C_Hips").position,front);
     cam.transform.SetPositionAndRotation(ctr+v*4,Quaternion.LookRotation(-v,Vector3.up));
     key.transform.rotation=Quaternion.LookRotation(-v*.72f-Vector3.up*.54f+cam.transform.right*.42f);
     if(name.StartsWith("SDF")){
      float turn=name=="SDFLeft"?-78:name=="SDFRight"||name=="SDFTurn"?78:0;
      key.transform.rotation=Quaternion.LookRotation(-(Quaternion.AngleAxis(turn,Vector3.up)*front)-Vector3.up*.25f);
     }
     foreach(var skin in go.GetComponentsInChildren<MeshRenderer>())go.GetComponent<D15Light>().Apply(skin);
     cam.orthographicSize=size;
     var target=RenderTexture.GetTemporary(w,hh,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
     var previous=RenderTexture.active;var img=new Texture2D(w,hh,TextureFormat.RGB24,false);
     try{
      cam.targetTexture=target;cam.Render();RenderTexture.active=target;
      img.ReadPixels(new Rect(0,0,w,hh),0,0);img.Apply();
      File.WriteAllBytes(Path.Combine(dir,name+".png"),img.EncodeToPNG());
     } finally {cam.targetTexture=null; RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);Object.DestroyImmediate(img);}
    }
    dyn.ResetMotion();ex.ResetControls();ex.ApplyNow();
    Capture("Tpose",0,.92f,.84f,1200,1152);
    var frames=new[]{481,505,533,550,589,650,679,682,708,752,827,886,944};
    var aux=new[]{"Pony4","Tail4","Ear.L","Ear.R","Skirt.L","Skirt.R","Moon"};
    var peaks=new float[aux.Length];
    for(int i=0;i<p.FrameCount;i++){
     p.Sample(i);ex.ApplyNow();dyn.Step(1f/24);
     int f=i+481;
     for(int j=0;j<aux.Length;j++)peaks[j]=Mathf.Max(peaks[j],dyn.GetOffsetDegrees(aux[j]));
     if(!frames.Contains(f))continue;
     log("P13 "+f+" hips "+ts.Single(t=>t.name=="J_Bip_C_Hips").position.ToString("F4")+" secondary degrees "+string.Join(" ",aux.Select(n=>dyn.GetOffsetDegrees(n).ToString("F2"))));
     Capture("f"+f,f==481?0:f==533?70:f==589?0:f==682?80:f==752?-125:f==827||f==886?60:28,f==589?1.01f:.93f,f==589?.915f:.84f,1024,1120);
     if(f==481){
      Capture("SDFLeft",0,.19f,.089f,800,800);
      Capture("SDFFront",0,.19f,.089f,800,800);
      Capture("SDFRight",0,.19f,.089f,800,800);
      var ori=head.localRotation;head.rotation=Quaternion.AngleAxis(36,Vector3.up)*head.rotation;
      Capture("SDFTurn",0,.19f,.089f,800,800);head.localRotation=ori;
      Capture("side",90);Capture("other",-90);Capture("back",180);Capture("quarter",32);
      var alt=Shader.Find("PetToon/1682/StationCloth");
      if(alt && alt.isSupported){
       var mr=go.GetComponentsInChildren<MeshRenderer>().Where(a=>a.gameObject.layer==30).ToArray();
       var saved=mr.Select(z=>z.sharedMaterials).ToArray();
       var use=new List<Material>();
       try{
        for(int j=0;j<mr.Length;j++){
         var materials=mr[j].sharedMaterials;
         for(int k=0;k<materials.Length;k++){
          var original=materials[k];
          if(!new[]{"M_Skirt","M_Knit","M_Rib","M_Collar","M_Tee"}.Contains(original.name))continue;
          var m=new Material(alt);use.Add(m);m.SetTexture("_BaseMap",original.GetTexture("_MainTex"));
          foreach(string s in new[]{"_UseRampShadow","_UseUV1Backface","_UseVertexShadowBias","_Cull"})if(m.HasProperty(s))m.SetFloat(s,0);
          materials[k]=m;
         }
         mr[j].sharedMaterials=materials;
        }
        log("Existing StationCloth A/B slots "+use.Count);
        Capture("Station",12,.435f,1.079f,1100,1000);
       }finally{for(int j=0;j<mr.Length;j++)mr[j].sharedMaterials=saved[j];foreach(var m in use)Object.DestroyImmediate(m);}
      }
      Capture("waist",12,.435f,1.079f,1100,1000);
      Capture("shoes",36,.31f,.26f,800,800);
      foreach(var s in new[]{"Neutral","Blink","Blink_L+Smile","Frown","Surprise","AA","IH","OU","EE","OH","LookL","Smile"}){
       ex.ResetControls();if(s!="Neutral")foreach(string keyName in s.Split('+'))ex.Set(keyName,1);ex.ApplyNow();
       Capture(s,0,.208f,.094f,640,640);
       if(s=="Neutral"){
        var mats=go.GetComponentsInChildren<MeshRenderer>().Where(a=>a.gameObject.layer==30).SelectMany(r=>r.sharedMaterials).Distinct().ToArray();
        void DisableOne(string prop,string tag){
         var vals=mats.Select(m=>m.GetFloat(prop)).ToArray();
         try{foreach(var m in mats)m.SetFloat(prop,0f);Capture(tag,0,.208f,.094f,640,640);}
         finally{for(int z=0;z<mats.Length;z++)mats[z].SetFloat(prop,vals[z]);}
        }
        DisableOne("_Ink","InkOff");DisableOne("_Occlusion","OcclusionOff");
       }
      }
      ex.ResetControls();
     }
     if(f==682)Capture("crouch",28,.49f,.74f,940,940);
    }
    log("Sample "+p.FrameCount+" peaks: "+string.Join(" ",aux.Select((n,j)=>n+"="+peaks[j].ToString("F3"))));
    if(p.FrameCount!=464||peaks.Any(b=>float.IsNaN(b)||float.IsInfinity(b)||b<.01f))throw new InvalidOperationException("Sample response");
   } finally{foreach(var sm in snapshots)Object.DestroyImmediate(sm);Object.DestroyImmediate(cam.gameObject);Object.DestroyImmediate(key.gameObject);}
  }
 }
}
