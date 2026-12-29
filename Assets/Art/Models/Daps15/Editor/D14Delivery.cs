using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using System;
using System.IO;
using System.Linq;
using System.Text;
using Object=UnityEngine.Object;

namespace Daps15 {
 public static class D14Delivery {
  const string Root="Assets/Art/Models/Daps15";
  public const string Demo=Root+"/Follow.unity";
  public static void All(){Package();VerifyProject();}
  public static void Package(){
   if(!Application.isBatchMode)throw new Exception("Batch work only");
   EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single); D14Setup.Build();
   var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   var go=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(D14Setup.Prefab));
   var player=go.AddComponent<D14SamplePlayer>();
   player.primary=AssetDatabase.LoadAssetAtPath<TextAsset>(D14Proof.SamplePath);
   var cam=new GameObject("Main Camera").AddComponent<Camera>();
   cam.tag="MainCamera";cam.orthographic=true;
   cam.orthographicSize=1.01f;cam.clearFlags=CameraClearFlags.SolidColor;
   cam.backgroundColor=new Color(.89f,.92f,.96f);
   cam.transform.SetPositionAndRotation(new Vector3(0,.918f,4),Quaternion.Euler(0,180,0));
   var key=new GameObject("Key").AddComponent<Light>();key.type=LightType.Directional;
   key.transform.rotation=Quaternion.LookRotation(new Vector3(-.42f,-.54f,-.72f));key.intensity=1;
   if(!EditorSceneManager.SaveScene(scene,Demo))throw new Exception("No demo scene");
   AssetDatabase.SaveAssets();AssetDatabase.Refresh();
   AssetDatabase.ExportPackage(Root,Path.GetFullPath("Library/Daps15QA/D-Atelier-URP.unitypackage"),ExportPackageOptions.Recurse);
   Debug.Log("D15 Exported"); Town15.Capture(); LookStudio.Render();
  }
  [MenuItem("Tools/DAPS 15/2  Open motion demo")]
  static void Preview(){if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())EditorSceneManager.OpenScene(Demo);}
  const string Session="DAPS.D14.Smoke";
  static bool controllerPass; static D14SamplePlayer sample;
  static int last,steps,started;
  static float maxEar,maxTail,maxSkirt,maxPony,maxBlink,maxAA;
  static string folder=>Path.GetFullPath("Library/Daps15QA");
  static void Print(string s){Debug.Log("D14 "+s);File.AppendAllText(Path.Combine(folder,"Play.txt"),s+"\n");}
  public static void VerifyProject(){ if(!Application.isBatchMode)throw new Exception("Batch only");SessionState.SetBool("D15.ControllerTest",true); Play();}
  public static void Play(){
   if(!Application.isBatchMode)throw new Exception("Batch test only.");
   Directory.CreateDirectory(folder);
   File.WriteAllText(Path.Combine(folder,"Play.txt"),"Unity "+Application.unityVersion+" / "+SystemInfo.graphicsDeviceType+"\n");
   EditorSceneManager.OpenScene(Demo);
   SessionState.SetBool(Session,true);Hook();
   EditorApplication.EnterPlaymode();
  }
  [InitializeOnLoadMethod]
  static void Hook(){
   if(Application.isBatchMode&&SessionState.GetBool(Session,false)){
    EditorApplication.update-=Check;
    EditorApplication.update+=Check;
   }
  }
  static void Quit(int exit) {
   SessionState.SetBool(Session,false);EditorApplication.update-=Check;
   EditorApplication.Exit(exit);
  }
  static void Check() {
   if(!EditorApplication.isPlaying)return;
   try {
    if(++started>16000)throw new Exception("Timeout");
    if(controllerPass){ if(Session15.Advance())Quit(0); return; }
    if(!sample) {
     sample=Object.FindObjectOfType<D14SamplePlayer>();
     if(!sample)return;
     Time.captureFramerate=24;
     var anim=sample.GetComponent<Animator>();
     if(!anim.avatar.isHuman||!anim.avatar.isValid||!anim.GetBoneTransform(HumanBodyBones.LeftEye))throw new Exception("Humanoid");
     Print("Play Mode / prefab instance / Humanoid "+anim.avatar.isHuman+" / scene "+SceneManager.GetActiveScene().name);
    }
    int f=sample.Frame;
    if(f==0||f==last)return;
    last=f;steps++;
    var d=sample.GetComponent<D14Motion>();var e=sample.GetComponent<D14Expression>();
    if(!d.Ready||!d.autoSimulate||!e.AutoApply||e.FaceBindings!=31||e.PoseBindings!=96)throw new Exception("Components");
    maxEar=Mathf.Max(maxEar,d.GetOffsetDegrees("Ear.L"));maxTail=Mathf.Max(maxTail,d.GetOffsetDegrees("Tail4"));
    maxSkirt=Mathf.Max(maxSkirt,d.GetOffsetDegrees("Skirt.L"));maxPony=Mathf.Max(maxPony,d.GetOffsetDegrees("Pony4"));
    var r=sample.GetComponentsInChildren<SkinnedMeshRenderer>().Single(x=>x.sharedMesh.blendShapeCount==92);
    for(int i=0;i<r.sharedMesh.blendShapeCount;i++){
     string k=r.sharedMesh.GetBlendShapeName(i);
     if(k.Contains("Blink")||k.Contains("闭合"))maxBlink=Mathf.Max(maxBlink,r.GetBlendShapeWeight(i));
     if(k.Contains("AA"))maxAA=Mathf.Max(maxAA,r.GetBlendShapeWeight(i));
    }
    if(new[]{490,503,545,589,682,752,768,827,886,944}.Contains(f)){
     Print("F"+f+" | ear "+d.GetOffsetDegrees("Ear.L").ToString("F3")+" | skirt "+d.GetOffsetDegrees("Skirt.L").ToString("F3")+" | maxBlink "+maxBlink+" | maxAA "+maxAA);
     var cam=Camera.main;var prev=RenderTexture.active;
     var rt=RenderTexture.GetTemporary(900,1100,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
     var image=new Texture2D(900,1100,TextureFormat.RGB24,false);
     try{
      cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
      image.ReadPixels(new Rect(0,0,900,1100),0,0);image.Apply();
      File.WriteAllBytes(Path.Combine(folder,"play"+f+".png"),image.EncodeToPNG());
     }finally{cam.targetTexture=null;RenderTexture.active=prev;RenderTexture.ReleaseTemporary(rt);Object.Destroy(image);}
    }
    if(f>=944||steps>490){
     Print("Observed "+steps+" frames, ear "+maxEar+", tail "+maxTail+", skirt "+maxSkirt+", pony "+maxPony+", blink "+maxBlink+", AA "+maxAA);
     if(steps<440||maxEar<.5||maxPony<.1||maxTail<.1||maxSkirt<5||maxAA<80||maxBlink<99.9f)throw new Exception("Live response");
     Print("RESULT PASS"); if(SessionState.GetBool("D15.ControllerTest",false)){SessionState.SetBool("D15.ControllerTest",false); controllerPass=true; Session15.Begin(sample.gameObject);}else Quit(0);
    }
   } catch(Exception e){Print("RESULT FAIL "+e.ToString());Quit(1);}
  }
 }
}
