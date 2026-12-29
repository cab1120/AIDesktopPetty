using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.IO;
namespace Daps15 {
 public static class ArtChecks {
  public static void Baseline(){
   if(!Application.isBatchMode)throw new System.InvalidOperationException();
   EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   D14Setup.Build();LookStudio.Render();
  }
  public static void Fast(){
   if(!Application.isBatchMode)throw new System.InvalidOperationException();
   EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   var g=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(D14Setup.Prefab));
   try{var e=g.GetComponent<D14Expression>();e.Rebind();e.ResetControls();g.GetComponent<D14Motion>().Rebind();
    D14Proof.Run(g,Path.GetFullPath("Library/Daps15QA"),s=>Debug.Log(s));
   }finally{Object.DestroyImmediate(g);}
   LookStudio.Render();
  }
  public static void Streets(){Town15.Capture();LookStudio.Render();}
  // Read back the saved prefab instead of regenerating it and resetting user materials.
  public static void Release(){
   if(!Application.isBatchMode)throw new System.InvalidOperationException("Batch only");
   EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   D14Setup.VerifySaved();
   Streets();
   AssetDatabase.ExportPackage("Assets/Art/Models/Daps15",Path.GetFullPath("Library/Daps15QA/D-Atelier-URP.unitypackage"),ExportPackageOptions.Recurse);
   D14Delivery.VerifyProject();
  }
 }
}
