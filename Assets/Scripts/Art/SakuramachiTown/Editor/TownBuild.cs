using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.VFX;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Sakuramachi.Town;
using AIDesktopPetty.Art.Scenes;
using Object=UnityEngine.Object;

public static partial class TownBuild {
    const string A="Assets/Art/Scenes/SakuramachiTown/";
    const string S="Assets/Scenes/SakuramachiTown.unity";
    const string L=".ai/town/";
    static JObject Data(string file)=>JObject.Parse(File.ReadAllText(A+"Editor/"+file+".json"));
    static JObject look,shops;
    static readonly Dictionary<string,Transform> units=new Dictionary<string,Transform>();
    static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
    static TownPresentation town;
    static Transform map;
    static Vector3 Vec(JToken a)=>new Vector3(-(float)a[0],(float)a[2],-(float)a[1]);
    static T Get<T>(string path) where T:Object {
        var x=AssetDatabase.LoadAssetAtPath<T>(path);
        if(!x)throw new System.Exception("Missing "+path);
        return x;
    }
    static Transform Node(string name,Transform parent=null) {
        var t=new GameObject(name).transform;
        t.SetParent(parent,false);return t;
    }
    static T Persist<T>(T obj,string path) where T:Object {
        T existing=AssetDatabase.LoadAssetAtPath<T>(path);
        if(existing) {
            EditorUtility.CopySerialized(obj,existing);
            Object.DestroyImmediate(obj);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        AssetDatabase.CreateAsset(obj,path);
        return obj;
    }
    static void Check(bool ok,string error){if(!ok)throw new System.Exception(error);}
    [MenuItem("Tools/Sakuramachi Town/Rebuild scene...")]
    public static void Build(){
        if(!Application.isBatchMode && (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo() ||
           !EditorUtility.DisplayDialog("樱町","重建 SakuramachiTown.unity 及生成材质会覆盖该场景的手动调整。","重建","取消")))return;
        Directory.CreateDirectory(L);
        Textures();
        look=Data("Look");shops=Data("ShopPaths");
        units.Clear();materials.Clear();
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        map=Node("Sakuramachi_V1");
        town=Node("Town Presentation").gameObject.AddComponent<TownPresentation>();
        var placement=Data("Placement");
        foreach(var z in placement.Properties()){
            var root=LoadZone(z.Name,0);root.SetParent(map,true);
            Check(Vector3.Distance(root.position,Vec(z.Value["location_m"]))<.002f,z.Name+" origin");
            foreach(Transform child in root) {
                var actual=look["poses"][child.name];
                Check(actual!=null && Vector3.Distance(Vec(actual),child.position)<.003f,z.Name+" / "+child.name+" transform");
                units.Add(child.name,child);
            }
            Finish(root,0);
        }
        Debug.Log("Town calibrated "+units.Count+" single units");
        AssembleLOD();
        EnvironmentAndCamera();
        RailsAndWeather(scene);
        AssetDatabase.SaveAssets();
        Check(EditorSceneManager.SaveScene(scene,S),"scene save");
        Debug.Log("TOWN READY "+materials.Count+" materials, "+town.groups.Length+" LOD groups");
    }
    static Transform LoadZone(string zone,int level){
        var prefab=Get<GameObject>(A+"Models/LOD"+level+"/"+zone+".fbx");
        // Preserve FBX root once. Cloning keeps source mesh references, without nested prefab overrides.
        var root=Object.Instantiate(prefab).transform;
        root.name=zone;
        return root;
    }
    static Material Remap(Material original,Renderer r){
        string k=original.name;
        var spec=look["mats"][k];
        bool interior=r.name.StartsWith("In")&&r.transform.parent&&shops[r.transform.parent.name]!=null;
        bool fabric=r.name.StartsWith("Noren_")||r.name.StartsWith("NorenPrint");
        bool leaf=k=="CherrySpray"||k=="CanopyLeaves"||k=="SakuraSilk"||k=="SpringLeaf"||k=="TeaLeaf"||r.name.StartsWith("Blossoms");
        bool water=k=="StreamBlue"||k=="water"||k=="water4";
        int lens=r.name.Contains("RedLens")?1:r.name.Contains("GreenLens")?2:0;
        bool fruit=(r.name.StartsWith("InProduce")||r.name.StartsWith("InMarket")||r.name.StartsWith("Harvest"))&&
            (" vermilion gold moss kaki4 peach6 grassTip red lime sun6 cherry jade ".Contains(" "+k+" "));
        bool wood=" wood teak6 oak nut6 bark6 cedar cypress pine bamboo ".Contains(" "+k+" ");
        bool metal=" steel6 tin alloy bronze ".Contains(" "+k+" ");
        string id=k+(fruit?"_Fruit":"")+(lens>0?"_Lens"+lens:"")+(interior?"_Inside":"")+(fabric?"_Cloth":"")+(leaf?"_Tree":"");
        if(materials.TryGetValue(id,out Material result))return result;
        var m=new Material(Shader.Find("SakuramachiTown/Spring")){name=id};
        var tex=original.mainTexture;
        if(spec!=null && spec["tex"].Type!=JTokenType.Null)
            tex=AssetDatabase.LoadAssetAtPath<Texture2D>(A+"Textures/"+k+".png")??tex;
        Color c=original.color;
        if(spec!=null){
            var a=spec["rgb"];
            c=new Color((float)a[0],(float)a[1],(float)a[2]);
        }
        if(tex){c=Color.white;m.SetTexture("_BaseMap",tex);}
        else if(PlayerSettings.colorSpace==ColorSpace.Gamma)c=c.gamma;
        bool cut=spec!=null&&(bool)spec["cut"];
        c.a=spec!=null?(float)spec["alpha"]:1;
        m.SetColor("_BaseColor",c);
        m.SetFloat("_Style",fabric?4:c.a<1?3:water?2:leaf?1:k=="glass4"||k=="nightglass"?5:0);
        m.SetFloat("_Inside",interior?1:0);
        m.SetFloat("_Lens",lens);
        bool paving=" PlatformSlab Flagstone Walkway RosePaver Herring5 BrickWall TactileDots Basalt5 pave stone Deck TrackOne Terrazzo ".Contains(" "+k+" ");
        bool wild=" ForestHill BlueHill Hill4 Grassland RiverGrass forest1 forest2 forest3 forest4 hill field moss leaf shadeleaf fern pine2 Cypress ".Contains(" "+k+" ");
        bool facade=" SnowWall CoolWall Siding wall PeachWall Ivory5 BlueTile Shingle roof Retaining tile ".Contains(" "+k+" ");
        m.SetFloat("_Surface",fruit?1:wood?2:metal?3:k=="Asphalt"?4:paving?5:wild?6:facade?7:0);
        if(k=="Mart"||k=="StoreCat6"||k=="WashTag6"||k=="Pay6")m.SetFloat("_SignGlow",.27f);
        m.SetFloat("_Petal",k=="SakuraSilk"||k=="CherrySpray"?1:0);
        if(fabric||cut||leaf||water||c.a<1)m.SetFloat("_Cull",0);
        if(cut){m.SetFloat("_Cutoff",.39f);m.renderQueue=2450;m.SetOverrideTag("RenderType","TransparentCutout");}
        if(c.a<1){
            m.SetOverrideTag("RenderType","Transparent");m.renderQueue=3000;
            m.SetFloat("_Write",0);m.SetFloat("_Src",5);m.SetFloat("_Dst",10);
            m.SetShaderPassEnabled("ShadowCaster",false);
        }
        if(k=="led6"||k=="broth6"){m.SetColor("_EmissionColor",c);m.SetFloat("_EmissionStrength",1.15f);}
        // Prefix with a stable numeric identity to keep Bark and bark apart on Windows.
        int index=look["mats"].Children<JProperty>().TakeWhile(t=>t.Name!=k).Count();
        result=Persist(m,A+"Materials/"+index.ToString("D3")+"_"+id+".mat");
        materials[id]=result;return result;
    }
    static void Finish(Transform root,int level){
        foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true)){
            var list=r.sharedMaterials;
            for(int i=0;i<list.Length;i++)list[i]=Remap(list[i],r);
            r.sharedMaterials=list;
            if(level==2||list.Any(q=>q.renderQueue>=3000)||r.name.StartsWith("Blossoms")||r.name.StartsWith("BranchTips"))
                r.shadowCastingMode=ShadowCastingMode.Off;
            if(level==0)Collision(root,r);
        }
    }
    static void Collision(Transform root,MeshRenderer r) {
        string n=r.name.Split('.')[0];
        if(root.name=="Z_Train"||root.name.StartsWith("Z_Gate")||r.bounds.min.y>18)return;
        if(n=="Boughs"){
            var trunk=Node("Trunk collision",r.transform.parent);
            trunk.localPosition=Vector3.forward*1.25f;
            var col=trunk.gameObject.AddComponent<CapsuleCollider>();
            col.direction=2;col.height=2.5f;col.radius=.195f;return;
        }
        if(n.StartsWith("Noren") || RegexSkip.IsMatch(n))return;
        var size=r.bounds.size;
        if(Mathf.Max(size.x,size.z)<.24f&&size.y<.6f)return;
        if(size.y<.035f && Mathf.Max(size.x,size.z)<1.8f)return;
        var mesh=r.GetComponent<MeshFilter>().sharedMesh;
        if(mesh.vertexCount<3)return;
        if(mesh.vertexCount>50000&&size.y>2&&!n.StartsWith("In"))return;
        r.gameObject.AddComponent<MeshCollider>().sharedMesh=mesh;
    }
    static readonly System.Text.RegularExpressions.Regex RegexSkip=new System.Text.RegularExpressions.Regex(
       "^(Crown|Branch|Foliage|Blossoms|Pendants|Arching|Drooping|Shidare|BloomCushion|Pebbles|Grass|Flowers|Flowering|Petals|Daisies|Wisteria|ForestRim|Wilderness|Soffit|Canopy|Herbs|Crops|Rice|SeedHeads|Cable|RoofTiles|InLabel|InHeader|InAccents|InWire|InFittings|Paint_|Fasteners|PoleHardware|PowerDrops|Ivy|Sign|Curtain|Awning)");
    static void AssembleLOD(){
        var m1=Data("LOD1");var m2=Data("LOD2");
        var groups=new List<LODGroup>();var rooms=new List<TownPresentation.Shop>();
        foreach(var zone in m1.Properties().GroupBy(x=>(string)x.Value["zone"])){
            var one=LoadZone(zone.Key,1);var two=LoadZone(zone.Key,2);
            Finish(one,1);Finish(two,2);
            foreach(var item in zone){
                var k=item.Name;var kind=(string)item.Value["kind"];
                Check((string)m2[k]["zone"]==zone.Key,k+" manifest mismatch");
                var t=units[k];var a=one.Find(k);var b=two.Find(k);
                Check(a&&b&&Vector3.Distance(t.position,a.position)<.003f&&Vector3.Distance(t.position,b.position)<.003f,k+" LOD mismatch");
                var normal=t.GetComponentsInChildren<Renderer>(true);
                var g=t.gameObject.AddComponent<LODGroup>();
                a.SetParent(t,true);b.SetParent(t,true);a.name="View_1";b.name="View_2";
                bool shop=kind=="store",tree=kind=="tree";
                g.SetLODs(new[]{new LOD(shop?.20f:tree?.28f:.32f,normal),
                   new LOD(shop?.065f:tree?.09f:.1f,a.GetComponentsInChildren<Renderer>(true)),
                   new LOD(0,b.GetComponentsInChildren<Renderer>(true))});
                g.RecalculateBounds();groups.Add(g);
                if(shop)rooms.Add(Shop(t,g));
            }
            Object.DestroyImmediate(one.gameObject); Object.DestroyImmediate(two.gameObject);
        }
        Check(groups.Count==267&&rooms.Count==7,"incomplete LOD groups");
        town.groups=groups.ToArray();town.shops=rooms.ToArray();
    }
    static void Barrier(string name,Vector3 at,Vector3 size){
        var node=Node(name,map);node.position=at;
        node.gameObject.AddComponent<BoxCollider>().size=size;
    }
}
