using UnityEngine;
using UnityEditor;
namespace Daps15 {
 public sealed class D14MapImport : AssetPostprocessor {
  void OnPreprocessTexture() {
   if(!assetPath.StartsWith("Assets/Art/Models/Daps15/Textures/"))return;
   var t=(TextureImporter)assetImporter;
   t.textureType=TextureImporterType.Default;t.maxTextureSize=4096;
   t.sRGBTexture=!assetPath.EndsWith("/Weave.png");t.isReadable=false;
   t.mipmapEnabled=true;t.anisoLevel=4;
   t.alphaIsTransparency=assetPath.Contains("D14_0")||assetPath.EndsWith("/Ruby.png")||assetPath.EndsWith("/Violet.png");
   t.textureCompression=TextureImporterCompression.CompressedHQ;
   t.wrapMode=TextureWrapMode.Clamp;
   if(assetPath.EndsWith("/Fringe.png")||assetPath.EndsWith("/D15FaceSDF.png")){
    t.sRGBTexture=false;t.alphaSource=TextureImporterAlphaSource.FromInput;
    t.alphaIsTransparency=false;t.filterMode=FilterMode.Bilinear;
    t.textureCompression=TextureImporterCompression.Uncompressed;
   }
  }
 }
}
