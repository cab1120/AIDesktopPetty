using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Sakuramachi.Crowd.Editor
{
    /// <summary>Build shared town materials from the imported NPC variants, never from a bare FBX.</summary>
    public static class TownCrowdMaterials
    {
        const string Root = "Assets/Art/Scenes/SakuramachiTown/Crowd";
        const string Output = Root + "/Materials";
        const string Sources = "Assets/Art/Models/NPC/";
        static readonly string[] SurfaceProperties =
        {
            "_AlphaClip", "_Cutoff", "_Surface", "_Cull", "_ZWrite", "_SrcBlend", "_DstBlend"
        };

        public static void Apply(GameObject model)
        {
            if (!model) throw new ArgumentNullException(nameof(model));
            if (EditorUtility.IsPersistent(model))
                throw new ArgumentException("Apply requires a model instance, not its source asset.", nameof(model));

            var shader = AssetDatabase.LoadAssetAtPath<Shader>(Root + "/Shaders/TownCrowd.shader");
            if (!shader || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("TownCrowd.shader is missing or has compilation errors.");
            if (!AssetDatabase.IsValidFolder(Output))
                AssetDatabase.CreateFolder(Root, "Materials");

            var converted = new Dictionary<Material, Material>();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                var slots = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < slots.Length; ++i)
                {
                    var source = slots[i];
                    if (!source)
                        throw new InvalidOperationException($"Missing material on {model.name}/{renderer.name} [{i}]");
                    if (source.shader == shader) continue;

                    // A prop attached by the scene builder can have its own shader.
                    string path = AssetDatabase.GetAssetPath(source);
                    if (!path.StartsWith(Sources, StringComparison.Ordinal)) continue;
                    if (!converted.TryGetValue(source, out var material))
                    {
                        material = ConvertMaterial(source, path, shader);
                        converted.Add(source, material);
                    }
                    slots[i] = material;
                    changed = true;
                }
                if (!changed) continue;
                renderer.sharedMaterials = slots;
                if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }

        static Material ConvertMaterial(Material source, string path, Shader shader)
        {
            if (!source.shader || source.shader.name != "Universal Render Pipeline/Unlit" ||
                !path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Expected a remapped URP Unlit NPC material at " + path);

            // Jun and Haruka both contain M_Eye. Keep their textures and GUIDs distinct.
            string group = path.Substring(Sources.Length).Split('/')[0];
            string name = group + "_" + Path.GetFileNameWithoutExtension(path);
            string destination = Output + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(destination);
            bool create = !material;
            if (create)
                material = new Material(shader) { name = name };
            else if (material.shader != shader)
                throw new InvalidOperationException("Unexpected material at " + destination);

            material.SetTexture("_BaseMap", source.GetTexture("_BaseMap"));
            material.SetTextureOffset("_BaseMap", source.GetTextureOffset("_BaseMap"));
            material.SetTextureScale("_BaseMap", source.GetTextureScale("_BaseMap"));
            material.SetColor("_BaseColor", source.GetColor("_BaseColor"));
            foreach (string property in SurfaceProperties)
                material.SetFloat(property, source.GetFloat(property));

            string key = source.name.ToLowerInvariant();
            bool face = key.Contains("face") || key.Contains("eye") || key.Contains("mouth") ||
                        key.Contains("脸部") || key.Contains("眼睛");
            bool skin = key.Contains("skin") || key.Contains("body") || key.Contains("皮肤");
            bool hair = key.Contains("hair") || key.Contains("头发");
            material.SetFloat("_Portrait", face ? 1f : skin ? .55f : 0f);
            material.SetFloat("_Hair", hair ? 1f : 0f);
            material.SetFloat("_Visibility", 1f);

            bool transparent = source.GetFloat("_Surface") > .5f;
            material.SetOverrideTag("RenderType", source.GetTag("RenderType", false, "Opaque"));
            material.renderQueue = source.renderQueue;
            material.doubleSidedGI = source.doubleSidedGI;
            material.SetShaderPassEnabled("ShadowCaster", !transparent);
            material.SetShaderPassEnabled("DepthOnly", !transparent);
            material.SetShaderPassEnabled("DepthNormalsOnly", !transparent);
            if (create)
                AssetDatabase.CreateAsset(material, destination);
            else
                EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }
    }
}
