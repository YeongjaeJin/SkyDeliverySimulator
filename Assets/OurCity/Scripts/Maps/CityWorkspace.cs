using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using OurCity.CameraControl;
using UnityEngine;
using UnityEngine.Rendering;

namespace OurCity.Maps
{
    public sealed class CityWorkspace : MonoBehaviour
    {
        enum Page { Library, Draft, Review, Busy, View, Rename, Delete }
        Page page;
        readonly List<GameObject> hidden = new List<GameObject>();
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        List<MapRecord> maps = new List<MapRecord>();
        MapStore store;
        MapRecord draft, selected;
        string csv, asc, east, north, newName, error = "", activity;
        Vector2 scroll;
        float inputWidth;
        Camera lens;
        FreeCamera navigation;
        GameObject modelRoot;
        bool details;
        Task<(MapRecord record, CityModel model)> pending;
        Page failurePage;
        GUIStyle heading, section, body, field, button;
        Font font;
        static readonly int[] Radii = { 500, 1000, 2000 };

        public static void Launch()
        {
            if (FindAnyObjectByType<CityWorkspace>() == null)
                new GameObject("City map workspace").AddComponent<CityWorkspace>();
        }

        void Awake()
        {
            store = new MapStore(Path.Combine(Application.persistentDataPath,"CityMaps"));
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
            ShowLibrary();
        }

        void Navigate(Page next)
        {
            page = next;
            scroll = Vector2.zero;
            error = "";

        }

        void ShowLibrary()
        {
            navigation.enabled = false;
            DisposeModel();
            Navigate(Page.Library);
            var errors = new List<string>();
            try { maps = store.List(errors); }
            catch (Exception ex) { maps.Clear(); errors.Add(ex.Message); }
            error = string.Join("\n",errors);
        }

        void Update()
        {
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
                if (failurePage == Page.Library) ShowLibrary();
                else Navigate(failurePage);
                error = ex.Message;
            }
        }

        void StartJob(string status, Page onFailure, Func<(MapRecord,CityModel)> work)
        {
            Navigate(Page.Busy);
            failurePage = onFailure;
            activity = status;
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
            modelRoot = new GameObject("Generated city");
            modelRoot.transform.SetParent(transform,false);
            Bounds bounds = AddSurface(model.terrain,"Ground elevation",new Color(0.27f,0.44f,0.38f));
            if (model.buildings.vertices.Count != 0)
                bounds.Encapsulate(AddSurface(model.buildings,"Buildings",new Color(0.89f,0.74f,0.5f)));
            navigation.enabled = true;
            navigation.FrameCity(selected.radius,bounds);
            details = failurePage == Page.Library;
            Navigate(Page.View);
        }

        Bounds AddSurface(MapSurface surface, string title, Color tint)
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
            return mesh.bounds;
        }

        void DisposeModel()
        {
            if (modelRoot != null) Destroy(modelRoot);
            foreach (var asset in owned) Destroy(asset);
            owned.Clear();
        }

        void OnDestroy()
        {
            DisposeModel();
            foreach (var obj in hidden) if (obj != null) obj.SetActive(true);
            if (font != null) Destroy(font);
        }

        void Styles()
        {
            if (body != null) return;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic","Segoe UI","Arial" },18);
            body = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, wordWrap = true, richText = false };
            heading = new GUIStyle(body) { fontSize = 28, fontStyle = FontStyle.Bold };
            section = new GUIStyle(body) { fontSize = 17, fontStyle = FontStyle.Bold };
            section.normal.textColor = new Color(0.62f,0.85f,0.79f);
            field = new GUIStyle(GUI.skin.textField) { font = font, fontSize = 16, padding = new RectOffset(7,7,4,4) };
            button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 15, padding = new RectOffset(12,12,6,6) };
        }

        void OnGUI()
        {
            Styles();
            float scale = Mathf.Clamp(Screen.height/800f,0.78f,1.6f);
            float w = Screen.width/scale, h = Screen.height/scale;
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            Rect area;
            if (page == Page.View)
                area = new Rect(12,12,Mathf.Min(480,w-24), details ? Mathf.Min(590,h-24) : 127);
            else
            {
                float width = Mathf.Min(780,w-24);
                area = new Rect((w-width)/2,12,width,h-24);
            }
            navigation.OverlayPixels = new Rect(area.x*scale,area.y*scale,area.width*scale,area.height*scale);
            var previous = GUI.color;
            GUI.color = new Color(0.10f,0.18f,0.21f,0.97f);
            GUI.DrawTexture(area,Texture2D.whiteTexture);
            GUI.color = previous;
            area.xMin += 18; area.xMax -= 18; area.yMin += 10; area.yMax -= 10;
            inputWidth = Mathf.Max(30,area.width - 155 - GUI.skin.verticalScrollbar.fixedWidth - 16);
            GUILayout.BeginArea(area);
            if (error.Length != 0)
            {
                GUI.contentColor = new Color(1f,0.78f,0.58f);
                Label(error);
                GUI.contentColor = Color.white;
            }
            scroll = GUILayout.BeginScrollView(scroll);
            switch (page)
            {
                case Page.Library: Library(); break;
                case Page.Draft: Draft(); break;
                case Page.Review: ReviewPage(); break;
                case Page.View: ViewPage(); break;
                case Page.Rename: RenamePage(); break;
                case Page.Delete: DeletePage(); break;
                case Page.Busy: Title(activity); break;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.matrix = matrix;
        }

        void Title(string value) => GUILayout.Label(value,heading);
        void Label(string value) => GUILayout.Label(value,body);
        void Section(string value) { GUILayout.Space(9); GUILayout.Label(value,section); }
        void Action(string label, Action action)
        {
            if (!GUILayout.Button(label,button)) return;
            try { action(); }
            catch (Exception ex) { error = ex.Message; }
        }
        string Field(string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label,body,GUILayout.Width(155));
            value = GUILayout.TextField(value ?? "",field,GUILayout.Width(inputWidth));
            GUILayout.EndHorizontal();
            return value;
        }

        void Library()
        {
            Title("Saved Maps");
            GUILayout.BeginHorizontal();
            Action("Create Map",BeginDraft);
            Action("Return to flight",() => Destroy(gameObject));
            GUILayout.EndHorizontal();
            if (maps.Count == 0) Label("No saved maps yet.");
            foreach (var m in maps)
            {
                Section(m.name);
                Label(Summary(m));
                GUILayout.BeginHorizontal();
                Action("Open",() => StartJob("Opening map…",Page.Library,() => {
                    var record = store.Open(m.id,out var model);
                    return (record,model);
                }));
                Action("Rename",() => { selected = m; newName = m.name; Navigate(Page.Rename); });
                Action("Delete",() => { selected = m; Navigate(Page.Delete); });
                GUILayout.EndHorizontal();
            }
        }

        void Draft()
        {
            Title("Create Map");
            Action("Use synthetic sample files and center",UseSample);
            Section("Map details");
            draft.name = Field("Map name",draft.name);
            draft.creationDate = Field("Date · YYYY-MM-DD",draft.creationDate);
            draft.centerLabel = Field("Center description",draft.centerLabel);
            Label("Use EPSG:5179 for the center and both layers. Coordinates and elevations are in meters.");
            east = Field("Easting (X)",east);
            north = Field("Northing (Z)",north);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Radius",body,GUILayout.Width(155));
            int index = GUILayout.Toolbar(Array.IndexOf(Radii,draft.radius),new[] { "500 m","1,000 m","2,000 m" },button);
            draft.radius = Radii[index];
            GUILayout.EndHorizontal();
            SourceForm("Building footprints","UTF-8 CSV · WKT and height_m · use unknown for a 10 m fallback","csv",ref csv,draft.footprints);
            SourceForm("Ground elevation","ESRI ASCII Grid · square cells · elevation in meters","asc",ref asc,draft.elevation);
            GUILayout.Space(12);
            GUILayout.BeginHorizontal();
            Action("Saved Maps",ShowLibrary);
            Action("Review map",Review);
            GUILayout.EndHorizontal();
        }

        void SourceForm(string title, string hint, string extension, ref string path, LayerSource source)
        {
            Section(title);
            Label(hint);
            string next = Field("Local file",path);
            if (GUILayout.Button("Browse " + extension.ToUpperInvariant() + "…",button))
            {
                try { next = WindowsMapFile.Select(extension,path) ?? path; }
                catch (Exception ex) { error = ex.Message; }
            }
            if (next != path)
            {
                path = next;
                // Replacing a sample or a real input requires fresh provenance.
                source.fileName = next.Substring(Math.Max(next.LastIndexOf('/'),
                    next.LastIndexOf('\\'))+1);
                source.name = source.url = source.attribution = "";
                source.referenceDate = "unknown";
            }
            source.name = Field("Source name",source.name);
            source.url = Field("URL (if available)",source.url);
            source.fileName = Field("Dataset / file name",source.fileName);
            source.referenceDate = Field("Source date or unknown",source.referenceDate);
            source.attribution = Field("Attribution (if any)",source.attribution);
        }

        static string Summary(MapRecord m) => FormattableString.Invariant(
            $"{m.creationDate}   ·   E {m.east:G12}   N {m.north:G12}   ·   {m.radius:N0} m radius");
        void Metadata(MapRecord m, bool review)
        {
            Label(Summary(m));
            Label("Center description: " + (m.centerLabel.Length == 0 ? "—" : m.centerLabel));
            Label(m.crs + "   ·   " + m.axes);
            if (!review) Label(FormattableString.Invariant($"Center elevation: {m.elevationReference:G10} m   ·   {m.buildings} buildings   ·   {m.unknownHeights} unknown heights (10 m)"));
            SourceInfo("Building footprints",m.footprints,review ? csv : null);
            SourceInfo("Ground elevation",m.elevation,review ? asc : null);
        }
        void SourceInfo(string title, LayerSource s, string path)
        {
            Section(title);
            if (path != null) Label("Selected file: " + path);
            Label(s.name + "   ·   " + s.fileName);
            Label("URL: " + (string.IsNullOrEmpty(s.url) ? "—" : s.url));
            Label("Source date: " + s.referenceDate + "   ·   Imported: " + (s.imported ?? "on creation"));
            Label("Attribution: " + (string.IsNullOrEmpty(s.attribution) ? "—" : s.attribution));
        }
        void ReviewPage()
        {
            Title("Review map");
            Section(draft.name);
            Metadata(draft,true);
            Section("Only the name can be changed after saving.");
            GUILayout.BeginHorizontal();
            Action("Back",() => Navigate(Page.Draft));
            Action("Confirm and Create",() => StartJob("Generating city map…",Page.Draft,() => {
                var record = store.Create(draft,csv,asc,out var model);
                return (record,model);
            }));
            GUILayout.EndHorizontal();
        }
        void ViewPage()
        {
            Title(selected.name);
            Label($"{selected.buildings} buildings   ·   {selected.unknownHeights} unknown heights   ·   {selected.radius} m radius");
            GUILayout.BeginHorizontal();
            Action(navigation.IsTopDown ? "Free view (T)" : "Top-down (T)",navigation.ToggleView);
            Action(details ? "Hide details" : "Map details",() => details = !details);
            Action("Saved Maps",ShowLibrary);
            GUILayout.EndHorizontal();
            if (details) Metadata(selected,false);
        }
        void RenamePage()
        {
            Title("Rename map");
            Label(selected.name);
            newName = Field("Map name",newName);
            GUILayout.BeginHorizontal();
            Action("Cancel",ShowLibrary);
            Action("Save name",() => { store.Rename(selected.id,newName); ShowLibrary(); });
            GUILayout.EndHorizontal();
        }
        void DeletePage()
        {
            Title("Delete map?");
            Label("Delete “" + selected.name + "” and its saved city model? Your original input files are kept.");
            GUILayout.BeginHorizontal();
            Action("Cancel",ShowLibrary);
            Action("Delete map",() => { store.Delete(selected.id); ShowLibrary(); });
            GUILayout.EndHorizontal();
        }
    }
}
