using UnityEngine;
using System;
using System.Collections.Generic;
namespace Daps15 {
 // An extra UV stream only on D14Hair. No changes to the FBX, source normals,
 // seam indices, offsets or weights. The local frame follows the skinned tangent.
 internal static class HairFlow {
  public const string Source="Assets/Art/Models/Daps15/Editor/HairFlow.cs";
  static int Root(int[] par,int i) {
   while(par[i]!=i){ par[i]=par[par[i]]; i=par[i]; }
   return i;
  }
  static float Ease(float x,float a,float b){return Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));}
  sealed class Guide {
   public Vector3 lo=Vector3.one*8,hi=-Vector3.one*8;
   public Vector2 min=Vector2.one,max=Vector2.zero;
   public Dictionary<int,Vector2> rows=new Dictionary<int,Vector2>();
   public List<int> ids=new List<int>();
  }
  public static void Bake(SkinnedMeshRenderer sm) {
   if(sm.name!="D14Hair")return;
   var m=sm.sharedMesh;
   var rest=new List<Vector3>();m.GetUVs(2,rest);
   var st=m.uv;var nn=m.normals;var tan=m.tangents;
   int count=st.Length;
   if(rest.Count!=count||nn.Length!=count||tan.Length!=count)throw new InvalidOperationException("Missing hair basis");
   var par=new int[count];for(int i=0;i<count;i++)par[i]=i;
   var used=new bool[count];var stream=new Vector4[count];
   for(int mat=0;mat<m.subMeshCount;mat++){
    if(!sm.sharedMaterials[mat].name.EndsWith("_Hair",StringComparison.Ordinal))continue;
    var tr=m.GetTriangles(mat);
    for(int j=0;j<tr.Length;j+=3){
     int a=tr[j],b=tr[j+1],c=tr[j+2];used[a]=used[b]=used[c]=true;
     int r=Root(par,a);par[Root(par,b)]=r;par[Root(par,c)]=r;
    }
   }
   var map=new Dictionary<int,Guide>();var pieces=new List<Guide>();
   for(int i=0;i<count;i++){
    if(!used[i])continue;int key=Root(par,i);
    if(!map.TryGetValue(key,out var g)){g=new Guide();map.Add(key,g);pieces.Add(g);}
    g.ids.Add(i);g.lo=Vector3.Min(g.lo,rest[i]);g.hi=Vector3.Max(g.hi,rest[i]);
    g.min=Vector2.Min(g.min,st[i]);g.max=Vector2.Max(g.max,st[i]);
    int row=Mathf.RoundToInt(st[i].y*100000);
    if(!g.rows.TryGetValue(row,out var b))b=new Vector2(1,0);
    g.rows[row]=new Vector2(Mathf.Min(st[i].x,b.x),Mathf.Max(st[i].x,b.y));
   }
   if(pieces.Count<50)throw new InvalidOperationException("Hair section missing");
   var root=sm.transform;while(root.parent!=null)root=root.parent;
   var mt=root.worldToLocalMatrix*sm.localToWorldMatrix;
   int mark=0,hits=0;
   foreach(var g in pieces){
    mark++;
    bool pony=g.lo.y<1.20f&&g.hi.z<.005f;
    bool longSide=g.lo.y<1.32f&&g.hi.z>.02f;
    foreach(int i in g.ids){
     Vector3 p=rest[i],n=mt.MultiplyVector(nn[i]).normalized,t=mt.MultiplyVector(tan[i]).normalized;
     Vector3 b=Vector3.Cross(n,t).normalized*tan[i].w*(mt.determinant<0?-1f:1f);
     var range=g.rows[Mathf.RoundToInt(st[i].y*100000)];
     bool ordered=g.rows.Count<g.ids.Count*.56f&&range.y-range.x>.00002f;
     float x=ordered?Mathf.InverseLerp(range.x,range.y,st[i].x):Mathf.InverseLerp(g.min.x,g.max.x,st[i].x);
     float y=Mathf.InverseLerp(g.min.y,g.max.y,st[i].y);
     // Three smooth proxy surfaces. Retain some of the local facets for overlap and sharp tips.
     var head=new Vector3(p.x/.115f,(p.y-1.521f)/.133f,(p.z+.032f)/.113f).normalized;
     var cheek=new Vector3(3.65f*p.x,.06f,.96f).normalized;
     var tie=new Vector3(p.x/.094f,(p.y-1.565f)/.109f,(p.z+.154f)/.115f).normalized;
     float tailZ=Mathf.Lerp(-.246f,-.186f,Ease(p.y,1.10f,1.52f));
     var tail=new Vector3(p.x/.146f,.08f,(p.z-tailZ)/.082f).normalized;
     var guide=Vector3.Lerp(head,tie,Ease(p.z,-.092f,-.171f)*Ease(p.y,1.438f,1.57f)).normalized;
     if(pony)guide=Vector3.Lerp(tail,tie,Ease(p.y,1.454f,1.615f)).normalized;
     if(longSide||p.z>.025f)guide=Vector3.Lerp(guide,cheek,Ease(p.y,1.544f,1.423f)).normalized;
     if(Vector3.Dot(guide,n)<0)guide=-guide;
     float blend=(pony?.54f:longSide?.64f:.70f);
     if(g.ids.Count<70)blend*=.48f;
     Vector3 smooth=Vector3.Lerp(n,guide,blend).normalized;
     var slope=Vector2.ClampMagnitude(new Vector2(Vector3.Dot(smooth,t),Vector3.Dot(smooth,b)),.936f);
     stream[i]=new Vector4(slope.x,slope.y,x,mark+.04f+.92f*y);hits++;
    }
   }
   m.SetUVs(3,new List<Vector4>(stream));
   Debug.Log("D17 flow islands "+pieces.Count+" hair vertices "+hits+" / "+count);
  }
 }
}
