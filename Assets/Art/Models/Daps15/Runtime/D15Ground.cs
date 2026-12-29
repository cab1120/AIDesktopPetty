using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
namespace Daps15 {
 [DefaultExecutionOrder(280),DisallowMultipleComponent]
 public sealed class D15Ground:MonoBehaviour {
  [SerializeField] Transform hips;
  [SerializeField] Quaternion leftBase;
  [SerializeField] Transform[] anchors;
  [SerializeField] Vector3[] probes;
  [Tooltip("For the six grounded states of Iroha only. Disabled for jump clips and the P14 replay.")]
  public bool matchIroha=true;
  [Tooltip("Maximum sleeve clearance for relaxed arms only. Reduce to zero for bespoke hand targets.")]
  [Range(0,27)] public float clearanceDegrees=19;
  [SerializeField] float[] toeWeight;
  [SerializeField] Transform[] toeBones;
  [SerializeField] Vector3[] toePoints;
  public float LastLift {get;private set;}
  Animator animator;
  [SerializeField] SkinnedMeshRenderer knit;
  [SerializeField] int foldL=-1,foldR=-1;
  [Tooltip("Optional custom controller with the same grounded Base Layer states as Iroha.")]
  public RuntimeAnimatorController controller;
  [SerializeField] SkinnedMeshRenderer top;
  Mesh observed,observedTop;
  int placket=-1,strap=-1,observedTopCount=-1;
  int observedCount=-1;
  public bool HasCollar=>knit && observed && foldL>=0 && foldR>=0 && foldL<observed.blendShapeCount && foldR<observed.blendShapeCount;
  void Resolve(){
   var t=top?top.sharedMesh:null;
   int countTop=t?t.blendShapeCount:0;
   if(t!=observedTop || countTop!=observedTopCount){
    observedTop=t;observedTopCount=countTop;
    strap=t?t.GetBlendShapeIndex("D16_Shoulder_L"):-1;
   }
   var m=knit?knit.sharedMesh:null;
   int count=m?m.blendShapeCount:0;
   if(m==observed && count==observedCount)return;
   observed=m;observedCount=count;
   foldL=m?m.GetBlendShapeIndex("D15_Collar_L"):-1;
   foldR=m?m.GetBlendShapeIndex("D15_Collar_R"):-1;
   placket=m?m.GetBlendShapeIndex("D16_Placket_R"):-1;
  }
  void SetFold(int i,float w){
   if(knit && knit.sharedMesh && i>=0 && i<knit.sharedMesh.blendShapeCount)knit.SetBlendShapeWeight(i,w);
  }
  void SetStrap(float w){
   if(top && top.sharedMesh && strap>=0 && strap<top.sharedMesh.blendShapeCount)
    top.SetBlendShapeWeight(strap,w);
  }
  static RuntimeAnimatorController BaseController(RuntimeAnimatorController c){
   for(int d=0;c && c is AnimatorOverrideController o;d++){
    if(d>=16)return null;
    c=o.runtimeAnimatorController;
   }
   return c;
  }
  bool Supports(RuntimeAnimatorController c){
   var active=BaseController(c);
   if(!active)return false;
   return controller ? active==BaseController(controller) : active.name=="IrohaAnimatorController";
  }
  void FindTop(){
   if(!top)top=GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(z=>z.name=="D14TopSkirt");
  }
  public void MeasureStand(Animator a){
   knit=GetComponentsInChildren<SkinnedMeshRenderer>().Single(z=>z.name=="D14Knit");
   FindTop();
   Resolve();
   if(foldL<0||foldR<0)throw new Exception("Import-time collar shapes missing");
   leftBase=a.GetBoneTransform(HumanBodyBones.LeftUpperArm).localRotation;
   animator=a;hips=a.GetBoneTransform(HumanBodyBones.Hips);
   var shoes=GetComponentsInChildren<SkinnedMeshRenderer>().Single(z=>z.name=="D14Footwear");
   var m=new Mesh();shoes.BakeMesh(m,false);
   try{
    var v=m.vertices.Select(i=>transform.InverseTransformPoint(shoes.transform.TransformPoint(i))).ToArray();
    var points2=new List<Vector3>();var weights=new List<float>();var toes=new List<Transform>();var pts=new List<Vector3>();var bones=new List<Transform>();
    for(int s=-1;s<=1;s+=2){
     var foot=a.GetBoneTransform(s<0?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot);
     var toe=a.GetBoneTransform(s<0?HumanBodyBones.LeftToes:HumanBodyBones.RightToes);
     var org=toe.position;
     Vector3[] copy;
     try{toe.position+=transform.up*.1f; shoes.BakeMesh(m,false);copy=m.vertices;}
     finally{toe.position=org;}
     var candidates=Enumerable.Range(0,v.Length).Where(i=>v[i].x*s>0 && v[i].y<.052f).ToArray();
     foreach(var cell in candidates.GroupBy(i=>new Vector2Int(Mathf.RoundToInt(v[i].x*170),Mathf.RoundToInt(v[i].z*190)))){
      int i=cell.OrderBy(j=>v[j].y).First();
      var world=transform.TransformPoint(v[i]);var shift=shoes.transform.TransformPoint(copy[i])-world;
      bones.Add(foot);pts.Add(foot.InverseTransformPoint(world));
      weights.Add(Mathf.Clamp01(Vector3.Dot(shift,transform.up)*10f));toes.Add(toe);points2.Add(toe.InverseTransformPoint(world));
     }
    }
    toeWeight=weights.ToArray();toeBones=toes.ToArray();toePoints=points2.ToArray();anchors=bones.ToArray();probes=pts.ToArray();
    if(anchors.Length<8)throw new Exception("Sole anchors incomplete");
   }finally{DestroyImmediate(m);}
  }
  // On a dropped shoulder the upper-arm twist can bury the front corner of
  // the sailor collar. Retain the forearm world orientation and wrist path.
  void Roll(Transform arm,Transform elbow){
   float w=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.60f,.88f,Vector3.Dot((arm.position-elbow.position).normalized,transform.up)));
   if(w<=0||clearanceDegrees<=0)return;
   var preserve=elbow.rotation;
   var q=Quaternion.Inverse(leftBase)*arm.localRotation;
   float drop=Mathf.Atan2(2*(q.x*q.y+q.w*q.z),1-2*(q.y*q.y+q.z*q.z));
   float extension=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.075f,.81f,drop));
   arm.rotation=Quaternion.AngleAxis(w*extension*30f,(elbow.position-arm.position).normalized)*arm.rotation;
   elbow.rotation=preserve;
  }
  void Sleeve(Transform arm,Transform elbow,Vector3 axis){
   if(clearanceDegrees<=0)return;var dir=(elbow.position-arm.position).normalized;
   var dot=Vector3.Dot(axis,dir);
   var weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.60f,.89f,-Vector3.Dot(dir,transform.up)));
   var angle=Mathf.Clamp(clearanceDegrees-Mathf.Asin(Mathf.Clamp(dot,-1,1))*Mathf.Rad2Deg,0,23);
   if(weight*angle>.01f)arm.rotation=Quaternion.AngleAxis(weight*angle,Vector3.Cross(dir,axis))*arm.rotation;
  }
  void Awake(){FindTop();Resolve();animator=GetComponent<Animator>();}
  void LateUpdate(){Align();}
  public void Align(){
   if(!animator)animator=GetComponent<Animator>();
   Resolve();SetFold(foldL,0);SetFold(foldR,0);SetFold(placket,0);SetStrap(0);
   if(!matchIroha||!animator||!animator.isInitialized||!Supports(animator.runtimeAnimatorController))return;
   var state=animator.GetCurrentAnimatorStateInfo(0);
   if(!state.IsName("Base Layer.Locomotion")&&!state.IsName("Base Layer.Sit")&&!state.IsName("Base Layer.Stretch")&&!state.IsName("Base Layer.BuyDrink")&&!state.IsName("Base Layer.BuyDrinkRed"))return;
   {
    var left=animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);var right=animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
    var axis=(right.position-left.position).normalized;
    Sleeve(left,animator.GetBoneTransform(HumanBodyBones.LeftLowerArm),-axis);
    Sleeve(right,animator.GetBoneTransform(HumanBodyBones.RightLowerArm),axis);
    if(knit){
     Roll(left,animator.GetBoneTransform(HumanBodyBones.LeftLowerArm));
     float Down(Transform arm,HumanBodyBones b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.74f,Vector3.Dot((arm.position-animator.GetBoneTransform(b).position).normalized,transform.up)));
     SetFold(foldL,Down(left,HumanBodyBones.LeftLowerArm)*100f);
     SetFold(foldR,Down(right,HumanBodyBones.RightLowerArm)*100f);
     var wrist=animator.GetBoneTransform(HumanBodyBones.RightHand);
     var elbow=animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
     var sternum=animator.GetBoneTransform(HumanBodyBones.UpperChest);
     if(wrist && elbow && sternum){
      Vector3 upAxis=transform.up;
      float height=Vector3.Dot(wrist.position-sternum.position,upAxis)/Mathf.Max(.001f,animator.humanScale);
      float bend=Vector3.Dot((wrist.position-elbow.position).normalized,upAxis);
      float reach=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.17f,-.036f,height))
                 *Mathf.SmoothStep(0,1,Mathf.InverseLerp(.04f,.49f,bend));
      SetFold(placket,100f*reach);
      SetStrap(100f*reach*Down(left,HumanBodyBones.LeftLowerArm));
     }
    }
   }
   var up=transform.up;float low=float.PositiveInfinity; var origin=transform.position;
   for(int i=0;i<anchors.Length;i++)low=Mathf.Min(low,Vector3.Dot(up,Vector3.Lerp(anchors[i].TransformPoint(probes[i]),toeBones[i].TransformPoint(toePoints[i]),toeWeight[i])-origin));
   if(float.IsInfinity(low)||float.IsNaN(low)||Mathf.Abs(low)>2.1f)return;
   LastLift=-low;hips.position-=up*low;
  }
 }
}
