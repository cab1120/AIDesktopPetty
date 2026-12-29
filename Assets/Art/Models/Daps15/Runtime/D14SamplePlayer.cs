using System;
using System.Linq;
using UnityEngine;

namespace Daps15
{
 // Sample primary animation only. Local joint deltas in the exported rest frame.
 public sealed class D14SamplePlayer : MonoBehaviour {
  public TextAsset primary;
  public bool loop = false;
  public bool showExpressions = true;
  [Serializable] public class Pose { public float[] v; }
  [Serializable] public class ClipData { public string[] names; public Pose[] frames; }
  ClipData clip;
  Transform[] bones;
  Quaternion[] rest;
  Vector3 origin;
  float elapsed;
  D14Expression face;
  public int FrameCount => clip.frames.Length;
  public int Frame {get;private set;}
  public void Prepare(TextAsset data) {
   primary=data;
   clip=JsonUtility.FromJson<ClipData>(data.text);
   var ts=GetComponentsInChildren<Transform>();
   bones=clip.names.Select(s=>ts.Single(b=>b.name==s)).ToArray();
   rest=bones.Select(b=>b.localRotation).ToArray();
   origin=bones[0].localPosition;face=GetComponent<D14Expression>();
  }
  void Start(){ if(clip==null)Prepare(primary); }
  void Update(){
   if(clip==null)return;
   float time=elapsed*24;
   if(loop)time%=FrameCount;else time=Mathf.Min(time,FrameCount-1);
   Sample(time);
   elapsed+=Time.deltaTime;
  }
  public void Sample(float time){
   int i=Mathf.FloorToInt(time);
   float t=time-i;
   Frame=i+481;
   var a=clip.frames[i].v;var b=clip.frames[Mathf.Min(i+1,FrameCount-1)].v;
   var p=Vector3.Lerp(new Vector3(-a[0],a[1],a[2]),new Vector3(-b[0],b[1],b[2]),t);
   bones[0].localPosition=origin+p/Mathf.Abs(bones[0].parent.lossyScale.x);
   for(int k=0;k<bones.Length;k++){
    int j=k*4+3;
    bones[k].localRotation=rest[k]*Quaternion.Slerp(
     new Quaternion(a[j],a[j+1],a[j+2],a[j+3]),new Quaternion(b[j],b[j+1],b[j+2],b[j+3]),t);
   }
   if(showExpressions && face) {
    face.Blink=Mathf.Clamp01(1.08f-Mathf.Abs((time+12)%68-34)/3);
    face.Smile=Mathf.Clamp01(1-Mathf.Abs(time-78)/18);
    face.AA=Mathf.Clamp01(1-Mathf.Abs(time-287)/12);
   }
  }
 }
}
