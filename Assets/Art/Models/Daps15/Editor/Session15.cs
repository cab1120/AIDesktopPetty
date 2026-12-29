using UnityEngine;
using UnityEditor;
using System;
using System.IO;
using System.Linq;
using System.Text;
using Object=UnityEngine.Object;
namespace Daps15 {
 public static class Session15 {
  const string Dir="Library/Daps15QA/";
  const string Controller="Assets/Art/Animations/IrohaAnimatorController.controller";
  static Animator a; static D14Expression face; static D14Motion physics;
  static int ix=-1,frame=-1,last=-1,count; static string[] states={"Locomotion","Locomotion","Stretch","Sit","BuyDrinkRed","BuyDrink"};
  static string[] views={"Idle","Walk","Stretch","Sit","Red","Drink"};
  static D14DynamicsCheck.ContactSummary contacts;static int duration;static float maxGap;
  static float maxArm,maxLeg,maxPony,pre,post,root,ear,maxAngle;
  static Quaternion arm,leg; static Vector3 pos; static int probes,hits;
  static void Write(string text){File.AppendAllText(Dir+"Session.txt",text+"\n");Debug.Log("D15 "+text);}
  static void Need(bool pass,string msg){if(!pass)throw new InvalidOperationException(msg);}
  static Transform Bone(HumanBodyBones b)=>a.GetBoneTransform(b);
  public static void Begin(GameObject old){
   old.SetActive(false);
   var actor=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(D14Setup.Prefab));
   a=actor.GetComponent<Animator>();a.runtimeAnimatorController=AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(Controller);
   a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
   Need(a.runtimeAnimatorController!=null&&a.isHuman&&a.avatar.isValid&&!a.applyRootMotion,"Humanoid runtime");
   face=actor.GetComponent<D14Expression>();physics=actor.GetComponent<D14Motion>();
   face.ResetControls();physics.ResetMotion();pos=a.transform.position;
   File.WriteAllText(Dir+"Session.txt","Unity "+Application.unityVersion+" / "+SystemInfo.graphicsDeviceName+" / Play Mode\n"+Controller+" / Avatar "+a.avatar.name+" / applyRootMotion=false\n",new UTF8Encoding(false));
   Write("Human slots "+Enumerable.Range(0,(int)HumanBodyBones.LastBone).Count(j=>Bone((HumanBodyBones)j)!=null)+" / mesh readback disabled "+actor.GetComponentsInChildren<SkinnedMeshRenderer>().Count(r=>!r.sharedMesh.isReadable));
   a.Rebind();a.Update(0);a.SetFloat("ActionPlaybackSpeed",1);
   Next();
  }
  static void Next(){
   contacts=new D14DynamicsCheck.ContactSummary();ix++;frame=0;Time.captureFramerate=ix%2==0?30:60;
   a.SetFloat("Speed",ix==1?1:0);
   int hash=Animator.StringToHash("Base Layer."+states[ix]);Need(a.HasState(0,hash),states[ix]);
   a.Play(hash,0,0);a.Update(0);a.GetComponent<D15Ground>().Align();physics.ResetMotion();
   arm=Bone(HumanBodyBones.RightUpperArm).localRotation;leg=Bone(HumanBodyBones.LeftLowerLeg).localRotation;
   maxArm=maxLeg=maxPony=pre=post=ear=0;probes=hits=0;maxGap=0;
  }
  // Check skinned triangles at review frames, independently of spring capsules.
  // Target masks are selected by influence on a 10 cm translation; restore before rendering.
  struct Tri {
   public Vector3 p,q,r,lo,hi;
   public Tri(Vector3 p, Vector3 q, Vector3 r){
    this.p=p;this.q=q;this.r=r;
    lo=Vector3.Min(p,Vector3.Min(q,r));hi=Vector3.Max(p,Vector3.Max(q,r));
   }
   bool Cut(Vector3 o,Vector3 end){
    Vector3 e=q-p,f=r-p,d=end-o,h=Vector3.Cross(d,f),w=o-p;
    float det=Vector3.Dot(e,h); if(Mathf.Abs(det)<1e-13f)return false;
    float u=Vector3.Dot(w,h)/det;if(u<0 || u>1)return false;
    h=Vector3.Cross(w,e);float v=Vector3.Dot(d,h)/det;if(v<0 || u+v>1)return false;
    float t=Vector3.Dot(f,h)/det;return t>0&&t<1;
   }
   public bool Meets(Tri b){
    if(b.lo.x>hi.x || b.lo.y>hi.y || b.lo.z>hi.z || b.hi.x<lo.x || b.hi.y<lo.y || b.hi.z<lo.z)return false;
    return Cut(b.p,b.q)||Cut(b.q,b.r)||Cut(b.r,b.p)||b.Cut(p,q)||b.Cut(q,r)||b.Cut(r,p);
   }
  }
  static Tri[] Skin(string name,Transform target,int minSub=0){
   var sm=a.GetComponentsInChildren<SkinnedMeshRenderer>().Single(s=>s.name==name);
   var m0=new Mesh();var m1=new Mesh();
   try{
    sm.BakeMesh(m0,false);var v=m0.vertices;var selected=new bool[v.Length];
    if(target){
     var home=target.localPosition;
     try{ target.position+=Vector3.up*.10f; sm.BakeMesh(m1,false); }
     finally{target.localPosition=home;}
     var v1=m1.vertices;
     for(int i=0;i<v.Length;++i)selected[i]=(v1[i]-v[i]).sqrMagnitude>.000025f;
    }
    for(int i=0;i<v.Length;++i)v[i]=sm.transform.TransformPoint(v[i]);
    var tris=new System.Collections.Generic.List<Tri>();
    for(int j=minSub;j<m0.subMeshCount;j++){
     var idx=m0.GetTriangles(j);
     for(int k=0;k<idx.Length;k+=3){
      int x=idx[k],y=idx[k+1],z=idx[k+2];
      if(!target||selected[x]||selected[y]||selected[z])tris.Add(new Tri(v[x],v[y],v[z]));
     }
    }
    Need(tris.Count>0,"No triangles for "+name);return tris.ToArray();
   }finally{Object.Destroy(m0);Object.Destroy(m1);}
  }
  static void TestLocks(){
   var hand=Skin("D14Body",Bone(HumanBodyBones.RightHand));
   var collar=Skin("D14Knit",null,2);
   foreach(var id in new[]{"Lock.R","Lock.L"}){
    var bone=a.GetComponentsInChildren<Transform>().Single(z=>z.name==id||z.name==id.Replace('.','_'));
    var strands=Skin("D14Hair",bone);
    int Crossings(Tri[] set){
     var lo=set.Aggregate(set[0].lo,(l,t)=>Vector3.Min(l,t.lo));var hi=set.Aggregate(set[0].hi,(l,t)=>Vector3.Max(l,t.hi));
     int hits=0;
     foreach(var s in strands){
      if(s.lo.x>hi.x || s.lo.y>hi.y || s.lo.z>hi.z || s.hi.x<lo.x || s.hi.y<lo.y || s.hi.z<lo.z)continue;
      foreach(var t in set)if(s.Meets(t))++hits;
     }
     return hits;
    }
    int handCuts=Crossings(hand),foldCuts=Crossings(collar);
    Write(views[ix]+frame+" skinned triangle crossings "+id+" ("+strands.Length+") / RightHand ("+hand.Length+") = "+handCuts+" / Collar+Trim ("+collar.Length+") = "+foldCuts);
    Need(handCuts==0 && foldCuts==0,"Strand contact at "+id+" "+views[ix]+frame);
   }
  }
  static void Snap(string name,float yaw,float size,Vector3 centre){
   var cam=Camera.main;var before=RenderTexture.active;var p=cam.transform.position;var rot=cam.transform.rotation;
   var old=cam.orthographicSize;var dir=Quaternion.Euler(0,yaw,0)*Vector3.forward;
   var rt=RenderTexture.GetTemporary(864,1008,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
   var image=new Texture2D(864,1008,TextureFormat.RGB24,false);
   try{
    cam.orthographicSize=size; cam.transform.SetPositionAndRotation(centre+dir*4,Quaternion.LookRotation(-dir));
    cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
    image.ReadPixels(new Rect(0,0,864,1008),0,0);image.Apply(); File.WriteAllBytes(Dir+name+".png",image.EncodeToPNG());
   } finally{cam.targetTexture=null;cam.orthographicSize=old;cam.transform.SetPositionAndRotation(p,rot);RenderTexture.active=before;RenderTexture.ReleaseTemporary(rt);Object.Destroy(image);}
  }
  static void Grip(){
   using(var h=new HumanPoseHandler(a.avatar,a.transform)){
    var neutral=new HumanPose();h.GetHumanPose(ref neutral);var grip=neutral;grip.muscles=(float[])neutral.muscles.Clone();
    var digits=Enumerable.Range((int)HumanBodyBones.LeftThumbProximal,30).Select(i=>Bone((HumanBodyBones)i)).ToArray();
    Need(digits.All(t=>t),"30 fingers");
    var initial=digits.Select(t=>t.localRotation).ToArray();
    int n=0;
    for(int i=0;i<grip.muscles.Length;i++)if(HumanTrait.MuscleName[i].Contains("Stretched")){grip.muscles[i]=-.65f;n++;}
    h.SetHumanPose(ref grip);face.ApplyNow();
    var rotations=digits.Select((t,i)=>Quaternion.Angle(initial[i],t.localRotation)).ToArray();
    var hand=Bone(HumanBodyBones.RightHand);
    Snap("Grip",-48,.138f,hand.position+new Vector3(-.02f,-.022f,.01f));
    Snap("GripSide",95,.15f,hand.position+new Vector3(-.02f,-.032f,.01f));h.SetHumanPose(ref neutral);face.ApplyNow();
    float drift=digits.Select((t,i)=>Quaternion.Angle(initial[i],t.localRotation)).Max();
    Write("Grip stretch muscles="+n+" / L,R changed >2deg="+rotations.Take(15).Count(x=>x>2)+","+rotations.Skip(15).Count(x=>x>2)+" peak="+rotations.Max().ToString("F2")+"deg restored="+drift.ToString("F3")+"deg");
    Need(n==30&&rotations.Take(15).Count(x=>x>2)>=12&&rotations.Skip(15).Count(x=>x>2)>=12&&drift<2,"Grip response");
   }
  }
  public static bool Advance(){
   if(last==Time.frameCount)return false;last=Time.frameCount;
   int hz=ix%2==0?30:60;
   if(Time.deltaTime<.001)return false;
   if(frame==0){
    var clips=a.GetCurrentAnimatorClipInfo(0); duration=Mathf.Clamp(Mathf.CeilToInt(a.GetCurrentAnimatorStateInfo(0).length*hz),2*hz,16*hz); Write("state length sec "+a.GetCurrentAnimatorStateInfo(0).length.ToString("F2"));
    Need(clips.Length>0&&clips.All(k=>k.clip.humanMotion),"non-Human clip "+views[ix]);
    Write(views[ix]+" "+hz+" Hz / "+states[ix]+" / "+string.Join(", ",clips.Select(c=>c.clip.name+" w="+c.weight.ToString("F2"))));
   }
   frame++;count++;
   maxArm=Mathf.Max(maxArm,Quaternion.Angle(arm,Bone(HumanBodyBones.RightUpperArm).localRotation));
   maxLeg=Mathf.Max(maxLeg,Quaternion.Angle(leg,Bone(HumanBodyBones.LeftLowerLeg).localRotation));
   maxAngle=Mathf.Max(maxAngle,maxArm,maxLeg);
   maxPony=Mathf.Max(maxPony,physics.GetOffsetDegrees("Pony4"));ear=Mathf.Max(ear,physics.GetOffsetDegrees("Ear.L"));
   probes+=physics.LastProbes;hits+=physics.LastContacts;
   pre=Mathf.Max(pre,physics.LastDepthBeforeMM);post=Mathf.Max(post,physics.LastDepthAfterMM);
   contacts.Record(physics,frame);root=Mathf.Max(root,Vector3.Distance(pos,a.transform.position));
   face.Smile=ix==0?.32f:0;face.Blink=ix==0&&frame>=5&&frame<9?1:0;face.AA=ix==4?.42f:0;
   var hip=Bone(HumanBodyBones.Hips).position;
   if(ix==0&&(frame==8||frame==18))TestLocks();
   if(ix==0&&frame==8)Snap("BlinkLive",0,.294f,Bone(HumanBodyBones.Head).position+Vector3.up*.018f);
   if(ix==0&&frame==18){
    Snap("IdleDetail",0,.33f,Bone(HumanBodyBones.Head).position-Vector3.up*.072f);
    Snap("IdleLeft",-38,.36f,Bone(HumanBodyBones.Head).position-Vector3.up*.101f);
    Snap("IdleSide",64,.32f,Bone(HumanBodyBones.Head).position-Vector3.up*.072f);
   }
   if(frame==(ix==1?19:ix==2?39:ix==3?duration*48/100:ix==0?18:duration*56/100)){
    Snap(views[ix],new float[]{0,42,-20,75,-32,25}[ix],ix==2?1.08f:.96f,new Vector3(hip.x,ix==3||ix==4?.79f:.91f,hip.z));
   }
   if(frame%10==0){
    var sm=a.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r=>r.name=="D14Footwear");
    var snap=new Mesh();sm.BakeMesh(snap,false);
    var gap=snap.vertices.Min(v=>sm.transform.TransformPoint(v).y)-a.transform.position.y;Object.Destroy(snap);
    maxGap=Mathf.Max(maxGap,Mathf.Abs(gap)*1000);
   }
   if((ix==4 && (frame==351 || frame==376)) || (ix==5&&frame==662)){
    TestLocks();Write(views[ix]+frame+" probe depth mm "+physics.LastDepthBeforeMM.ToString("F4")+" -> "+physics.LastDepthAfterMM.ToString("F4")+" "+physics.LastContacts+" contact bones");
    if(frame==351)Snap("RedCollar",-26,.35f,Bone(HumanBodyBones.Head).position-Vector3.up*.16f);
    Snap(views[ix]+frame+"Side",78,.353f,Bone(HumanBodyBones.Head).position-Vector3.up*.085f);
    Snap(views[ix]+frame,29,.443f,Bone(HumanBodyBones.Head).position-Vector3.up*.084f);
   }
   if(ix==4&&frame==hz*6)Snap("RedSide",82,.99f,new Vector3(hip.x,.76f,hip.z));
   if(frame<duration)return false;
   Need(maxGap<2,"sole gap");
   Write(contacts.ToString());Write("Sole |max gap| mm sampled every 10th frame "+maxGap.ToString("F3"));
   Write(string.Format("samples={0} arm={1:F2} knee={2:F2} pony4={3:F2} ear={4:F2} deg / probes={5} hits={6} / max proxy depth mm {7:F3} -> {8:F3}",frame,maxArm,maxLeg,maxPony,ear,probes,hits,pre,post));
   Need(physics.Ready&&probes>0&&post<.5f&&post<=pre+.002f&&root<.001f,"live contacts/root");
   if(ix==1)Need(maxLeg>8,"No leg animation");
   if(ix==3||ix==4)Snap(views[ix]+"End",ix==3?65:0,1.08f,new Vector3(hip.x,.88f,hip.z)); if(ix<states.Length-1){Next();return false;}
   Need(maxAngle>12,"joint travel");Grip();
   Write("Observed "+count+" frames / world root drift mm "+(root*1000).ToString("F4"));
   Write("RESULT PASS");return true;
  }
 }
}
