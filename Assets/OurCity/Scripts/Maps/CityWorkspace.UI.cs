using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UIElements;

namespace OurCity.Maps
{
    public sealed partial class CityWorkspace
    {
        UIDocument document;
        PanelSettings panelSettings;
        VisualElement root, world;
        Label errorLabel;
        Font interfaceFont;
        InputActionAsset workspaceActions;

        void InitializeWorkspaceUI()
        {
            if (EventSystem.current == null)
            {
                var input = new GameObject("Map UI Input", typeof(EventSystem), typeof(InputSystemUIInputModule));
                input.transform.SetParent(transform, false);
                var module = input.GetComponent<InputSystemUIInputModule>();
                if (module.actionsAsset != null)
                {
                    // Workspace camera keys must not navigate the UI into a text field.
                    workspaceActions = Instantiate(module.actionsAsset);
                    module.actionsAsset = workspaceActions;
                    var move = module.move?.action;
                    if (move != null)
                        for (int i = 0; i < move.bindings.Count; i++)
                            if (move.bindings[i].path is "<Keyboard>/w" or "<Keyboard>/a" or "<Keyboard>/s" or "<Keyboard>/d")
                                move.ApplyBindingOverride(i, "");
                }
            }
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("Workspace");
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1100, 720);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            var ui = new GameObject("Map UI");
            ui.transform.SetParent(transform, false);
            ui.SetActive(false);
            document = ui.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            ui.SetActive(true);
            root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.AddToClassList("workspace");
            var styles = Resources.Load<StyleSheet>("WorkspaceStyle");
            if (styles != null) root.styleSheets.Add(styles);
            interfaceFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Segoe UI", "Arial" }, 16);
            if (interfaceFont != null) root.style.unityFontDefinition = FontDefinition.FromFont(interfaceFont);
            navigation.BlocksPointer = pixel =>
            {
                if (root.panel == null) return false;
                var picked = root.panel.Pick(RuntimePanelUtils.ScreenToPanel(root.panel, pixel));
                return picked != null && picked != world;
            };
            navigation.CapturesKeyboard = () =>
            {
                var focused = root.focusController?.focusedElement as VisualElement;
                return modal?.panel != null || focused is TextField || focused?.GetFirstAncestorOfType<TextField>() != null;
            };
            root.RegisterCallback<PointerDownEvent>(DismissFlightSearch, TrickleDown.TrickleDown);
            root.RegisterCallback<KeyDownEvent>(DismissFlightSearchOnEscape, TrickleDown.TrickleDown);
        }

        void DisposeWorkspaceUI()
        {
            if (panelSettings != null) Destroy(panelSettings);
            if (interfaceFont != null) Destroy(interfaceFont);
            if (workspaceActions != null) Destroy(workspaceActions);
        }

        void Run(Action action)
        {
            try { SetError(""); action(); }
            catch (Exception ex) { SetError(ex.Message); }
        }

        void SetError(string message)
        {
            error = message;
            if (errorLabel == null) return;
            errorLabel.text = message;
            errorLabel.style.display = message.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        static T Styled<T>(T element, string className) where T : VisualElement
        {
            element.AddToClassList(className);
            return element;
        }
        static VisualElement Row() => Styled(new VisualElement(), "row");
        static void Spacer(VisualElement parent) => parent.Add(new VisualElement
        {
            pickingMode = PickingMode.Ignore, style = { flexGrow = 1 }
        });
        static Label Label(VisualElement parent, string text, string className = "copy")
        {
            var label = Styled(new Label(text), className);
            parent.Add(label);
            return label;
        }
        Button Button(VisualElement parent, string text, Action action)
        {
            var button = Styled(new Button(() => Run(action)) { text = text }, "control");
            parent.Add(button);
            return button;
        }

        void AddFullscreenControl(VisualElement parent)
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer) return;
            Button(parent, "Toggle Fullscreen", () =>
            {
                if (Screen.fullScreen)
                {
                    Screen.SetResolution(1024, 768, FullScreenMode.Windowed);
                    return;
                }
                var display = Screen.mainWindowDisplayInfo;
                Screen.SetResolution(display.width, display.height, FullScreenMode.FullScreenWindow);
            });
        }
        static TextField Field(VisualElement parent, string title, string value, Action<string> change, bool password = false)
        {
            var field = Styled(new TextField(title) { value = value ?? "", isPasswordField = password }, "field");
            field.RegisterValueChangedCallback(evt => change(evt.newValue));
            parent.Add(field);
            return field;
        }
        static void Fill(VisualElement element)
        {
            element.style.position = Position.Absolute;
            element.style.left = element.style.top = element.style.right = element.style.bottom = 0;
        }

        void DrawPage()
        {
            if (root == null) return;
            (root.focusController?.focusedElement as VisualElement)?.Blur();
            root.Clear();
            world = null;
            errorLabel = null;
            navigation.KeyboardCaptured = false;
            if (page == Page.View) { BuildFlightUI(); return; }
            if (page == Page.OnlinePreview) { BuildOnlinePreview(); return; }
            var card = Styled(Styled(new ScrollView(), "surface"), "screen");
            root.Add(card);
            var header = Row();
            card.Add(header);
            Label(header, page switch
            {
                Page.Library => "Saved Maps", Page.Create => "Create Map", Page.Draft => "Import Local Files",
                Page.Review => "Review map", Page.Rename => "Rename map", Page.Delete => "Delete map?",
                Page.Providers => "Map Providers", Page.Online => "Online Map", _ => activity
            }, "title");
            Spacer(header);
            if (page == Page.Library)
            {
                Button(header, "Settings", () => OpenProviderSettings(Page.Library));
                AddFullscreenControl(header);
                Button(header, "Exit App", () => Application.Quit());
            }
            errorLabel = Label(card, "");
            errorLabel.AddToClassList("error");
            SetError(error);
            switch (page)
            {
                case Page.Library: BuildLibrary(card); break;
                case Page.Create:
                    Button(card, "Online Map", BeginOnline);
                    Button(card, "Import Local Files", BeginDraft);
                    Button(card, "Saved Maps", ShowLibrary);
                    break;
                case Page.Draft: BuildDraft(card); break;
                case Page.Review: BuildReview(card); break;
                case Page.Rename:
                    Label(card, selected.name);
                    Field(card, "Map name", newName, v => newName = v);
                    Button(card, "Save name", () => { store.Rename(selected.id, newName); ShowLibrary(); });
                    Button(card, "Cancel", ShowLibrary);
                    break;
                case Page.Delete:
                    Label(card, $"Delete “{selected.name}” and its saved city model?");
                    Button(card, "Delete map", () => { store.Delete(selected.id); ShowLibrary(); });
                    Button(card, "Cancel", ShowLibrary);
                    break;
                case Page.Providers: BuildProviderSettings(card); break;
                case Page.Online: BuildOnline(card); break;
            }
        }

        void BuildLibrary(VisualElement panel)
        {
            Button(panel, "Create Map", () => Navigate(Page.Create));
            if (maps.Count == 0) Label(panel, "No saved maps yet.");
            foreach (var map in maps)
            {
                Label(panel, map.name, "section");
                Label(panel, Summary(map));
                var row = Row();
                panel.Add(row);
                Button(row, "Open", () => StartJob("Opening map…", Page.Library, () =>
                {
                    var record = store.Open(map.id, out var model);
                    return (record, model);
                }));
                Button(row, "Rename", () => { selected = map; newName = map.name; Navigate(Page.Rename); });
                Button(row, "Delete", () => { selected = map; Navigate(Page.Delete); });
            }
        }

        void BuildDraft(VisualElement panel)
        {
            Button(panel, "Use synthetic sample files and center", () => { UseSample(); DrawPage(); });
            Field(panel, "Map name", draft.name, v => draft.name = v);
            Field(panel, "Date · YYYY-MM-DD", draft.creationDate, v => draft.creationDate = v);
            Field(panel, "Center description", draft.centerLabel, v => draft.centerLabel = v);
            Label(panel, "EPSG:5179 for both layers and the center. Coordinates and elevation in meters.");
            Field(panel, "Easting (X)", east, v => east = v);
            Field(panel, "Northing (Z)", north, v => north = v);
            RadiusPicker(panel, draft.radius, value => draft.radius = value);
            SourceForm(panel, "Building footprints", "UTF-8 CSV · WKT and height_m · unknown uses a 10 m fallback",
                "csv", csv, v => csv = v, draft.footprints);
            SourceForm(panel, "Ground elevation", "ESRI ASCII Grid · square cells · elevation in meters",
                "asc", asc, v => asc = v, draft.elevation);
            var row = Row();
            panel.Add(row);
            Button(row, "Saved Maps", ShowLibrary);
            Button(row, "Review map", Review);
        }

        static void RadiusPicker(VisualElement panel, int radius, Action<int> update)
        {
            var choices = new System.Collections.Generic.List<string> { "500 m", "1,000 m", "2,000 m" };
            var selector = Styled(new DropdownField("Radius", choices, Array.IndexOf(Radii, radius)), "field");
            selector.RegisterValueChangedCallback(e => update(Radii[choices.IndexOf(e.newValue)]));
            panel.Add(selector);
        }

        void SourceForm(VisualElement panel, string title, string help, string extension, string file,
            Action<string> setFile, LayerSource source)
        {
            Label(panel, title, "section");
            Label(panel, help);
            var input = Field(panel, "Local file", file, _ => { });
            Button(panel, $"Browse {extension.ToUpperInvariant()}…", () =>
            {
                string chosen = WindowsMapFile.Select(extension, input.value);
                if (chosen != null) input.value = chosen;
            });
            var name = Field(panel, "Source name", source.name, v => source.name = v);
            var url = Field(panel, "Source URL", source.url, v => source.url = v);
            var dataset = Field(panel, "Dataset / file name", source.fileName, v => source.fileName = v);
            var date = Field(panel, "Source date or unknown", source.referenceDate, v => source.referenceDate = v);
            var attribution = Field(panel, "Attribution", source.attribution, v => source.attribution = v);
            input.RegisterValueChangedCallback(e =>
            {
                setFile(e.newValue);
                string next = e.newValue;
                source.fileName = next.Substring(Math.Max(next.LastIndexOf('/'), next.LastIndexOf('\\')) + 1);
                source.name = source.url = source.attribution = "";
                source.referenceDate = "unknown";
                dataset.SetValueWithoutNotify(source.fileName);
                name.SetValueWithoutNotify(""); url.SetValueWithoutNotify(""); attribution.SetValueWithoutNotify("");
                date.SetValueWithoutNotify("unknown");
            });
        }

        void BuildReview(VisualElement panel)
        {
            Metadata(panel, draft, true);
            Label(panel, "After saving, only the map name can be edited.");
            var row = Row();
            panel.Add(row);
            Button(row, "Back", () => Navigate(Page.Draft));
            Button(row, "Confirm and Create", () => StartJob("Generating city map…", Page.Draft, () =>
            {
                var record = store.Create(draft, csv, asc, out var model);
                return (record, model);
            }));
        }

        static string Summary(MapRecord map) => FormattableString.Invariant(
            $"{map.creationDate} · E {map.east:G12} · N {map.north:G12} · {map.radius:N0} m radius");
        void Metadata(VisualElement panel, MapRecord map, bool review = false)
        {
            Label(panel, map.name, "section");
            Label(panel, Summary(map));
            if (!string.IsNullOrWhiteSpace(map.centerLabel)) Label(panel, map.centerLabel);
            Label(panel, map.crs + " · " + map.axes);
            if (!review)
            {
                Label(panel, FormattableString.Invariant($"Center elevation {map.elevationReference:F2} m · {map.buildings} buildings"));
                Label(panel, $"Building heights · {map.buildings - map.unknownHeights} from source · {map.unknownHeights} estimated (10 m)");
                Label(panel, FormattableString.Invariant(
                    $"Terrain relative to pin · min {map.terrainMin:+0.00;-0.00;0.00} m · max {map.terrainMax:+0.00;-0.00;0.00} m"));
                if (map.coverage == MapCoverage.Partial)
                    Label(panel, "Partial · Building coverage is incomplete or unverified.", "error");
                else if (map.coverage == MapCoverage.Verified)
                    Label(panel, "Verified · Data checks passed for this preview. Obstacle completeness is unconfirmed.", "section");
                else
                    Label(panel, "Coverage not assessed for this snapshot.");
                if (!string.IsNullOrEmpty(map.buildingCoverage)) Label(panel, map.buildingCoverage);
                if (!string.IsNullOrEmpty(map.elevationCoverage))
                {
                    Label(panel, $"Skipped building records {map.skippedBuildings} · excluded by radius {map.outsideBuildings} · unresolved coverage boxes {map.unresolvedBuildingBoxes}");
                    Label(panel, map.elevationCoverage);
                }
                if (!string.IsNullOrEmpty(map.importSettings)) Label(panel, map.importSettings);
                if (!string.IsNullOrEmpty(map.mapReference)) Label(panel, map.mapReference);
            }
            SourceInfo(panel, "Building footprints", map.footprints, review ? csv : null);
            SourceInfo(panel, "Ground elevation", map.elevation, review ? asc : null);
        }

        static void SourceInfo(VisualElement panel, string title, LayerSource source, string file)
        {
            Label(panel, title, "section");
            if (file != null) Label(panel, file);
            Label(panel, $"{source.name} · {source.fileName}");
            if (!string.IsNullOrEmpty(source.url)) Label(panel, source.url);
            Label(panel, $"Source date {source.referenceDate} · Retrieved {source.retrieved ?? "—"} · Saved {source.imported ?? "—"}");
            if (!string.IsNullOrEmpty(source.attribution)) Label(panel, source.attribution);
        }
    }
}
