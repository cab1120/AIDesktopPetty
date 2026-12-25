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
    // The project defaults to 2D sprites. Only the town's surface maps should tile.
    [MenuItem("Tools/Sakuramachi Town/Restore surface texture settings")]
    public static void Textures(){
        int count=0;
        AssetDatabase.StartAssetEditing();
        try {
            foreach(var path in Directory.GetFiles(A+"Textures","*.png")){
                var tex=(TextureImporter)AssetImporter.GetAtPath(path.Replace('\\','/'));
                bool cut=path.EndsWith("CherrySpray.png")||path.EndsWith("CanopyLeaves.png");
                if(tex.textureType==TextureImporterType.Default&&tex.wrapMode==TextureWrapMode.Repeat&&tex.mipmapEnabled&&tex.anisoLevel==8)continue;
                tex.textureType=TextureImporterType.Default;tex.mipmapEnabled=true;
                tex.wrapMode=TextureWrapMode.Repeat;tex.filterMode=FilterMode.Trilinear;
                tex.anisoLevel=8;tex.sRGBTexture=true;
                tex.alphaIsTransparency=cut;tex.mipMapsPreserveCoverage=cut;
                tex.alphaTestReferenceValue=.39f;
                tex.textureCompression=TextureImporterCompression.CompressedHQ;
                tex.SaveAndReimport();count++;
            }
        }finally{AssetDatabase.StopAssetEditing();}
        Debug.Log("TOWN TEXTURE IMPORT "+count);
    }
}
