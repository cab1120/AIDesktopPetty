using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Collections.Generic;
using System.Linq;
public static partial class TownBuild {
    const string FinishDir="Assets/Art/Scenes/SakuramachiTown/Lighting/";
    // Batch small detail pieces by material into one local mesh per moving hierarchy.
    sealed class DetailSet {
        readonly List<Vector3> v=new List<Vector3>();
        readonly List<Vector3> n=new List<Vector3>();
        readonly List<Material> materials=new List<Material>();
        readonly List<List<int>> faces=new List<List<int>>();
        readonly Transform root;
        public DetailSet(Transform t){root=t;}
        public void Oval(Material mat,Vector3 c,Vector3 size,float angle=0,float taper=0,int steps=10){
            int slot=materials.IndexOf(mat);
            if(slot<0){slot=materials.Count;materials.Add(mat);faces.Add(new List<int>());}
            var tris=faces[slot];int start=v.Count;
            var rot=Quaternion.Euler(0,0,angle);
            for(int j=0;j<=6;j++){
                float a=j*Mathf.PI/6;
                for(int k=0;k<steps;k++){
                    float b=k*Mathf.PI*2/steps;
                    var u=new Vector3(Mathf.Sin(a)*Mathf.Cos(b),Mathf.Cos(a),Mathf.Sin(a)*Mathf.Sin(b));
                    var q=Vector3.Scale(size,u);
                    q.x*=1+taper*u.y;q.z*=1+taper*u.y;
                    v.Add(root.InverseTransformPoint(c+rot*q));
                    n.Add(root.localToWorldMatrix.transpose.MultiplyVector(rot*new Vector3(u.x/size.x,u.y/size.y,u.z/size.z)).normalized);
                    if(j==6)continue;
                    int l=start+j*steps+k,r=start+j*steps+(k+1)%steps;
                    if(j>0)tris.AddRange(new[]{l,r,l+steps});
                    if(j<5)tris.AddRange(new[]{r,r+steps,l+steps});
                }
            }
        }
        public void Save(string id){
            var m=new Mesh{name=id,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
            m.SetVertices(v);m.SetNormals(n);m.SetUVs(0,v.Select(p=>new Vector2(p.x,p.y)).ToList());
            m.subMeshCount=faces.Count;
            for(int i=0;i<faces.Count;i++)m.SetTriangles(faces[i],i);
            m.RecalculateBounds();
            AssetDatabase.CreateAsset(m,FinishDir+id+".asset");
            var item=new GameObject(id);item.transform.SetParent(root,false);
            item.AddComponent<MeshFilter>().sharedMesh=m;
            item.AddComponent<MeshRenderer>().sharedMaterials=materials.ToArray();
        }
    }
    public static void Finish8(){
        var scene=EditorSceneManager.OpenScene(S);
        Check(!GameObject.Find("V8 Axle covers"),"Finish already installed");
        var models=Object.FindObjectsOfType<MeshRenderer>();
        var mats=models.SelectMany(x=>x.sharedMaterials).Where(x=>x).Distinct().ToList();
        Material M(string id)=>mats.First(x=>x.name==id);
        foreach(var m in mats){
            if(!m.HasProperty("_Finish"))continue;
            if(new[]{"enamel6","band6","menthe6"}.Contains(m.name))m.SetFloat("_Finish",1);
            else if(m.name.StartsWith("forest")||m.name=="BlueHill"||m.name=="hill")m.SetFloat("_Finish",2);
            else continue;
            EditorUtility.SetDirty(m);
        }
        var sun=Object.FindObjectOfType<Sakuramachi.Town.TownPresentation>().sun;
        sun.shadowStrength=.96f;sun.shadowNormalBias=.27f;sun.shadowBias=.34f;
        var train=GameObject.Find("Train").transform;
        var rolling=new DetailSet(train);
        var metal=M("alloy");var dark=M("ink");var steel=M("steel6");
        foreach(var r in models.Where(r=>r.name.StartsWith("Axle_")&&r.transform.parent==train)){
            var p=r.bounds.center;
            foreach(int side in new[]{1,-1}){
                Vector3 P(float x,float y,float z)=>p+new Vector3(x,y,z*side);
                rolling.Oval(dark,P(0,0,1.242f),new Vector3(.13f,.13f,.023f),0,0,20);
                rolling.Oval(steel,P(0,0,1.267f),new Vector3(.103f,.103f,.014f),0,0,20);
                rolling.Oval(dark,P(0,0,1.283f),new Vector3(.052f,.052f,.009f));
                rolling.Oval(metal,P(0,0,1.294f),new Vector3(.036f,.036f,.01f));
                for(int j=0;j<6;j++){
                    float a=j*Mathf.PI/3;
                    rolling.Oval(metal,P(.078f*Mathf.Cos(a),.078f*Mathf.Sin(a),1.282f),Vector3.one*.012f);
                }
                for(int j=0;j<4;j++)rolling.Oval(j%2==0?steel:dark,P(0,.153f+j*.029f,1.115f),new Vector3(.118f,.022f,.076f));
            }
        }
        rolling.Save("V8 Axle covers");
        Restock8();
    }
    public static void Restock8(){
        var scene=EditorSceneManager.GetActiveScene().path==S?EditorSceneManager.GetActiveScene():EditorSceneManager.OpenScene(S);
        var mats=Object.FindObjectsOfType<MeshRenderer>().SelectMany(x=>x.sharedMaterials).Where(x=>x).Distinct().ToList();
        Material M(string id)=>mats.First(x=>x.name==id);
        var shop=GameObject.Find("Greengrocer").transform;
        var prior=GameObject.Find("V8 Harvest");
        if(prior)Object.DestroyImmediate(prior);
        var stock=new DetailSet(shop);
        var green=M("leaf_Inside");var orange=M("kaki4_Fruit_Inside");var yellow=M("gold_Fruit_Inside");var red=M("red_Fruit_Inside");
        var rng=new System.Random(86);
        float J()=>((float)rng.NextDouble()-.5f);
        // Display produce on the rear shelves. Use the actual shelf top surfaces as support.
        var produce=shop.GetComponentsInChildren<MeshFilter>().First(x=>x.name=="InMarket");
        var src=produce.sharedMesh;
        var mesh2=Object.Instantiate(src);
        var pos=mesh2.vertices;
        
        var labels=produce.GetComponent<MeshRenderer>().sharedMaterials;
        for(int s=0;s<mesh2.subMeshCount;s++){
            var label=labels[s].name;
            if(!label.Contains("_Fruit"))continue;
            var tri=mesh2.GetTriangles(s);
            var links=new Dictionary<Vector3Int,int>();
            var parents=Enumerable.Range(0,pos.Length).ToArray();
            int Root(int i){while(i!=parents[i])i=parents[i]=parents[parents[i]];return i;}
            foreach(int i in tri){
                var key=Vector3Int.RoundToInt(produce.transform.TransformPoint(pos[i])*10000);
                if(links.TryGetValue(key,out var j))parents[Root(i)]=Root(j);else links[key]=i;
            }
            for(int j=0;j<tri.Length;j+=3){
                parents[Root(tri[j])]=Root(tri[j+1]);parents[Root(tri[j+2])]=Root(tri[j+1]);
            }
            foreach(var part in tri.Distinct().GroupBy(Root)){
                var b=new Bounds(produce.transform.TransformPoint(pos[part.First()]),Vector3.zero);
                foreach(int i in part)b.Encapsulate(produce.transform.TransformPoint(pos[i]));
                if(b.size.x<.055f||b.size.x>.42f||b.center.z<8)continue;
                bool pear=label.StartsWith("sun")||label.StartsWith("gold");
                bool cabbage=label.StartsWith("jade")||label.StartsWith("moss");
                float sy=pear?1.37f:cabbage?.87f:1;
                var top=b.center+Vector3.up*(b.size.y*sy-b.extents.y);
                foreach(int i in part){
                    var d=produce.transform.TransformPoint(pos[i])-b.center;
                    float sx=pear?.84f-.26f*d.y/b.extents.y:1;
                    pos[i]=produce.transform.InverseTransformPoint(b.center+Vector3.Scale(d,new Vector3(sx,sy,sx))+Vector3.up*(sy-1)*b.extents.y);
                }
                float r=b.extents.x;
                if(cabbage){
                    for(int k=-1;k<=1;k++)stock.Oval(k==0?M("lime_Fruit_Inside"):green,top+new Vector3(k*r*.46f,-r*.31f,0),new Vector3(.38f*r,.63f*r,.78f*r),-k*36);
                }else{
                    stock.Oval(M("nut6_Inside"),top,new Vector3(.008f,.027f,.008f),J()*38);
                    stock.Oval(green,top+new Vector3(r*.24f,.015f,0),new Vector3(r*.48f,.009f,r*.26f),15+J()*44);
                }
            }
        }
        mesh2.vertices=pos;mesh2.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh2,FinishDir+"Market varieties.asset");
        produce.sharedMesh=mesh2;
        var racks=shop.GetComponentsInChildren<MeshFilter>().Where(x=>x.name.StartsWith("In")).ToArray();
        var levels=new List<Vector3>();
        foreach(var r in racks){
            var mesh=r.sharedMesh;var verts=mesh.vertices;
            var slots=r.GetComponent<MeshRenderer>().sharedMaterials;
            for(int s=0;s<mesh.subMeshCount;s++){
                var label=slots[s].name;
                
                var tri=mesh.GetTriangles(s);
                for(int j=0;j<tri.Length;j+=3){
                    Vector3 A(int k)=>r.transform.TransformPoint(verts[tri[j+k]]);
                    var a=A(0);var b=A(1);var c=A(2);
                    var box=new Bounds(a,Vector3.zero);box.Encapsulate(b);box.Encapsulate(c);
                    if(box.center.z>8.8f||box.size.y>.008f||box.size.x<.5f||box.center.y>1.82f)continue;
                    
                    if(box.size.z<.085f || box.center.y<.29f)continue;
                    if(levels.Any(q=>Vector3.Distance(q,box.center)<.12f))continue;
                    levels.Add(box.center);
                    Debug.Log("Stock "+box.center+" "+box.size);
                    int row=Mathf.RoundToInt(box.center.y*5);
                    
                    for(float x=box.min.x+.11f;x<box.max.x-.08f;x+=.167f){
                        int kind=(row+Mathf.Abs(Mathf.RoundToInt(box.center.x*1.16f)))%4;
                        float h=kind==0?.106f:.076f;
                        var center=new Vector3(x,box.center.y+h,box.center.z+J()*.058f);
                        stock.Oval(new[]{orange,yellow,green,red}[kind],center,new Vector3(.073f,h,.072f),J()*23,kind==0?.35f:-.10f);
                        stock.Oval(green,center+Vector3.up*h,new Vector3(.043f,.012f,.024f),J()*95);
                    }
                }
            }
        }
        Check(levels.Count>0,"Missing shelf geometry");
        stock.Save("V8 Harvest");
        AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(scene);Play();
    }
}