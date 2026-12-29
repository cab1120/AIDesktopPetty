using System;
using System.Collections.Generic;
using UnityEngine;

namespace Daps15 {
 // Import only. Integrate finite-radius visibility on the assembled rest mesh.
 // No live bone transforms, CPU mesh access, texture allocation or screen-space effect is needed in play.
 internal static class CharacterOcclusion {
  const int N=1536, Rays=36;
  const float scale=(N-8)/2.1f;
  sealed class Piece {
   public Mesh mesh; public int start; public int[] faces;
  }
  static void Draw(Vector3 a,Vector3 b,Vector3 c,float[] depth) {
   float ax=a.x,ay=a.y,bx=b.x-ax,by=b.y-ay,cx=c.x-ax,cy=c.y-ay;
   float area=bx*cy-by*cx;
   if(Math.Abs(area)<.002f)return;
   float r=1/area;
   int l=(int)Math.Max(0,Math.Min(ax,Math.Min(b.x,c.x))),h=(int)Math.Min(N-1,Math.Max(ax,Math.Max(b.x,c.x)));
   int bot=(int)Math.Max(0,Math.Min(ay,Math.Min(b.y,c.y))),top=(int)Math.Min(N-1,Math.Max(ay,Math.Max(b.y,c.y)));
   for(int y=bot;y<=top;y++){
    float u=((l-ax)*cy-(y-ay)*cx)*r,v=((y-ay)*bx-(l-ax)*by)*r;
    int j=y*N+l;
    for(int x=l;x<=h;x++,u+=cy*r,v-=by*r,j++)
     if(u>=0&&v>=0&&u+v<=1){
      float z=a.z+u*(b.z-a.z)+v*(c.z-a.z);
      if(z>depth[j])depth[j]=z;
     }
   }
  }
  public static void Bake(GameObject root){
   var pieces=new List<Piece>();
   var pos=new List<Vector3>();var norms=new List<Vector3>();
   foreach(var sm in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
    Mesh m=sm.sharedMesh;if(!m||m.vertexCount==0)continue;
    var idx=new List<int>();
    for(int j=0;j<m.subMeshCount;j++){
     string name=sm.sharedMaterials[j].name;
     if(!name.Contains("Eye")&&!name.Contains("Brow")&&!name.Contains("Mouth"))idx.AddRange(m.GetTriangles(j));
    }
    var mt=root.transform.worldToLocalMatrix*sm.localToWorldMatrix;
    var verts=m.vertices;var normals=m.normals;
    pieces.Add(new Piece{mesh=m,start=pos.Count,faces=idx.ToArray()});
    var rest=new List<Vector3>(verts.Length);
    for(int i=0;i<verts.Length;i++){
     var p=mt.MultiplyPoint3x4(verts[i]);rest.Add(p);
     pos.Add(p-new Vector3(0,.845f,0));norms.Add(mt.MultiplyVector(normals[i]).normalized);
    }
    m.SetUVs(2,rest);
   }
   var pt=pos.ToArray();var n=norms.ToArray();var screen=new Vector3[pt.Length];
   var sum=new Vector3[pt.Length];var depth=new float[N*N];
   for(int k=0;k<Rays;k++){
    Array.Clear(depth,0,depth.Length);
    float y=2f*(k+.5f)/Rays-1, radius=Mathf.Sqrt(1-y*y),phi=k*2.39996323f;
    var axis=new Vector3(radius*Mathf.Cos(phi),y,radius*Mathf.Sin(phi));
    var side=Vector3.Cross(Vector3.up,axis).normalized;var up=Vector3.Cross(axis,side);
    side*=scale;up*=scale;
    for(int j=0;j<pt.Length;j++){
     var p=pt[j];
     screen[j]=new Vector3(Vector3.Dot(side,p)+N/2,Vector3.Dot(up,p)+N/2,Vector3.Dot(axis,p)+1.1f);
    }
    foreach(var part in pieces){
     var ids=part.faces;int offset=part.start;
     for(int j=0;j<ids.Length;j+=3)Draw(screen[ids[j]+offset],screen[ids[j+1]+offset],screen[ids[j+2]+offset],depth);
    }
    for(int j=0;j<pt.Length;j++){
     float w=Vector3.Dot(n[j],axis); if(w<=.08f)continue;
     var a=screen[j];int x=(int)(a.x+.5f),yi=(int)(a.y+.5f);
     if(x<1||x>=N-1||yi<1||yi>=N-1)continue;
     float dz=depth[yi*N+x]-a.z;
     float occ=Mathf.Clamp01((dz-.00095f/w)/.0032f);
     sum[j]+=new Vector3(w*occ*Mathf.Clamp01(1-dz/.11f),w*occ*Mathf.Clamp01(1-dz/.037f),w);
    }
   }
   for(int j=0;j<pt.Length;j++)sum[j]/=Mathf.Max(.01f,sum[j].z);
   // Position weld for UV splits, then two local diffusion passes to quiet sub-pixel folds.
   var weld=new Dictionary<Vector3Int,int>();var map=new int[pt.Length];
   for(int j=0;j<pt.Length;j++){
    var key=Vector3Int.RoundToInt(pt[j]*12000);
    if(!weld.TryGetValue(key,out int idx)){idx=weld.Count;weld.Add(key,idx);}
    map[j]=idx;
   }
   var avg=new Vector3[weld.Count];
   for(int pass=0;pass<3;pass++){
    Array.Clear(avg,0,avg.Length);
    for(int j=0;j<pt.Length;j++)avg[map[j]]+=sum[j]*6;
    foreach(var piece in pieces){
     var faces=piece.faces;
     for(int j=0;j<faces.Length;j+=3){
      int x=faces[j]+piece.start,y=faces[j+1]+piece.start,z=faces[j+2]+piece.start;
      avg[map[x]]+=sum[y]+sum[z]; avg[map[y]]+=sum[x]+sum[z]; avg[map[z]]+=sum[x]+sum[y];
     }
    }
    for(int j=0;j<pt.Length;j++)sum[j]=avg[map[j]]/Mathf.Max(.01f,avg[map[j]].z);
   }
   foreach(var piece in pieces){
    var data=new Color32[piece.mesh.vertexCount];
    for(int j=0;j<data.Length;j++){
     var v=sum[j+piece.start];
     data[j]=new Color(Mathf.Clamp01(v.x),Mathf.Clamp01(v.y),.5f+.5f*n[j+piece.start].y,1);
    }
    piece.mesh.colors32=data;
   }
  }
 }
}
