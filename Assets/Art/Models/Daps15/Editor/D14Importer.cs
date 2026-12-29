// Editor only. This postprocessor intentionally targets one exported model.
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Daps15
{
    public class D14Importer : AssetPostprocessor
    {
        public const string ModelPath = "Assets/Art/Models/Daps15/D14.fbx";

        void OnPreprocessModel()
        {
            if (assetPath != ModelPath) return;
            // Scope import dependencies to this character. Rig/corrective or occlusion
            // edits must not reuse the previous FBX artifact, or reimport other models.
            if (context != null) {
                context.DependsOnSourceAsset(HairFlow.Source);
                context.DependsOnSourceAsset("Assets/Art/Models/Daps15/Editor/D14Importer.cs");
                context.DependsOnSourceAsset("Assets/Art/Models/Daps15/Editor/CharacterOcclusion.cs");
            }
            Configure((ModelImporter)assetImporter);
        }

        // Only strip an FBX namespace that precedes a known D14 channel.
        // Do not split on the last dot: clothing correctives may end in .L or .R.
        static string Channel(string value)
        {
            int start = 0;
            while (start < value.Length)
            {
                string suffix = value.Substring(start);
                if (suffix.StartsWith("Fcl_", StringComparison.Ordinal) ||
                    (suffix.Length > 3 && (suffix[0] == 'D' || suffix[0] == 'P') &&
                     char.IsDigit(suffix[1]) && char.IsDigit(suffix[2]) &&
                     (suffix[3] == ' ' || suffix[3] == '_')))
                    return suffix;
                int i = value.IndexOfAny(new[] { '.', ':', '|' }, start);
                if (i < 0) break;
                start = i + 1;
            }
            return value;
        }

        void OnPostprocessModel(GameObject model)
        {
            if (assetPath != ModelPath) return;
            CharacterOcclusion.Bake(model);
            foreach(var part in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))HairFlow.Bake(part);
            var visited = new HashSet<Mesh>();
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh mesh = renderer.sharedMesh;
                if (!mesh || mesh.blendShapeCount == 0 || !visited.Add(mesh)) continue;
                var names = new string[mesh.blendShapeCount];
                var unique = new HashSet<string>(StringComparer.Ordinal);
                bool rename = false;
                for (int i = 0; i < names.Length; ++i)
                {
                    string sourceName = mesh.GetBlendShapeName(i);
                    names[i] = Channel(sourceName);
                    rename |= names[i] != sourceName;
                    if (!unique.Add(names[i]))
                        throw new InvalidOperationException("D14 ambiguous blend shape: " + names[i]);
                }
                if (!rename){Collar(model,renderer,mesh);continue;}
                // Unity has no public rename setter. Replay frames in order, retaining
                // the original weights and every vertex, normal and tangent delta.
                Mesh source = UnityEngine.Object.Instantiate(mesh);
                try
                {
                    var p = new Vector3[source.vertexCount];
                    var n = new Vector3[source.vertexCount];
                    var t = new Vector3[source.vertexCount];
                    mesh.ClearBlendShapes();
                    for (int i = 0; i < names.Length; ++i)
                        for (int j = 0; j < source.GetBlendShapeFrameCount(i); ++j)
                        {
                            source.GetBlendShapeFrameVertices(i, j, p, n, t);
                            mesh.AddBlendShapeFrame(names[i], source.GetBlendShapeFrameWeight(i, j), p, n, t);
                        }
                }
                finally { UnityEngine.Object.DestroyImmediate(source); }
                Collar(model,renderer,mesh);
            }
        }

        // Import-only pose correctives: give the folded sailor collar room when a retargeted
        // relaxed arm draws the placket inwards. Preserve the entire original FBX and its 193 channels.
        static float Ramp(float v,float lo,float hi) =>
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(lo,hi,v));

        static void Shoulder(GameObject root,SkinnedMeshRenderer r,Mesh m){
            const string key="D16_Shoulder_L";
            if(m.GetBlendShapeIndex(key)>=0)return;
            var local=root.transform.worldToLocalMatrix*r.localToWorldMatrix;
            var inv=local.inverse;
            var v=m.vertices;var delta=new Vector3[v.Length];
            int n=0;
            for(int j=0;j<m.subMeshCount;j++){
                // The narrow left strap shares the Belt slot with the skirt, not
                // the Strap slot of the separate wrist/neck accessory mesh.
                if(!r.sharedMaterials[j].name.Contains("Belt"))continue;
                foreach(int i in new HashSet<int>(m.GetTriangles(j))){
                    var p=local.MultiplyPoint3x4(v[i]);
                    if(p.x>-.06f || p.x<-.15f || p.y<1.18f)continue;
                    float over=Ramp(p.y,1.22f,1.32f);
                    float rear=Ramp(p.z,.005f,-.061f);
                    float crown=Ramp(p.z,.045f,-.019f);
                    // Close the rear bridge. Keep the section emerging from the tee
                    // slightly forward so its front end remains visible at full reach.
                    var correction=new Vector3(.0025f*rear,-.0048f*crown,.009f*rear+.004f*(1-crown));
                    // At the twist apex the front edge rotates into the clavicle.
                    // Arc lift follows the front leg only, dying under the neckline.
                    float lift=Ramp(p.z,.022f,.046f)*Ramp(p.y,1.227f,1.262f);
                    float arch=Ramp(p.z,-.076f,-.037f)*Ramp(p.z,.028f,-.014f);
                    correction=correction*over+lift*new Vector3(.0046f,.0012f,.0128f)
                        +arch*new Vector3(.003f,-.0067f,.0027f);
                    delta[i]=inv.MultiplyVector(correction); n++;
                }
            }
            if(n<64)throw new InvalidOperationException("Left strap surface missing");
            m.AddBlendShapeFrame(key,100,delta,null,null);
        }

        static void Collar(GameObject root,SkinnedMeshRenderer r,Mesh m){
            if(r.name=="D14TopSkirt"){Shoulder(root,r,m);return;}
            if(r.name!="D14Knit"||m.GetBlendShapeIndex("D15_Collar_L")>=0)return;
            var indices=new HashSet<int>();
            var bands=new HashSet<int>();
            for(int j=0;j<m.subMeshCount;j++){
                string key=r.sharedMaterials[j].name;
                if(key.Contains("Collar")||key.Contains("Trim"))indices.UnionWith(m.GetTriangles(j));
                if(key.Contains("Rib")||key.Contains("Knit"))bands.UnionWith(m.GetTriangles(j));
            }
            if(indices.Count<2000)throw new InvalidOperationException("D15 fold surfaces missing");
            var local=root.transform.worldToLocalMatrix*r.localToWorldMatrix;
            var v=m.vertices;
            foreach(int side in new[]{-1,1}){
                var offsets=new Vector3[v.Length];
                foreach(int i in indices){
                    var pt=local.MultiplyPoint3x4(v[i]);float u=pt.x*side;
                    float wt=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.045f,.117f,pt.z))
                           *Mathf.SmoothStep(0,1,Mathf.InverseLerp(.222f,.123f,u))
                           *Mathf.SmoothStep(0,1,Mathf.InverseLerp(.036f,.078f,u));
                    var shift=Vector3.forward*(wt*(side<0?.027f:.013f));
                    if(side<0){
                        // Use one continuous taper on the face, trim and underside.
                        // The placket overlap sits directly under the two stripes.
                        float edge=Ramp(pt.z,.10f,.139f)*Ramp(pt.y,1.23f,1.17f);
                        float corner=Ramp(u,.075f,.108f)*Ramp(u,.154f,.117f);
                        float tip=Ramp(u,.064f,.079f)*Ramp(u,.101f,.081f);
                        float mid=Ramp(u,.118f,.156f)*Ramp(u,.215f,.156f);
                        float ease=Ramp(pt.z,.068f,.116f)*Ramp(pt.y,1.29f,1.193f);
                        shift+=Vector3.down*(edge*(.0108f*corner+.0032f*tip));
                        shift+=new Vector3(.0026f,.0048f,.0009f)*(mid*ease);
                    }
                    offsets[i]=local.inverse.MultiplyVector(shift);
                }
                if(side<0)foreach(int i in bands){
                    var p=local.MultiplyPoint3x4(v[i]);
                    float w=Ramp(-p.x,.071f,.097f)*Ramp(-p.x,.158f,.127f)
                           *Ramp(p.z,.073f,.106f)*Ramp(p.y,1.130f,1.187f);
                    if(w>0)offsets[i]=local.inverse.MultiplyVector(new Vector3(.003f,-.006f,-.009f)*w);
                }
                // Extend the knit sleeve underlap at the front of the right armscye.
                // Center and falloff are in the imported D rest frame (metres).
                if(side>0){
                    for(int j=0;j<m.subMeshCount;++j){
                        if(!r.sharedMaterials[j].name.Contains("Knit"))continue;
                        foreach(int i in new HashSet<int>(m.GetTriangles(j))){
                            var pt=local.MultiplyPoint3x4(v[i]);
                            float K(float x,float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
                            float w=K(pt.x,.163f,.192f)*K(pt.x,.285f,.223f)*K(pt.z,.004f,.048f)
                                   *K(pt.y,1.186f,1.231f)*K(pt.y,1.33f,1.274f);
                            offsets[i]=local.inverse.MultiplyVector(new Vector3(0,.003f,.027f)*w);
                        }
                    }
                }
                m.AddBlendShapeFrame("D15_Collar_"+(side<0?"L":"R"),100,offsets,null,null);
            }
            // Right placket and underlying knit move as a pair below the collar
            // when the wrist rises to the chest. End the taper above the top button.
            var tuck=new Vector3[v.Length];
            foreach(int i in bands){
                var p=local.MultiplyPoint3x4(v[i]);
                float w=Ramp(p.x,.048f,.083f)*Ramp(p.x,.161f,.126f)
                       *Ramp(p.z,.059f,.098f)*Ramp(p.y,1.158f,1.239f);
                if(w>0)tuck[i]=local.inverse.MultiplyVector(new Vector3(-.015f,-.017f,-.012f)*w);
            }
            m.AddBlendShapeFrame("D16_Placket_R",100,tuck,null,null);
        }
        // Use Mecanim's own labels, including spaces in finger names.
        // The extra hair, garment, tail and pendant bones stay ordinary transforms.
        public static HumanBone[] Mapping()
        {
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string part in new[] { "Hips", "Spine", "Chest", "UpperChest", "Neck", "Head" })
                names.Add(part, "J_Bip_C_" + part);
            foreach (string side in new[] { "Left", "Right" })
            {
                string stem = "J_Bip_" + side[0] + "_";
                foreach (string part in new[] { "Shoulder", "UpperArm", "LowerArm", "Hand",
                                                "UpperLeg", "LowerLeg", "Foot" })
                    names.Add(side + part, stem + part);
                names.Add(side + "Toes", stem + "ToeBase");
                names.Add(side + "Eye", "J_Adj_" + side[0] + "_FaceEye");
                string[] segments = { "Proximal", "Intermediate", "Distal" };
                foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
                    for (int j = 0; j < segments.Length; ++j)
                        names.Add(side + finger + segments[j], stem + finger + (j + 1));
            }
            var result = new List<HumanBone>();
            foreach (string label in HumanTrait.BoneName)
            {
                if (!names.TryGetValue(label.Replace(" ", ""), out string bone)) continue;
                result.Add(new HumanBone {
                    humanName = label, boneName = bone,
                    limit = new HumanLimit { useDefaultValues = true }
                });
            }
            if (result.Count != 54) throw new InvalidOperationException("D14 mapping incomplete: " + result.Count);
            return result.ToArray();
        }

        public static void Configure(ModelImporter m)
        {
            if (m == null || m.assetPath != ModelPath)
                throw new ArgumentException("Expected " + ModelPath);
            m.globalScale = 1f;
            m.useFileScale = true;
            m.preserveHierarchy = true;
            m.sortHierarchyByName = false;
            m.importLights = m.importCameras = m.importConstraints = false;
            m.importAnimation = false;
            m.importBlendShapes = true;
            m.importNormals = ModelImporterNormals.Import;
            m.importBlendShapeNormals = ModelImporterNormals.None;
            m.importTangents = ModelImporterTangents.Import;
            m.meshCompression = ModelImporterMeshCompression.Off;
            m.meshOptimizationFlags = (MeshOptimizationFlags)0;
            m.weldVertices = false;
            m.isReadable = false; // Runtime uses GPU skinning; diagnostic snapshots via BakeMesh.
            m.optimizeGameObjects = false;
            m.optimizeBones = false;
            m.skinWeights = ModelImporterSkinWeights.Custom;
            m.maxBonesPerVertex = 8;
            m.minBoneWeight = 0f;
            m.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            m.materialLocation = ModelImporterMaterialLocation.InPrefab;
            m.materialName = ModelImporterMaterialName.BasedOnMaterialName;
            if(m.humanDescription.skeleton==null||m.humanDescription.skeleton.Length==0){
                // Only read the real transforms on a first source import with no meta.
                m.animationType=ModelImporterAnimationType.Generic;
                return;
            }
            m.animationType = ModelImporterAnimationType.Human;
            m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            m.autoGenerateAvatarMappingIfUnspecified = false;
            // On first import Unity reads the FBX rest pose. Reimport() explicitly
            // records the local transforms after Unity's unit/axis conversion.
            var d = m.humanDescription;
            d.human = Mapping();
            if (d.skeleton == null) d.skeleton = new SkeletonBone[0];
            d.upperArmTwist = d.lowerArmTwist = d.upperLegTwist = d.lowerLegTwist = .5f;
            d.armStretch = d.legStretch = .05f;
            d.feetSpacing = 0f;
            d.hasTranslationDoF = false;
            m.humanDescription = d;
        }

        static SkeletonBone[] ReadTPose(GameObject source)
        {
            var all = source.GetComponentsInChildren<Transform>(true);
            var include = new HashSet<Transform>();
            Transform root = null;
            foreach (var t in all)
            {
                if (t.name != "Root") continue;
                if (root != null) throw new InvalidOperationException("D14 duplicate Root");
                root = t;
            }
            if (root == null) throw new InvalidOperationException("D14 missing Root");
            for (var t = root; t != null; t = t.parent) include.Add(t);
            var found = new HashSet<string>(StringComparer.Ordinal);
            var bones = new List<SkeletonBone>();
            foreach (var t in all)
            {
                if (!include.Contains(t) && !t.IsChildOf(root)) continue;
                if (!found.Add(t.name)) throw new InvalidOperationException("D14 duplicate " + t.name);
                bones.Add(new SkeletonBone {
                    name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale
                });
            }
            foreach (var h in Mapping())
                if (!found.Contains(h.boneName)) throw new InvalidOperationException("D14 missing " + h.boneName);
            return bones.ToArray();
        }

        // Run from an editor command, not from an import callback.
        [MenuItem("Tools/DAPS 15/Reimport D14 Humanoid")]
        public static void Reimport()
        {
            AssetDatabase.ImportAsset(ModelPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (!source) throw new InvalidOperationException("Cannot load " + ModelPath);
            var skeleton = ReadTPose(source);
            var m = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            var d = m.humanDescription;
            d.skeleton = skeleton;
            m.humanDescription = d;
            Configure(m);
            m.SaveAndReimport();
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
                if (asset is Avatar a && a.isValid && a.isHuman)
                {
                    Debug.Log("D14 Humanoid valid, mapping 54, T-pose transforms " + skeleton.Length);
                    return;
                }
            throw new InvalidOperationException("D14 has no valid Humanoid Avatar. Check FBX rest pose and rig mapping.");
        }
    }
}
