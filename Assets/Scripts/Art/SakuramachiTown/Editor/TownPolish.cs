using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Linq;
using System.Collections.Generic;
public static partial class TownBuild {
    // Weld coincident split normals for isolated round props, keeping the authored material slots.
    static void RoundProps(MeshFilter f,bool festival){
        var mesh=Object.Instantiate(f.sharedMesh);
        var mats=f.GetComponent<Renderer>().sharedMaterials;
        var pos=mesh.vertices;
        var normals=mesh.normals;
        var rng=new System.Random(821);
        for(int s=0;s<mesh.subMeshCount;s++){
            var label=mats[s].name;
            bool fruit=label.Contains("_Fruit");
            if(!fruit && !(festival&&(label=="rose"||label=="paper")))continue;
            var tri=mesh.GetTriangles(s);
            var links=new Dictionary<Vector3Int,int>();
            var parents=Enumerable.Range(0,pos.Length).ToArray();
            int Root(int i){while(i!=parents[i])i=parents[i]=parents[parents[i]];return i;}
            foreach(int i in tri){
                var key=Vector3Int.RoundToInt(f.transform.TransformPoint(pos[i])*10000);
                if(links.TryGetValue(key,out var j))parents[Root(i)]=Root(j);else links[key]=i;
            }
            for(int j=0;j<tri.Length;j+=3){
                parents[Root(tri[j])]=Root(tri[j+1]);
                parents[Root(tri[j+2])]=Root(tri[j+1]);
            }
            foreach(var part in tri.Distinct().GroupBy(Root)){
                var bounds=new Bounds(f.transform.TransformPoint(pos[part.First()]),Vector3.zero);
                foreach(int i in part)bounds.Encapsulate(f.transform.TransformPoint(pos[i]));
                if(bounds.size.x>.5f||bounds.size.y<.025f)continue;
                var center=bounds.center;
                float Rand()=>(float)rng.NextDouble()-.5f;
                var offset=fruit?new Vector3(Rand()*.046f,0,Rand()*.043f):Vector3.zero;
                float height=fruit?1+Rand()*.45f:1;
                bool berry=fruit && Mathf.Abs(center.x+38.41f)<.9f && center.z<10.5f && center.z>8.3f;
                if(berry)height=1.19f;
                offset.y=(height-1)*bounds.extents.y;
                foreach(int i in part){
                    var d=f.transform.TransformPoint(pos[i])-center;
                    float radial=berry?.72f+.25f*d.y/bounds.extents.y:1;
                    pos[i]=f.transform.InverseTransformPoint(center+offset+Vector3.Scale(d,new Vector3(radial,height,radial)));
                    var n=new Vector3(d.x,d.y/(height*height)*(festival?.55f:1),d.z);
                    normals[i]=f.transform.localToWorldMatrix.transpose.MultiplyVector(n).normalized;
                }
            }
        }
        if(f.name=="InMarket"){
            for(int i=0;i<pos.Length;i++){
                var w=f.transform.TransformPoint(pos[i]);
                if(w.x < -40.5f && w.z>8.6f && w.z<9.7f && w.y>1.22f && w.x>-41.9f)
                    w.y=1.22f+(w.y-1.22f)*.26f;
                pos[i]=f.transform.InverseTransformPoint(w);
            }
        }
        mesh.vertices=pos;mesh.normals=normals;mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh,"Assets/Art/Scenes/SakuramachiTown/Lighting/Rounded_"+f.name+".asset");
        f.sharedMesh=mesh;
    }
    public static void TrimStand(){
        var scene=EditorSceneManager.OpenScene(S);
        var f=GameObject.Find("Greengrocer").GetComponentsInChildren<MeshFilter>().First(x=>x.name=="InAccents.002");
        var m=f.sharedMesh;var v=m.vertices;
        for(int i=0;i<v.Length;i++){
            var q=f.transform.TransformPoint(v[i]);
            if(q.y>1.65f && q.z>8 && q.z<11 && Mathf.Abs(q.x+38.41f)<1.6f){
                q.y=1.65f;v[i]=f.transform.InverseTransformPoint(q);
            }
        }
        m.vertices=v;m.RecalculateBounds();EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(scene);Play();
    }
    public static void Polish(){
        var scene=EditorSceneManager.OpenScene(S);
        Check(!GameObject.Find("Bridge extension 0"),"Already polished");
        int count=0;
        foreach(var f in Object.FindObjectsOfType<MeshFilter>()){
            if(f.name.StartsWith("DroopingRacemes")||f.name.StartsWith("Blossoms"))f.gameObject.SetActive(false);
            if(f.name.StartsWith("FestivalLights")){
                RoundProps(f,true);
                var r=f.GetComponent<Renderer>();
                float dz=r.bounds.center.z>81?-.61f:.61f;
                f.transform.position+=Vector3.up*.94f+Vector3.forward*dz;
                var b=r.bounds;
                for(int sign=-1;sign<=1;sign+=2){
                    if(sign==1 && b.center.x < -82)continue;
                    var pole=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    pole.name="Bridge extension "+count++;
                    Object.DestroyImmediate(pole.GetComponent<Collider>());
                    pole.transform.SetParent(f.transform.parent,true);
                    pole.transform.position=new Vector3(b.center.x+sign*3.3125f,3.63f,b.center.z);
                    var arm=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.DestroyImmediate(arm.GetComponent<Collider>());
                    arm.transform.SetParent(f.transform.parent,true);
                    arm.transform.position=new Vector3(pole.transform.position.x,4.25f,b.center.z-dz*.5f);
                    arm.transform.localScale=new Vector3(.05f,.05f,.67f);
                    arm.GetComponent<Renderer>().sharedMaterial=r.sharedMaterials[2];
                    pole.transform.position-=Vector3.forward*dz;
                    pole.transform.localScale=new Vector3(.044f,.65f,.044f);
                    pole.GetComponent<Renderer>().sharedMaterial=r.sharedMaterials[2];
                }
            }
            if(f.transform.parent==null||f.transform.parent.name!="Greengrocer")continue;
            if(f.name=="InProduce"||f.name=="InMarket")RoundProps(f,false);
            if(f.name=="InLabel.015")f.GetComponent<Renderer>().sharedMaterial=GameObject.Find("InLabel.011").GetComponent<Renderer>().sharedMaterial;
            if(f.name=="InAccents.002"){
                var m=Object.Instantiate(f.sharedMesh);
                var v=m.vertices;
                for(int s=0;s<m.subMeshCount;s++){
                    var t=m.GetTriangles(s);var keep=new List<int>();
                    for(int k=0;k<t.Length;k+=3){
                        var q=f.transform.TransformPoint((v[t[k]]+v[t[k+1]]+v[t[k+2]])/3);
                        if(q.y>1.65f && q.z>8 && q.z<11 && Mathf.Abs(q.x+38.41f)<1.6f)continue;
                        keep.AddRange(new[]{t[k],t[k+1],t[k+2]});
                    }
                    m.SetTriangles(keep,s);
                }
                AssetDatabase.CreateAsset(m,"Assets/Art/Scenes/SakuramachiTown/Lighting/MarketTrim.asset");
                f.sharedMesh=m;
            }
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene);
        Play();
    }
}