using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AIDesktopPetty.Art.Character1682;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AIDesktopPetty.Editor.MotionRetarget
{
    public static class Character1682Import
    {
        internal const string Folder = "Assets/Art/Models/1682.0";
        internal const string ModelPath = Folder + "/AIDesktopPet_1682.fbx";
        internal const string PrefabPath = Folder + "/AIDesktopPet_1682.prefab";
        internal const string PlaybackPrefabPath = Folder + "/AIDesktopPet_1682_Playback.prefab";
        internal const string PreviewPath = Folder + "/AnimationPreview.unity";
        private const string TestAnimations = "Assets/Art/Animations/Test/";
        private const string ShaderPrefix = "PetToon/Improved2/";

        [MenuItem("Tools/AIDesktopPetty/1682/Rebuild character assets")]
        public static void Build()
        {
            foreach (string directory in new[] { "Materials", "Animations", "RetargetProfiles" })
            {
                if (!AssetDatabase.IsValidFolder(Folder + "/" + directory))
                    AssetDatabase.CreateFolder(Folder, directory);
            }

            ConfigureTextures();
            GameObject model = ConfigureHumanoid();
            var clips = Character1682Playback.States.Select(LoadMotion).ToArray();
            var assemblyScene = EditorSceneManager.NewPreviewScene();
            var appearance = PrefabUtility.InstantiatePrefab(model, assemblyScene) as GameObject;

            try
            {
                appearance.name = "AIDesktopPet_1682";
                GameObject prefab = BuildAppearance(appearance);
                float floorOffset = MeasureIdleFloorOffset(prefab, clips[0]);
                var baked = BakeMotions(prefab, clips, floorOffset);
                var controller = Controller("Baked", baked);
                var playback = (GameObject)PrefabUtility.InstantiatePrefab(prefab, assemblyScene);
                playback.name = "AIDesktopPet_1682_Playback";
                var animator = playback.GetComponentInChildren<Animator>();
                animator.avatar = null;
                animator.runtimeAnimatorController = controller;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                var playbackPrefab = PrefabUtility.SaveAsPrefabAsset(playback, PlaybackPrefabPath);
                AssetDatabase.SaveAssets();
                BuildPreview(playbackPrefab);
                Debug.Log("1682_IMPORT_OK humanoid, materials, prefab and five motion clips saved.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(assemblyScene);
            }
        }

        private static void ConfigureTextures()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Folder + "/Textures" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                bool isMask = path.EndsWith("/Fringe_Eye_Mask.png", StringComparison.Ordinal);
                bool isNormal = Path.GetFileNameWithoutExtension(path).EndsWith("_Normal", StringComparison.Ordinal);
                var type = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                int maxSize = isMask ? 2048 : 4096;
                var compression = isMask || path.Contains("/Eye") ? TextureImporterCompression.Uncompressed :
                    TextureImporterCompression.CompressedHQ;
                if (importer.textureType == type && importer.sRGBTexture == (!isMask && !isNormal) && importer.maxTextureSize == maxSize &&
                    importer.textureCompression == compression && importer.wrapMode == TextureWrapMode.Clamp)
                    continue;
                importer.textureType = type;
                importer.sRGBTexture = !isMask && !isNormal;
                importer.maxTextureSize = maxSize;
                importer.textureCompression = compression;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
        }

        private static GameObject ConfigureHumanoid()
        {
            return ConfigureHumanoid(ModelPath);
        }

        private static GameObject ConfigureHumanoid(string modelPath)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            if (!importer)
                throw new InvalidOperationException("1682 FBX is missing.");
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.SaveAndReimport();
            }
            GameObject initial = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var nodes = initial.GetComponentsInChildren<Transform>(true);
            var names = new HashSet<string>(nodes.Select(item => item.name), StringComparer.Ordinal);

            var mapping = new List<HumanBone>();
            for (int id = 0; id < HumanTrait.BoneCount; id++)
            {
                string unityName = HumanTrait.BoneName[id];
                string rigName = unityName.Replace(" ", "");
                if (!names.Contains(rigName))
                {
                    if (HumanTrait.RequiredBone(id))
                        throw new InvalidOperationException("Missing required bone " + unityName);
                    continue;
                }

                mapping.Add(new HumanBone
                {
                    humanName = unityName,
                    boneName = rigName,
                    limit = new HumanLimit { useDefaultValues = true }
                });
            }

            HumanDescription description = importer.humanDescription;
            description.human = mapping.ToArray();
            description.skeleton = Array.Empty<SkeletonBone>();
            description.upperArmTwist = .5f;
            description.lowerArmTwist = .5f;
            description.upperLegTwist = .5f;
            description.lowerLegTwist = .5f;
            description.armStretch = .05f;
            description.legStretch = .05f;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.optimizeGameObjects = false;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = true;
            importer.humanDescription = description;
            importer.SaveAndReimport();

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var animator = model.GetComponentInChildren<Animator>(true);
            if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman)
                throw new InvalidOperationException("Invalid 1682 Humanoid Avatar.");
            Debug.Log("1682_AVATAR_OK " + mapping.Count + " joints");
            return model;
        }

        private static float MeasureIdleFloorOffset(GameObject model, AnimationClip idle)
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
                var rig = new RetargetRig(instance);
                var left = rig.Bone(HumanBodyBones.LeftFoot);
                var right = rig.Bone(HumanBodyBones.RightFoot);
                float baseline = Mathf.Min(left.position.y, right.position.y);
                using (var sampler = new MotionSampler(rig, idle))
                {
                    sampler.Sample(0);
                    float offset = baseline - Mathf.Min(left.position.y, right.position.y);
                    if (float.IsNaN(offset) || float.IsInfinity(offset))
                        throw new InvalidOperationException("The source idle floor is invalid.");
                    Debug.Log($"1682 idle floor calibration {offset:F4} m");
                    return offset;
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static AnimationClip LoadMotion(string state)
        {
            string path = TestAnimations + state + ".fbx";
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .SingleOrDefault(item => item.name == "Motion" && !item.legacy && item.humanMotion);
            if (!clip || clip.length <= 0)
                throw new InvalidOperationException("Missing Humanoid clip in " + path);
            return clip;
        }

        private static GameObject BuildAppearance(GameObject source)
        {
            var animator = source.GetComponentInChildren<Animator>(true);
            var renderers = source.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (renderers.Length != 12)
                throw new InvalidOperationException("Expected 12 skinned parts; imported " + renderers.Length);
            var hair = renderers.Single(renderer => renderer.name == "Hair");
            var leftEye = renderers.Single(renderer => renderer.name == "Eye.L");
            var rightEye = renderers.Single(renderer => renderer.name == "Eye.R");
            Vector3 eyeCenter = (leftEye.bounds.center + rightEye.bounds.center) * .5f;
            var forward = eyeCenter - animator.GetBoneTransform(HumanBodyBones.Head).position;
            forward.y = 0;
            forward.Normalize();

            foreach (var renderer in renderers)
            {
                var local = new List<Material>();
                foreach (var original in renderer.sharedMaterials)
                {
                    string key = original ? original.name : "";
                    local.Add(BuildMaterial(renderer.name, key, renderer.transform.InverseTransformDirection(forward)));
                }
                renderer.sharedMaterials = local.ToArray();
                renderer.updateWhenOffscreen = true;
                renderer.skinnedMotionVectors = false;
            }

            var mask = MakeMaterial("FringeEyeMask", "PetToon/1682/FringeEyeMask");
            mask.SetTexture("_FringeMask", Texture("Fringe_Eye_Mask"));
            CopySkin(hair, "Fringe Eye Mask", mask);
            foreach (var eye in new[] { leftEye, rightEye })
            {
                var reveal = MakeMaterial(eye.name == "Eye.L" ? "EyeLeftReveal" : "EyeRightReveal",
                    "PetToon/1682/EyeReveal");
                reveal.CopyPropertiesFromMaterial(eye.sharedMaterial);
                reveal.renderQueue = (int)RenderQueue.Transparent + 20;
                reveal.SetFloat("_Alpha", .64f);
                reveal.SetFloat("_ReceiveShadowStrength", .20f);
                CopySkin(eye, eye.name + " Reveal", reveal);
            }

            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            return PrefabUtility.SaveAsPrefabAsset(source, PrefabPath);
        }

        private static string MaterialKey(string part, string importedSlot)
        {
            if (part != "Body")
            {
                switch (part)
                {
                    case "Eye.L": return "EyeLeft";
                    case "Eye.R": return "EyeRight";
                    case "Hair Scalp": return "HairScalp";
                    case "Ear.L":
                    case "Ear.R": return "Ear";
                    case "Choker Clasp": return "Clasp";
                    default: return part;
                }
            }

            if (importedSlot.IndexOf("neck", StringComparison.OrdinalIgnoreCase) >= 0) return "Neck";
            if (importedSlot.IndexOf("face", StringComparison.OrdinalIgnoreCase) >= 0) return "Face";
            if (importedSlot.IndexOf("shoes", StringComparison.OrdinalIgnoreCase) >= 0) return "Shoes";
            if (importedSlot.IndexOf("socks", StringComparison.OrdinalIgnoreCase) >= 0) return "Socks";
            if (importedSlot.IndexOf("skin", StringComparison.OrdinalIgnoreCase) >= 0) return "Skin";
            throw new InvalidOperationException("Unrecognized body material slot " + importedSlot);
        }

        internal static void RefreshSkirtMaterial()
        {
            BuildMaterial("Skirt", "", Vector3.forward);
            AssetDatabase.SaveAssets();
        }

        private static Material BuildMaterial(string part, string importedSlot, Vector3 faceForward)
        {
            string key = MaterialKey(part, importedSlot);
            string shaderName = "Body";
            switch (key)
            {
                case "Face": shaderName = "Face"; break;
                case "Hair":
                case "HairScalp": shaderName = "Hair"; break;
                case "EyeLeft":
                case "EyeRight": shaderName = "Eye"; break;
            }

            var mat = MakeMaterial(key, ShaderPrefix + shaderName);
            string textureName = key == "Shoes" || key == "Socks" ? "Skin" : key;
            var baseColor = Texture(textureName + "_Base", false);
            if (baseColor)
            {
                if (!mat.HasProperty("_BaseMap"))
                    throw new InvalidOperationException($"{shaderName} cannot display the base map for {key}.");
                mat.SetTexture("_BaseMap", baseColor);
                if (key == "Ear" || key == "Tail")
                    mat.SetColor("_BaseColor", Color.white);
            }
            else if (key == "Clasp")
                mat.SetColor("_BaseColor", new Color(.48f, .51f, .56f, 1));
            else if (key == "Choker")
                mat.SetColor("_BaseColor", new Color(.035f, .032f, .043f, 1));
            else
                throw new InvalidOperationException("Missing base color for " + key);

            SetFloat(mat, "_UseRampShadow", 0);
            SetFloat(mat, "_UseLightMap", 0);
            if (key == "Skirt")
                SetFloat(mat, "_Cull", 0);
            if (key == "Face")
            {
                mat.SetVector("_FaceForwardOS", new Vector4(faceForward.x, faceForward.y, faceForward.z, 0));
                SetFloat(mat, "_FaceNormalFlatten", .78f);
                SetFloat(mat, "_ReceiveShadowStrength", .48f);
                SetFloat(mat, "_OutlineWidth", .48f);
            }
            else if (shaderName == "Eye")
            {
                SetFloat(mat, "_EyeBrightness", 1);
                SetFloat(mat, "_ReceiveShadowStrength", .43f);
                SetFloat(mat, "_Alpha", 1);
                SetFloat(mat, "_AlphaCutoff", 0);
            }
            else if (shaderName == "Hair")
            {
                SetFloat(mat, "_HairHighlightIntensity", key == "Hair" ? .062f : .043f);
                SetFloat(mat, "_OutlineWidth", .78f);
            }
            else
                SetFloat(mat, "_OutlineWidth", .84f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void SetFloat(Material material, string name, float value)
        {
            if (material.HasProperty(name))
                material.SetFloat(name, value);
        }

        private static Texture2D Texture(string stem, bool required = true)
        {
            string basePath = Folder + "/Textures/" + stem;
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(basePath + ".png") ??
                AssetDatabase.LoadAssetAtPath<Texture2D>(basePath + ".jpg");
            if (!texture && required)
                throw new InvalidOperationException("Missing texture " + stem);
            return texture;
        }

        private static Material MakeMaterial(string name, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (!shader)
                throw new InvalidOperationException("Missing shader " + shaderName);
            string path = Folder + "/Materials/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
                mat.shader = shader;
            return mat;
        }

        private static void CopySkin(SkinnedMeshRenderer source, string name, Material material)
        {
            var node = new GameObject(name);
            node.transform.SetParent(source.transform, false);
            var skin = node.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = source.sharedMesh;
            skin.sharedMaterials = new[] { material };
            skin.rootBone = source.rootBone;
            skin.bones = source.bones;
            skin.localBounds = source.localBounds;
            skin.quality = source.quality;
            skin.updateWhenOffscreen = true;
            skin.skinnedMotionVectors = false;
            skin.shadowCastingMode = ShadowCastingMode.Off;
            skin.receiveShadows = false;
            skin.lightProbeUsage = source.lightProbeUsage;
            skin.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static AnimatorController Controller(string name, AnimationClip[] clips)
        {
            string path = Folder + "/Animations/" + name + ".controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (!controller)
                controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            for (int i = 0; i < clips.Length; i++)
            {
                string stateName = Character1682Playback.ControllerStateName(Character1682Playback.States[i]);
                var state = machine.states.FirstOrDefault(item => item.state.name == stateName).state;
                if (!state)
                    state = machine.AddState(stateName);
                state.motion = clips[i];
                if (i == 0)
                    machine.defaultState = state;
            }
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimationClip[] BakeMotions(GameObject prefab, AnimationClip[] clips, float floorOffset)
        {
            var result = new AnimationClip[clips.Length];
            for (int i = 0; i < clips.Length; i++)
            {
                string name = Character1682Playback.States[i];
                string profilePath = Folder + "/RetargetProfiles/" + name + ".asset";
                var profile = AssetDatabase.LoadAssetAtPath<MotionRetargetProfile>(profilePath);
                if (!profile)
                {
                    profile = ScriptableObject.CreateInstance<MotionRetargetProfile>();
                    AssetDatabase.CreateAsset(profile, profilePath);
                }

                profile.input = MotionInput.Humanoid;
                profile.clip = clips[i];
                profile.target = prefab;
                profile.loopOutput = i == 0;
                profile.outputName = name;
                profile.firstFrame = 0;
                profile.lastFrame = -1;
                profile.frameStep = 1;
                profile.fingerStrength = .65f;
                profile.translationScale = 1;
                using (var session = new MotionRetargetSession(profile))
                {
                    string hipsPath = session.Target.Paths[session.Target.Index(HumanBodyBones.Hips)];
                    var floorEdit = profile.adjustments.FirstOrDefault(item => item.path == hipsPath);
                    if (floorEdit == null)
                    {
                        floorEdit = new BoneAdjustment { path = hipsPath };
                        profile.adjustments.Add(floorEdit);
                    }
                    floorEdit.space = OffsetSpace.Ground;
                    floorEdit.position.y = floorOffset;
                    EditorUtility.SetDirty(profile);
                    var baked = MotionClipBaker.Bake(session);
                    baked.name = name;
                    string assetPath = Folder + "/Animations/" + name + ".anim";
                    var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
                    if (existing)
                    {
                        EditorUtility.CopySerialized(baked, existing);
                        Object.DestroyImmediate(baked);
                        result[i] = existing;
                    }
                    else
                    {
                        AssetDatabase.CreateAsset(baked, assetPath);
                        result[i] = baked;
                    }
                    Debug.Log($"1682_BAKED {name} {result[i].length:F3}s {AnimationUtility.GetCurveBindings(result[i]).Length} bindings");
                }
            }
            return result;
        }

        private static void BuildPreview(GameObject prefab)
        {
            var previous = EditorSceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            EditorSceneManager.SetActiveScene(scene);
            try
            {
                var character = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                var animator = character.GetComponentInChildren<Animator>();
                var eyes = animator.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .Where(renderer => renderer.name == "Eye.L" || renderer.name == "Eye.R").ToArray();
                Vector3 eye = (eyes[0].bounds.center + eyes[1].bounds.center) * .5f;
                Vector3 head = animator.GetComponentsInChildren<Transform>().Single(node => node.name == "Head").position;
                var front = Vector3.ProjectOnPlane(eye - head, Vector3.up).normalized;
                if (front.sqrMagnitude < .5f)
                    front = Vector3.forward;

                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                var camera = new GameObject("Preview Camera").AddComponent<Camera>();
                var target = Vector3.up * .86f;
                camera.transform.position = target + front * 3.6f + Vector3.up * .05f;
                camera.transform.LookAt(target);
                camera.orthographic = true;
                camera.orthographicSize = 1.02f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.21f, .24f, .29f, 1f);
                camera.nearClipPlane = .03f;
                camera.farClipPlane = 30f;
                camera.tag = "MainCamera";
                camera.gameObject.AddComponent<AudioListener>();
                var light = new GameObject("Preview Key").AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.1f;
                light.transform.rotation = Quaternion.LookRotation(-front + Vector3.down * .45f + Vector3.right * .35f);
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.37f, .40f, .44f);
                var playback = new GameObject("Animation Controls").AddComponent<Character1682Playback>();
                playback.Configure(animator, camera, character.transform);
                EditorSceneManager.SaveScene(scene, PreviewPath);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid())
                    EditorSceneManager.SetActiveScene(previous);
            }
        }
    }
}


