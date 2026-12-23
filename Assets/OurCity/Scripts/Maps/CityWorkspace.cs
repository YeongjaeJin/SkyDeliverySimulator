using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using OurCity.CameraControl;
using OurCity.Flight;
using UnityEngine;
using UnityEngine.Rendering;

namespace OurCity.Maps
{
    public sealed partial class CityWorkspace : MonoBehaviour
    {
        enum Page { Library, Create, Draft, Review, Busy, View, Rename, Delete, Providers, Online, OnlinePreview }
        Page page;
        readonly List<GameObject> hidden = new List<GameObject>();
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        List<MapRecord> maps = new List<MapRecord>();
        MapStore store;
        MapRecord draft, selected;
        string csv, asc, east, north, newName, error = "", activity;
        Camera lens;
        FreeCamera navigation;
        GameObject modelRoot;
        Transform droneTemplate;
        Task<(MapRecord record, CityModel model)> pending;
        Page failurePage;
        static readonly int[] Radii = { 500, 1000, 2000 };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartPlayer()
        {
            if (!Application.isEditor) Launch();
        }

        public static void Launch()
        {
            if (FindAnyObjectByType<CityWorkspace>() == null)
                new GameObject("City map workspace").AddComponent<CityWorkspace>();
        }

        void Awake()
        {
            store = new MapStore(Path.Combine(Application.persistentDataPath,"CityMaps"));
            droneTemplate = FindAnyObjectByType<DroneMission>()?.Drone;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (root == gameObject || !root.activeSelf || root.GetComponent<Light>() != null) continue;
                hidden.Add(root);
                root.SetActive(false);
            }
            var eye = new GameObject("Map camera");
            eye.transform.SetParent(transform,false);
            lens = eye.AddComponent<Camera>();
            eye.AddComponent<AudioListener>();
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(0.09f,0.14f,0.17f);
            navigation = eye.AddComponent<FreeCamera>();
            navigation.enabled = false;
            InitializeWorkspaceUI();
            ShowLibrary();
        }

        void Navigate(Page next)
        {
            if (page == Page.Online && next != Page.Online && next != Page.OnlinePreview) CancelOnlineWork();
            page = next;
            SetError("");
            DrawPage();
        }

        void ShowLibrary()
        {
            var errors = new List<string>();
            List<MapRecord> library;
            try { library = store.List(errors); }
            catch (Exception ex) { library = new List<MapRecord>(); errors.Add(ex.Message); }
            PresentLibrary(library, errors);
        }

        void PresentLibrary(List<MapRecord> library, List<string> errors)
        {
            navigation.enabled = false;
            DisposeModel();
            maps = library;
            page = Page.Library;
            SetError(string.Join("\n", errors));
            DrawPage();
        }

        void Update()
        {
            if (page == Page.View) UpdateFlight();
            if (pending == null || !pending.IsCompleted) return;
            var job = pending;
            pending = null;
            try
            {
                var result = job.GetAwaiter().GetResult();
                selected = result.record;
                ShowModel(result.model);
            }
            catch (Exception ex)
            {
                DisposeModel();
                if (failurePage == Page.Library) ShowLibrary();
                else Navigate(failurePage);
                SetError(ex.Message);
            }
        }

        void StartJob(string status, Page onFailure, Func<(MapRecord,CityModel)> work)
        {
            failurePage = onFailure;
            activity = status;
            Navigate(Page.Busy);
            pending = Task.Run(work);
        }

        void BeginDraft()
        {
            draft = new MapRecord();
            csv = asc = east = north = "";
            Navigate(Page.Draft);
        }

        void UseSample()
        {
            string folder = Path.Combine(Application.streamingAssetsPath,"SyntheticCity");
            csv = Path.Combine(folder,"buildings.csv");
            asc = Path.Combine(folder,"ground.asc");
            if (string.IsNullOrWhiteSpace(draft.name)) draft.name = "우리동네123";
            east = "1000000";
            north = "2000000";
            draft.radius = 500;
            draft.footprints = SampleSource(csv);
            draft.elevation = SampleSource(asc);
        }

        static LayerSource SampleSource(string path) => new LayerSource {
            name = "SyntheticCity test fixture", fileName = Path.GetFileName(path),
            attribution = "SkyDeliverySimulator synthetic data"
        };

        void Review()
        {
            draft.east = MapNumbers.Parse(east,"center easting");
            draft.north = MapNumbers.Parse(north,"center northing");
            CityImporter.CheckFile(csv,".csv","building");
            CityImporter.CheckFile(asc,".asc","elevation");
            draft.Validate();
            Navigate(Page.Review);
        }

        void ShowModel(CityModel model)
        {
            DisposeModel();
            flight = store.ReadFlight(selected.id);
            flight.Restore();
            ShowGeometry(model, selected);
            foreach (var point in flight.points) RefreshClearance(point);
            Navigate(Page.View);
        }

        void ShowGeometry(CityModel model, MapRecord record, MapAttempt attempt = null)
        {
            city = model;
            modelRoot = new GameObject("Generated city");
            modelRoot.transform.SetParent(transform,false);
            attempt?.Stage("unity_terrain", "Preparing terrain for the preview…");
            Bounds bounds = AddSurface(model.terrain,"Ground elevation",new Color(0.27f,0.44f,0.38f),attempt);
            attempt?.Stage("unity_buildings", "Preparing buildings for the preview…");
            if (model.buildings.vertices.Count != 0)
                bounds.Encapsulate(AddSurface(model.buildings,"Buildings",new Color(0.89f,0.74f,0.5f)));
            cityBounds = bounds;
            attempt?.Stage("camera", "Framing map preview…");
            navigation.enabled = true;
            navigation.FrameCity(record.radius, bounds);
        }

        Bounds AddSurface(MapSurface surface, string title, Color tint, MapAttempt attempt = null)
        {
            var mesh = new Mesh { name = title, indexFormat = surface.vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            owned.Add(mesh);
            mesh.SetVertices(surface.vertices);
            mesh.SetTriangles(surface.triangles,0);
            mesh.RecalculateNormals();
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            owned.Add(material);
            material.SetColor("_BaseColor",tint);
            material.SetFloat("_Smoothness",0.12f);
            var go = new GameObject(title,typeof(MeshFilter),typeof(MeshRenderer));
            go.transform.SetParent(modelRoot.transform,false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (surface == city.terrain)
            {
                attempt?.Stage("unity_collider", "Preparing terrain collisions…");
                terrain = go.AddComponent<MeshCollider>();
                terrain.sharedMesh = mesh;
            }
            return mesh.bounds;
        }

        void DisposeModel()
        {
            ClearFlightView();
            if (modelRoot != null) Destroy(modelRoot);
            modelRoot = null;
            foreach (var asset in owned) Destroy(asset);
            owned.Clear();
        }

        void OnDestroy()
        {
            DisposeModel();
            foreach (var obj in hidden) if (obj != null) obj.SetActive(true);
            DisposeOnline();
            DisposeWorkspaceUI();
        }

    }
}
