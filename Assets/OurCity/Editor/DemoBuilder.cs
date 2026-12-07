using System;
using System.IO;
using OurCity.CameraControl;
using OurCity.Environment;
using OurCity.Flight;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace OurCity.Editor
{
    /// <summary>Explicit, repeatable authoring tool. Never runs automatically on import.</summary>
    public static class DemoBuilder
    {
        public const string ScenePath = "Assets/OurCity/Scenes/NeighborhoodDemo.unity";
        const string Root = "Assets/OurCity";

        [MenuItem("Our City/Rebuild Demo Assets")]
        public static void RebuildFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) Generate();
        }

        // Unity -batchmode -executeMethod OurCity.Editor.DemoBuilder.Generate -quit
        public static void Generate()
        {
            foreach (string folder in new[] { "Scenes", "Prefabs", "Materials" })
                Directory.CreateDirectory($"{Root}/{folder}");
            AssetDatabase.Refresh();

            var ground = Material("Ground", new Color(0.25f, 0.36f, 0.32f));
            var concrete = Material("Concrete", new Color(0.32f, 0.38f, 0.43f));
            var blue = Material("PadA_Blue", new Color(0.06f, 0.48f, 0.84f));
            var orange = Material("PadB_Orange", new Color(1, 0.47f, 0.09f));
            var white = Material("Markings", new Color(0.93f, 0.97f, 1));
            var body = Material("DroneBody", new Color(0.95f, 0.83f, 0.24f));
            var dark = Material("DroneFrame", new Color(0.055f, 0.08f, 0.12f));
            var wall = Material("Building", new Color(0.56f, 0.67f, 0.74f));
            var trunk = Material("Trunk", new Color(0.36f, 0.19f, 0.1f));
            var leaves = Material("Crown", new Color(0.14f, 0.45f, 0.22f));

            var drone = new GameObject("Drone");
            // Lowest skid face is exactly root Y = 0. All vehicle dimensions are child-local.
            Shape("Body", PrimitiveType.Cube, drone.transform, new Vector3(0, 0.65f, 0), new Vector3(1.15f, 0.4f, 0.85f), body);
            Shape("Payload", PrimitiveType.Cube, drone.transform, new Vector3(0, 0.3f, 0), new Vector3(0.6f, 0.35f, 0.55f), white);
            foreach (float x in new[] { -0.7f, 0.7f })
            {
                Shape("Skid", PrimitiveType.Cube, drone.transform, new Vector3(x, 0.05f, 0), new Vector3(0.1f, 0.1f, 1.4f), dark);
                Shape("Leg", PrimitiveType.Cube, drone.transform, new Vector3(x, 0.33f, 0), new Vector3(0.08f, 0.5f, 0.08f), dark);
            }
            foreach (float z in new[] { -0.65f, 0.65f })
            {
                Shape("Arm", PrimitiveType.Cube, drone.transform, new Vector3(0, 0.7f, z), new Vector3(2, 0.1f, 0.12f), dark);
                foreach (float x in new[] { -1f, 1f })
                    Shape("Rotor", PrimitiveType.Cylinder, drone.transform, new Vector3(x, 0.8f, z), new Vector3(0.85f, 0.025f, 0.85f), dark);
            }
            var dronePrefab = SavePrefab(drone, "Drone");

            var building = new GameObject("Building") { isStatic = true };
            var volume = Shape("Volume", PrimitiveType.Cube, building.transform, Vector3.up * 3, new Vector3(8, 6, 7), wall, true);
            var dimensions = building.AddComponent<BuildingDimensions>();
            SetReference(dimensions, "volume", volume.transform);
            dimensions.ApplyDimensions();
            var buildingPrefab = SavePrefab(building, "Building");

            var tree = new GameObject("Tree") { isStatic = true };
            // Box trunk and sphere crown approximate occupied volumes; no dynamic physics.
            Shape("Trunk", PrimitiveType.Cube, tree.transform, new Vector3(0, 1.75f, 0), new Vector3(0.6f, 3.5f, 0.6f), trunk, true);
            Shape("Crown", PrimitiveType.Sphere, tree.transform, new Vector3(0, 4.5f, 0), new Vector3(4.5f, 4, 4.5f), leaves, true);
            var treePrefab = SavePrefab(tree, "Tree");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.65f, 0.72f, 0.8f);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.8f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48, -35, 0);
            RenderSettings.sun = sun;
            Shape("Ground", PrimitiveType.Cube, null, new Vector3(0, -0.15f, 0), new Vector3(64, 0.3f, 44), ground, true);
            Shape("Service apron", PrimitiveType.Cube, null, new Vector3(0, 0.015f, 0), new Vector3(40, 0.03f, 8), concrete, true);
            // Discontinuous centerline makes the 30-meter horizontal route leg readable from above.
            for (int x = -11; x <= 11; x += 3)
                Shape("Route marking", PrimitiveType.Cube, null, new Vector3(x, 0.045f, 0), new Vector3(1, 0.01f, 0.12f), white);

            Transform a = Pad("Pad A", -15, blue, white, false);
            Transform b = Pad("Pad B", 15, orange, white, true);
            var droneInstance = (GameObject)PrefabUtility.InstantiatePrefab(dronePrefab);
            droneInstance.transform.position = a.position;
            var buildingInstance = (GameObject)PrefabUtility.InstantiatePrefab(buildingPrefab);
            buildingInstance.transform.position = new Vector3(-3, 0, 12);
            var treeInstance = (GameObject)PrefabUtility.InstantiatePrefab(treePrefab);
            treeInstance.transform.position = new Vector3(13, 0, 11);

            var mission = new GameObject("Preset Mission").AddComponent<DroneMission>();
            SetReference(mission, "drone", droneInstance.transform);
            SetReference(mission, "padA", a);
            SetReference(mission, "padB", b);

            var camera = new GameObject("Free Camera", typeof(Camera), typeof(AudioListener), typeof(FreeCamera)).GetComponent<Camera>();
            var toolbar = mission.gameObject.AddComponent<OurCity.UI.SimulationToolbar>();
            SetReference(toolbar, "mission", mission);
            SetReference(toolbar, "view", camera.GetComponent<FreeCamera>());
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(28, 25, -34);
            camera.transform.LookAt(new Vector3(0, 3, 1));
            camera.fieldOfView = 55;
            camera.farClipPlane = 300;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.66f, 0.8f, 0.9f);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"OURCITY_GENERATED: {ScenePath}; Unity {Application.unityVersion}; URP + Input System.");
        }

        static Transform Pad(string name, float x, UnityEngine.Material color, UnityEngine.Material white, bool letterB)
        {
            var pad = new GameObject(name) { isStatic = true };
            pad.transform.position = new Vector3(x, 0, 0);
            Shape("Surface", PrimitiveType.Cylinder, pad.transform, new Vector3(0, 0.1f, 0), new Vector3(4, 0.1f, 4), color, true);
            var anchor = new GameObject("Ground Contact Anchor").transform;
            anchor.SetParent(pad.transform, false);
            anchor.localPosition = new Vector3(0, 0.2f, 0);
            // Geometric A/B labels use original primitives and need no font or text shader.
            if (!letterB)
            {
                Stroke(pad.transform, white, new Vector3(-0.3f, 0.21f, 0), 1.6f, 22);
                Stroke(pad.transform, white, new Vector3(0.3f, 0.21f, 0), 1.6f, -22);
                Shape("A crossbar", PrimitiveType.Cube, pad.transform, new Vector3(0, 0.21f, -0.1f), new Vector3(0.65f, 0.015f, 0.13f), white);
            }
            else
            {
                Stroke(pad.transform, white, new Vector3(-0.5f, 0.21f, 0), 1.6f, 0);
                foreach (float z in new[] { -0.75f, 0, 0.75f })
                    Shape("B bar", PrimitiveType.Cube, pad.transform, new Vector3(-0.05f, 0.21f, z), new Vector3(0.9f, 0.015f, 0.13f), white);
                foreach (float z in new[] { -0.37f, 0.37f })
                    Stroke(pad.transform, white, new Vector3(0.4f, 0.21f, z), 0.7f, 0);
            }
            return anchor;
        }

        static void Stroke(Transform parent, UnityEngine.Material material, Vector3 position, float length, float angle)
        {
            var stroke = Shape("Letter stroke", PrimitiveType.Cube, parent, position, new Vector3(0.13f, 0.015f, length), material);
            stroke.transform.localRotation = Quaternion.Euler(0, angle, 0);
        }

        static GameObject Shape(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, UnityEngine.Material material, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            if (!collider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            else if (type == PrimitiveType.Cylinder)
            {
                // Unity's default capsule expands under a wide, flat cylinder's nonuniform scale.
                // Static pad surfaces use the cylinder mesh so the top remains at the anchor.
                UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
                go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            }
            go.isStatic = parent == null || parent.gameObject.isStatic;
            return go;
        }

        static UnityEngine.Material Material(string name, Color color)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(path);
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new InvalidOperationException("URP/Lit shader is unavailable.");
                material = new UnityEngine.Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.18f);
            EditorUtility.SetDirty(material);
            return material;
        }

        static GameObject SavePrefab(GameObject source, string name)
        {
            var prefab = PrefabUtility.SaveAsPrefabAsset(source, $"{Root}/Prefabs/{name}.prefab");
            UnityEngine.Object.DestroyImmediate(source);
            return prefab;
        }

        static void SetReference(UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(field).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void BuildWindows()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/Windows/SkyDeliverySimulator.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Desktop build failed: {report.summary.result}");
            Debug.Log($"OURCITY_BUILD_PASSED: {report.summary.totalSize} bytes.");
        }
    }
}
