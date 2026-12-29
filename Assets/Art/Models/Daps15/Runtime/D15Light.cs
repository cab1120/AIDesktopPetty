using UnityEngine;
using System.Linq;
namespace Daps15 {
 [DisallowMultipleComponent,DefaultExecutionOrder(510)]
 public sealed class D15Light:MonoBehaviour {
  [SerializeField] Transform head;
  [SerializeField] Renderer skin;
  [SerializeField] Vector3 forward,up;
  static readonly int F=Shader.PropertyToID("_StationHeadForwardWS"),U=Shader.PropertyToID("_StationHeadUpWS");
  MaterialPropertyBlock block;
  public void Calibrate(Animator a){
   head=a.GetBoneTransform(HumanBodyBones.Head);
   skin=GetComponentsInChildren<SkinnedMeshRenderer>().Single(r=>r.sharedMesh.blendShapeCount==92);
   forward=head.InverseTransformDirection(transform.forward);up=head.InverseTransformDirection(transform.up);
   Apply();
  }
  void LateUpdate(){Apply();}
  [Tooltip("Reduce double occlusion on this character in the Town Spring camera only.")]
  public bool softenTownContact=true;
  TownContact contact;
  void OnEnable(){
   if(head&&skin)Apply();
   if(Application.isPlaying)contact=new TownContact(this);
  }
  void OnDisable(){contact?.Dispose();contact=null;}
  public void Apply(Renderer other=null){
   if(!head||!skin)return;
   var f=head.TransformDirection(forward);var u=head.TransformDirection(up);
   if(block==null)block=new MaterialPropertyBlock();
   var target=other?other:skin;target.GetPropertyBlock(block);
   block.SetVector(F,new Vector4(f.x,f.y,f.z,1));block.SetVector(U,new Vector4(u.x,u.y,u.z,1));
   target.SetPropertyBlock(block);
  }
 }
}
