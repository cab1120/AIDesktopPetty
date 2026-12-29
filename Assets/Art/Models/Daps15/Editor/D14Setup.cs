using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Daps15
{
 public static class D14Setup {
  const string Base="Assets/Art/Models/Daps15/";
  const string OutDir=Base;
  public const string Prefab=OutDir+"D14.prefab";
  static string LogDir => Path.GetFullPath("Library/Daps15QA");
  static TextWriter report;
  static void Check(bool ok,string s){if(!ok)throw new InvalidOperationException(s);}
  static void Log(string s){report.WriteLine(s);report.Flush();Debug.Log(s);}
  static Texture2D Tex(string n) {
   var t=AssetDatabase.LoadAssetAtPath<Texture2D>(Base+"Textures/"+n+".png");
   Check(t,"Missing texture "+n);return t;
  }
  static readonly Dictionary<string,string> TexName=new Dictionary<string,string>{
   {"Body","D14_10"},{"EyeHighlight","D14_03"},{"EyeIris","D14_02"},{"EyeWhite","D14_06"},
   {"FaceBrow","D14_07"},{"FaceEyelash","D14_08"},{"FaceEyeline","D14_09"},{"FaceMouth","D14_01"},{"Face","D14_04"},
   {"Bow","A"},{"EarFur","A"},{"Hair","A"},{"Tail","B"},{"Collar","C"},{"Knit","C"},{"Rib","C"},{"Trim","C"},
   {"Belt","D"},{"Skirt","D"},{"Tee","D"},{"Leather","E"},{"Sock","E"},{"Sole","E"},
   {"Gold","F"},{"Silver","F"},{"Stitch","F"},{"Strap","F"}};
  static Material Make(string key){
   var role=key.Replace("D14_","").Replace(" (Instance)","").Trim();
   Check(TexName.ContainsKey(role),"Unexpected material "+key);
   string path=Base+"Materials/M_"+role+".mat";
   var shader=Shader.Find("Daps15/InkCotton");Check(shader && !ShaderUtil.ShaderHasError(shader),"Shader error");
   var m=AssetDatabase.LoadAssetAtPath<Material>(path);
   bool fresh=!m;
   if(fresh)m=new Material(shader);m.shader=shader;
   foreach(var pass in new[]{"Tinted silhouette","DepthOnly","DepthNormals","ShadowCaster"}) Check(m.FindPass(pass)>=0,role+" missing "+pass);
   bool skin=role=="Body"||role=="Face", hair=role=="Hair", knit=role=="Knit"||role=="Rib";
   bool eye=TexName[role].StartsWith("D14_")&&!skin;
   m.SetTexture("_MainTex",Tex(TexName[role]));
   if(role=="Face")m.SetTexture("_FaceShadowMap",Tex("D15FaceSDF"));
   if(skin)m.SetTexture("_Mark",Tex(role=="Face"?"Ruby":"Violet"));
   if(role=="Body")m.SetTexture("_Veil",Tex("Skin"));
   if(knit)m.SetTexture("_Veil",Tex("Weave"));
   m.SetFloat("_Look",role=="EyeIris"?6:role=="EyeHighlight"?7:role=="EyeWhite"?8:role=="FaceEyeline"?9:role=="FaceEyelash"?10:role=="FaceBrow"?11:role=="Face"?1:role=="Body"?2:eye?3:hair?4:knit?5:0);
   m.SetFloat("_Threshold",eye?.25f:0);
   m.SetFloat("_Spec",skin?.007f:hair?.083f:role=="Silver"||role=="Gold"?.47f:role=="Leather"?.23f:knit?.008f:.03f);
   m.SetColor("_TwoTone",skin?new Color(.956f,.84f,.83f):new Color(.8f,.76f,.88f));
   string[] finish={"Face","Body","Hair","Knit","Rib","Tee","Collar","Trim","Skirt","Bow","Sock","Leather","Belt","Strap","Sole","Stitch","Gold","Silver","EarFur","Tail"};
   m.SetFloat("_Finish",Array.IndexOf(finish,role)+1);
   m.SetFloat("_Art",1f);m.SetFloat("_Ink",1f);if(role=="Face")m.SetTexture("_Fringe",Tex("Fringe"));
   m.SetFloat("_Occlusion",1f);
   m.SetFloat("_Rim",1f);
   m.SetFloat("_Fiber",1f);
   if(fresh)AssetDatabase.CreateAsset(m,path); else EditorUtility.SetDirty(m);
   return m;
  }
  [MenuItem("Tools/DAPS 15/1  Build and verify")]
  public static void Build(){ Run(false); }
  internal static void VerifySaved(){ Run(true); }
  static void Run(bool existing){
   Directory.CreateDirectory(LogDir);
   using(report=new StreamWriter(Path.Combine(LogDir,"Unity.txt"),false,new UTF8Encoding(false))){
    try{
     Log("Editor "+Application.unityVersion+"  "+SystemInfo.graphicsDeviceType+"  "+QualitySettings.activeColorSpace);
     Check(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset,"URP required");
     if(!existing)D14Importer.Reimport(); Log("URP / mesh CPU Read-Write disabled / root motion off");
     Check(AssetDatabase.IsValidFolder(OutDir.TrimEnd('/')),"Character folder missing");
     var source=AssetDatabase.LoadAssetAtPath<GameObject>(existing?Prefab:D14Importer.ModelPath);
     var go=Object.Instantiate(source);go.name="D14";
     try {
      var animator=go.GetComponent<Animator>();
      if(!animator)animator=go.AddComponent<Animator>();
      animator.avatar=AssetDatabase.LoadAllAssetsAtPath(D14Importer.ModelPath).OfType<Avatar>().First(a=>a.isValid&&a.isHuman);
      animator.applyRootMotion=false;
      if(!existing)FringeMap.Make(go);var ms=go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
      var models=new HashSet<string>();int shapes=0,tris=0,vc=0;
      var mats=new Dictionary<string,Material>();
      foreach(var r in ms) {
       var m=r.sharedMesh; Check(m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color) && m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord2),"AO or rest coordinates missing");Check(!m.isReadable,"CPU mesh copy"); int count=Enumerable.Range(0,m.subMeshCount).Sum(i=>(int)m.GetIndexCount(i))/3;models.Add(m.name);shapes+=m.blendShapeCount;tris+=count;vc+=m.vertexCount;
       if(r.name=="D14Hair")Check(m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord3)&&m.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord3)==4,"Flow UV stream");
       var mr=r.sharedMaterials;
       Log(r.name+" "+m.name+" v="+m.vertexCount+" tris="+count+" uv="+(m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0)?m.vertexCount:0)+" normals="+(m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal)?m.vertexCount:0)+" tangents="+(m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent)?m.vertexCount:0)+" keys="+m.blendShapeCount+" bones="+r.bones.Length+" "+string.Join(" ",mr.Select(x=>x?x.name:"NULL")));
       if(m.blendShapeCount==92)Check((m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1)?m.vertexCount:0)==m.vertexCount,"Face UV missing");
       Check(m.bindposes.Length==r.bones.Length&&r.bones.All(b=>b),"Skin "+r.name);
       Check((m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0)?m.vertexCount:0)==m.vertexCount&&(m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal)?m.vertexCount:0)==m.vertexCount&&(m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent)?m.vertexCount:0)==m.vertexCount,"UV, normals or tangent missing on "+r.name);
       for(int j=0;j<mr.Length;j++){
        string key=mr[j].name;
        if(!mats.ContainsKey(key)){
         if(existing) {
          var mat=mr[j];
          Check(mat.shader.name=="Daps15/InkCotton" && !ShaderUtil.ShaderHasError(mat.shader) && mat.GetFloat("_Art")>.5f,key+" shader");
          foreach(var pass in new[]{"Tinted silhouette","DepthOnly","DepthNormals","ShadowCaster"})Check(mat.FindPass(pass)>=0,"Missing "+pass);
          mats.Add(key,mat);
         } else mats.Add(key,Make(key));
        }mr[j]=mats[key];
       }
       r.sharedMaterials=mr;r.quality=SkinQuality.Bone4;r.updateWhenOffscreen=false;
       var bounds=r.localBounds;
       bounds.Expand(Mathf.Max(bounds.size.magnitude, .05f)*1.55f);
       r.localBounds=bounds;
      }
      Check(ms.Length==8&&mats.Count==27&&shapes==197,"Meshes/Materials/Shapes "+ms.Length+"/"+mats.Count+"/"+shapes);
      Log("P14 193 original channels + 4 Unity-only correctives (collar x2, placket, strap)");Log("Imported meshes "+ms.Length+"; triangles "+tris+"; split vertices "+vc+"; materials "+mats.Count+"; shapes "+shapes);
      var expr=existing?go.GetComponent<D14Expression>():go.AddComponent<D14Expression>();expr.Rebind();expr.ResetControls();
      if(!existing){go.AddComponent<D15Ground>().MeasureStand(animator);go.AddComponent<D15Light>().Calibrate(animator);}
      {
       var gr=go.GetComponent<D15Ground>(); var rendererK=ms.Single(j=>j.name=="D14Knit");var saved=rendererK.sharedMesh;
       var testMesh=new Mesh();testMesh.vertices=new[]{Vector3.zero};
       for(int j=0;j<6;j++)testMesh.AddBlendShapeFrame("legacy"+j,100,new[]{Vector3.zero},null,null);
       try{
        rendererK.sharedMesh=testMesh;gr.Align();
        Check(!gr.HasCollar && testMesh.blendShapeCount==6,"Missing key guard");
       }finally{rendererK.sharedMesh=saved;gr.Align();UnityEngine.Object.DestroyImmediate(testMesh);}
       Check(gr.HasCollar,"Mesh replacement recovery");
       Log("PASS collar fallback: legacy 6 keys, no correction writes, restored "+saved.blendShapeCount+" keys by name");
      }
      var dyn=existing?go.GetComponent<D14Motion>():go.AddComponent<D14Motion>();dyn.Rebind();
      Log("Bindings face "+expr.FaceBindings+" pose "+expr.PoseBindings+" missing "+expr.MissingBones+" fallback "+expr.FallbackBindRotations+" motion "+dyn.BindingCount);
      Check(expr.FaceBindings==31&&expr.PoseBindings==96&&expr.MissingBones==0&&dyn.Ready,"Incomplete runtime links");
      Check(go.GetComponentsInChildren<Transform>().All(t=>!t.name.StartsWith("P13.cache")&&!t.name.StartsWith("P11_")),"Invalid control rig");
      if(!existing){
      AssetDatabase.SaveAssets();
      var asset=PrefabUtility.SaveAsPrefabAsset(go,Prefab);
      Check(asset,"Save prefab");
      }
     } finally {Object.DestroyImmediate(go);}
     if(!existing){AssetDatabase.SaveAssets();AssetDatabase.Refresh();}
     Test();
     Log("RESULT PASS");
    }catch(Exception e){Log("RESULT FAIL "+e);throw;}
   }
  }
  static void Test() {
   var go=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Prefab));
   try{
    var ex=go.GetComponent<D14Expression>();ex.Rebind();ex.ResetControls();
    var m=go.GetComponent<D14Motion>();Check(m.Ready,"Saved motion binding");
    var r=go.GetComponentsInChildren<SkinnedMeshRenderer>().First(t=>t.sharedMesh.blendShapeCount==92);
    var mesh=new Mesh();
    try{
     Func<Vector3[]> baked=()=>{r.BakeMesh(mesh);return mesh.vertices.Select(v=>r.transform.TransformPoint(v)).ToArray();};
     var start=baked();
     Func<float> difference=()=>baked().Zip(start,(p,p0)=>Vector3.Distance(p,p0)*1000f).Max();
     foreach(string test in new[]{"Blink_L","Blink_R","Smile","Frown","Surprise","AA","IH","OU","EE","OH","LookL","LookUp","Blink_L+Smile","AA+OU"}){
      ex.ResetControls();foreach(string s in test.Split('+'))ex.Set(s,1);
      ex.ApplyNow();float d=difference();Log(test+" max mm "+d.ToString("F4"));Check(d>.005f&&d<120,"Expression "+test);
     }
     ex.ResetControls();var reset=difference();Log("Face reset mm "+reset);Check(reset<.02f,"Reset face");
    }finally{Object.DestroyImmediate(mesh);}
    var human=D14HumanCheck.Verify(go);Log(human);
    var dynamicTest=D14DynamicsCheck.Verify(go);Log(dynamicTest);Check(dynamicTest.StartsWith("PASS"),"Dynamics");
    if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)D14Proof.Run(go,LogDir,Log);
    else throw new InvalidOperationException("Run the check with a graphics device.");
   }finally {Object.DestroyImmediate(go);}
  }
 }
}
