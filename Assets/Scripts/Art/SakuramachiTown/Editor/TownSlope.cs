using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Linq;
public static partial class TownBuild {
    public static void ThinTwigs(){
        var scene=EditorSceneManager.OpenScene(S);
        var all=Object.FindObjectsOfType<MeshRenderer>();
        foreach(var r in all){
            var root=r.transform.parent;
            if(!root)continue;
            if(root.name.StartsWith("HanamiSakura") && r.name.StartsWith("Boughs") && r.sharedMaterials.Length==2 && r.sharedMaterials[1].name=="cedar"){
                var f=r.GetComponent<MeshFilter>();
                var m=Object.Instantiate(f.sharedMesh);
                m.SetTriangles(new int[0],1);
                AssetDatabase.CreateAsset(m,"Assets/Art/Scenes/SakuramachiTown/Lighting/Trail_"+r.name+".asset");
                f.sharedMesh=m;
            }
            if(root.name=="PathBeacon.003" && r.bounds.center.x>37.1f)root.position-=Vector3.right*.5f;
        }
        AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(scene);Play();
    }
    public static void LampClearance(){
        var scene=EditorSceneManager.OpenScene(S);
        foreach(var r in Object.FindObjectsOfType<MeshRenderer>()){
            var root=r.transform.parent;
            if(!root)continue;
            if(root.name=="PathBeacon" && r.bounds.center.x<41.6f)root.position+=Vector3.right*.6f;
            if(root.name=="PathBeacon.003" && r.bounds.center.x<37.1f)root.position+=Vector3.right*.50f;
        }
        EditorSceneManager.SaveScene(scene);Play();
    }
    public static void SlopePolish(){
        var scene=EditorSceneManager.OpenScene(S);
        Check(!GameObject.Find("Trail Lights Adjusted"),"Already applied");
        var all=Object.FindObjectsOfType<MeshRenderer>();
        var lamps=all.Where(r=>r.transform.parent && r.transform.parent.name.StartsWith("PathBeacon")).ToArray();
        var positions=lamps.Select(r=>r.bounds.center).ToArray();
        foreach(var r in all){
            var root=r.transform.parent;
            if(!root)continue;
            if((root.name.StartsWith("HanamiSakura") && r.name.StartsWith("Pendants")) ||
               (root.name.StartsWith("TrailBorder") && r.name.StartsWith("Wildflowers")))
                r.gameObject.SetActive(false);
        }
        for(int j=0;j<lamps.Length;j++){
            var a=positions[j];
            var b=positions.Where(p=>Mathf.Abs(p.y-a.y)<.12f && (p-a).magnitude>1)
                .OrderBy(p=>(p-a).sqrMagnitude).FirstOrDefault();
            if((a-b).magnitude>8)continue;
            var root=lamps[j].transform.parent;
            root.position+=(b-a).normalized*.60f;
            Debug.Log("Trail lamp "+a+" to "+lamps[j].bounds.center);
        }
        new GameObject("Trail Lights Adjusted").transform.SetParent(GameObject.Find("Spring Lighting").transform,false);
        EditorSceneManager.SaveScene(scene);Play();
    }
}