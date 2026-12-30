using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using static Sakuramachi.Town.NpcMotionCalibrator;

namespace Sakuramachi.Town
{
    // Batch rebuild of the standalone exercise court. No changes to the town,
    // the shared character prefab, player build settings or navigation defaults.
    public static class D14ReviewBuilder
    {
        const string Folder = "Assets/Scenes/D14MotionReview";
        const string Town = "Assets/Art/Scenes/SakuramachiTown/";
        const float Size = 72;

        public static void Create()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run the review builder in batch mode.");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Scenes", "D14MotionReview");
            var actor = ((GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Rig), scene))
                .GetComponent<NpcLocomotion>();
            var camera = new GameObject("Orbit", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera";
            camera.fieldOfView = 41;
            camera.nearClipPlane = .035f;
            camera.farClipPlane = 135;
            var review = new GameObject("D14 motion review").AddComponent<D14MotionReview>();
            review.actor = actor;
            review.view = camera;
            var court = new GameObject("Pacing court").transform;
            Layout(court);
            Daylight();
            review.ground = Bake(court, actor.GetComponent<NavMeshAgent>(), out var spawn);
            // The flat NavMesh is quantized half a voxel above the source. Put
            // the grid and its click collider on the same plane as the feet.
            foreach (Transform part in court)
                if (part.name == "Court" || part.name == "Lane") part.localPosition += Vector3.up * spawn.y;
            actor.transform.position = spawn;
            PrefabUtility.RecordPrefabInstancePropertyModifications(actor.transform);
            var rotation = Quaternion.Euler(11, 0, 0);
            camera.transform.SetPositionAndRotation(spawn + Vector3.up * .83f - rotation * Vector3.forward * 3.35f, rotation);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, Folder + ".unity"))
                throw new InvalidOperationException("Could not save review scene.");
            Debug.Log($"D14 REVIEW SCENE {scene.path} start={spawn:F3}");
        }

        static void Daylight()
        {
            RenderSettings.skybox = Load<Material>(Town + "Lighting/SpringSky.mat");
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.75f, .845f, 1);
            RenderSettings.ambientEquatorColor = new Color(.74f, .74f, .8f);
            RenderSettings.ambientGroundColor = new Color(.51f, .45f, .49f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(.78f, .87f, .98f);
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 27;
            RenderSettings.fogEndDistance = 90;
            var sun = new GameObject("Daylight").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(50, -38, 0);
            sun.color = new Color(1, .965f, .91f);
            sun.intensity = .9f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .78f;
            RenderSettings.sun = sun;
        }

        // A four metre repeat. One metre seams, crossings and quarter metre
        // ticks give the viewer fixed ground references even in the shoe close-up.
        static Material CourtSurface()
        {
            const string image = Folder + "/Metres.png";
            const string path = Folder + "/Court.mat";
            var tile = new Texture2D(256, 256, TextureFormat.RGB24, false);
            for (int j = 0; j < 256; j++)
            for (int i = 0; i < 256; i++)
            {
                int u = i % 64, v = j % 64;
                var color = ((i / 64 + j / 64) & 1) == 0
                    ? new Color32(107, 122, 132, 255) : new Color32(114, 128, 137, 255);
                if (u == 0 || v == 0) color = new Color32(74, 85, 90, 255);
                if ((u <= 1 && (v + 5) % 64 <= 10) || (v <= 1 && (u + 5) % 64 <= 10))
                    color = new Color32(228, 237, 227, 255);
                else if ((u % 16 == 0 && v < 4) || (v % 16 == 0 && u < 4))
                    color = new Color32(57, 75, 84, 255);
                tile.SetPixel(i, j, color);
            }
            File.WriteAllBytes(image, tile.EncodeToPNG());
            Object.DestroyImmediate(tile);
            AssetDatabase.ImportAsset(image, ImportAssetOptions.ForceSynchronousImport);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", Load<Texture2D>(image));
            mat.SetTextureScale("_BaseMap", Vector2.one * (Size / 4));
            mat.SetFloat("_Smoothness", .08f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameObject Box(Transform parent, string name, Vector3 centre, Vector3 size, Material mat,
            bool solid = false)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = centre;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!solid) Object.DestroyImmediate(box.GetComponent<BoxCollider>());
            return box;
        }

        static void Layout(Transform court)
        {
            var rim = Load<Material>(Town + "Materials/244_paperWhite.mat");
            var lawn = Load<Material>(Town + "Materials/136_Grassland.mat");
            var bloom = Load<Material>(Town + "Materials/295_SakuraSilk_Tree.mat");
            var bark = Load<Material>(Town + "Materials/016_Bark.mat");
            var tree = Load<GameObject>(Town + "Models/LOD1/Z_River.fbx").transform.Find("StreetCherry.004");
            if (!tree) throw new InvalidOperationException("Missing StreetCherry.004");
            void Cherry(float x, float y, float z)
            {
                var t = Object.Instantiate(tree, new Vector3(x, y, z),
                    Quaternion.Euler(0, x * 7 + z * 19, 0) * tree.rotation, court);
                t.name = "Cherry";
                foreach (var part in t.GetComponentsInChildren<MeshRenderer>())
                    part.sharedMaterial = part.name.StartsWith("Foliage", StringComparison.Ordinal) ? bloom : bark;
            }
            Box(court, "Court", Vector3.down * .12f, new Vector3(Size, .24f, Size), CourtSurface(), true);
            Box(court, "Meadow", Vector3.down * .33f, new Vector3(190, .2f, 190), lawn);
            foreach (int side in new[] { -1, 1 })
            {
                Box(court, "Lane", new Vector3(side * 2.5f, .002f, 0), new Vector3(.075f, .004f, Size), rim);
                Box(court, "Kerb", new Vector3(side * 36, 0, 0), new Vector3(.32f, .26f, Size), rim, true);
                Box(court, "Kerb", new Vector3(0, 0, side * 36), new Vector3(Size, .26f, .32f), rim, true);
                for (int k = -4; k <= 4; k++)
                {
                    Cherry(side * 40, -.23f, k * 8);
                    Cherry(k * 8, -.23f, side * 40);
                }
                for (int k = -2; k <= 2; k++)
                {
                    float x = side * (k % 2 == 0 ? 9 : 7), z = k * 14;
                    Box(court, "Corner", new Vector3(x, .315f, z), new Vector3(3.6f, .63f, 5.6f), rim, true);
                    Box(court, "Lawn", new Vector3(x, .63f, z), new Vector3(3.2f, .06f, 5.2f), lawn);
                    Cherry(x, .65f, z);
                }
            }
        }

        static NavMeshData Bake(Transform court, NavMeshAgent agent, out Vector3 spawn)
        {
            const string path = Folder + "/Walkable.asset";
            var settings = NavMesh.GetSettingsByID(agent.agentTypeID);
            settings.agentRadius = agent.radius;
            settings.agentHeight = agent.height;
            settings.agentClimb = .20f;
            settings.overrideVoxelSize = true;
            // Fit the flat court in a single tile with its own local origin.
            settings.voxelSize = agent.radius / 3;
            settings.overrideTileSize = true;
            settings.tileSize = 1024;
            var bounds = new Bounds(Vector3.zero, new Vector3(Size + 2, 6, Size + 2));
            var sources = new List<NavMeshBuildSource>();
            foreach (var box in court.GetComponentsInChildren<BoxCollider>())
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(box.transform.TransformPoint(box.center), box.transform.rotation, Vector3.one),
                    size = Vector3.Scale(box.size, box.transform.lossyScale),
                    area = box.name == "Court" ? 0 : NavMesh.GetAreaFromName("Not Walkable")
                });
            var data = AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
            if (!data)
            {
                data = new NavMeshData(agent.agentTypeID);
                AssetDatabase.CreateAsset(data, path);
            }
            data.position = new Vector3(-37, 0, -37);
            bounds.center -= data.position;
            if (!UnityEngine.AI.NavMeshBuilder.UpdateNavMeshData(data, settings, sources, bounds))
                throw new InvalidOperationException("Could not bake review court.");
            EditorUtility.SetDirty(data);
            var surface = NavMesh.AddNavMeshData(data);
            try
            {
                var start = new Vector3(0, 0, -21);
                var lane = new Vector3(0, 0, 33);
                var corner = new Vector3(7, 0, -14);
                bool sampled = NavMesh.SamplePosition(start, out var hit, .2f, 1);
                if (!surface.valid || !sampled)
                    throw new InvalidOperationException($"Court spawn {start:F3} surface={surface.valid} sampled={sampled}");
                bool blocked = NavMesh.Raycast(hit.position, lane, out var laneHit, 1);
                bool planter = NavMesh.Raycast(hit.position, corner, out var planterHit, 1);
                Debug.Log($"D14 REVIEW COURT spawn={hit.position:F3} lane={lane:F3} blocked={blocked} hit={laneHit.position:F3} corner={corner:F3} blocked={planter} hit={planterHit.position:F3}");
                if (blocked || !planter)
                    throw new InvalidOperationException("Check the review lane and corner.");
                spawn = hit.position;
            }
            finally { if (surface.valid) surface.Remove(); }
            return data;
        }
    }
}
