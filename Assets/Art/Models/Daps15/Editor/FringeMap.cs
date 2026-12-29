using UnityEngine;
using UnityEditor;
using System.Linq;
using System.IO;
namespace Daps15 {
 // Project the character's own fringe in its rest plane, with sparse taps in
 // the fragment stage for directional displacement. No per-frame camera.
 static class FringeMap {
  const int N=512;
  internal static void Make(GameObject actor){
   var sm=actor.GetComponentsInChildren<SkinnedMeshRenderer>().Single(x=>x.name=="D14Hair");
   var m=new Mesh();
   try {
    sm.BakeMesh(m,false);
    var p=m.vertices;var v=m.GetTriangles(0);
    var mt=actor.transform.worldToLocalMatrix*sm.localToWorldMatrix;
    var alpha=new Color32[N*N];
    for(int i=0;i<p.Length;i++){
     var a=mt.MultiplyPoint3x4(p[i]);
     p[i]=new Vector3((a.x+.125f)*4*N,(a.y-1.36f)*4*N,a.z);
    }
    for(int i=0;i<v.Length;i+=3){
     var a=p[v[i]];var b=p[v[i+1]];var c=p[v[i+2]];
     if(Mathf.Max(a.z,Mathf.Max(b.z,c.z))<.048f)continue;
     int x0=Mathf.Max(0,(int)Mathf.Min(a.x,Mathf.Min(b.x,c.x))),y0=Mathf.Max(0,(int)Mathf.Min(a.y,Mathf.Min(b.y,c.y)));
     int x1=Mathf.Min(N-1,(int)Mathf.Max(a.x,Mathf.Max(b.x,c.x))),y1=Mathf.Min(N-1,(int)Mathf.Max(a.y,Mathf.Max(b.y,c.y)));
     b-=a;c-=a;
     float div=b.x*c.y-b.y*c.x;if(Mathf.Abs(div)<.0001f) continue;
     for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
      float u=((x+.5f-a.x)*c.y-(y+.5f-a.y)*c.x)/div;
      float w=((y+.5f-a.y)*b.x-(x+.5f-a.x)*b.y)/div;
      if(u<0||w<0||u+w>1)continue;
      float z=a.z+b.z*u+c.z*w;
      int off=y*N+x;byte amount=(byte)(255*Mathf.InverseLerp(.046f,.073f,z));
      if(amount>alpha[off].r)alpha[off]=new Color32(amount,amount,amount,255);
     }
    }
    var map=new Texture2D(N,N,TextureFormat.RGB24,false,true);
    try{
     map.SetPixels32(alpha);map.Apply();
     const string name="Assets/Art/Models/Daps15/Textures/Fringe.png";
     File.WriteAllBytes(name,map.EncodeToPNG()); AssetDatabase.ImportAsset(name,ImportAssetOptions.ForceSynchronousImport);
    } finally { Object.DestroyImmediate(map); }
   }finally{ Object.DestroyImmediate(m); }
  }
 }
}
