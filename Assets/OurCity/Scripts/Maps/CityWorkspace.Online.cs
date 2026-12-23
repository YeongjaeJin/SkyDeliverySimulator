using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace OurCity.Maps
{
    public sealed partial class CityWorkspace
    {
        Page providerReturn;
        MapProviderSettings providerEdit;
        MapRecord onlineDraft, previewRecord;
        CityModel previewModel;
        VisualElement onlineControls, tileViewport, tileLayer, pinOverlay, candidates;
        TextField onlineName;
        Label pinLabel, tileStatus, onlineProgress;
        Button generateButton, cancelButton;
        CancellationTokenSource onlineWork, tileWork;
        string addressQuery = "";
        double viewLon, viewLat;
        (double lon, double lat)? pin;
        int zoom;
        int mapPointer = -1;
        Vector2 mapPress;
        bool dragged;
        (double x, double y) viewAtPress;
        OnlineCityImporter.Address[] addresses = Array.Empty<OnlineCityImporter.Address>();
        readonly Dictionary<(int z, int x, int y), Texture2D> mapTiles = new Dictionary<(int, int, int), Texture2D>();

        void OpenProviderSettings(Page back)
        {
            providerReturn = back;
            providerEdit = MapProviderSettings.Load();
            CancelOnlineWork();
            ReleaseTiles();
            Navigate(Page.Providers);
        }

        void BuildProviderSettings(VisualElement panel)
        {
            Field(panel, "Geoapify API key", providerEdit.Geoapify, value => providerEdit.Geoapify = value, true);
            Field(panel, "VWorld API key", providerEdit.VWorld, value => providerEdit.VWorld = value, true);
            Field(panel, "VWorld registered domain", providerEdit.Domain, value => providerEdit.Domain = value);
            Label(panel, "Use a Geoapify key for Forward Geocoding and Map Tiles, and a VWorld key entitled to GIS Building WFS. Enter the exact domain registered with that key when required.");
            Button(panel, "Save Settings", () => { providerEdit.Save(); providerEdit = null; Navigate(providerReturn); });
            Button(panel, "Back", () => { providerEdit = null; Navigate(providerReturn); });
        }

        void BeginOnline()
        {
            onlineDraft = new MapRecord { name = "City Map" };
            suggestedName = null;
            pin = null;
            viewLon = 126.978; viewLat = 37.5665; zoom = 12;
            addressQuery = "";
            addresses = Array.Empty<OnlineCityImporter.Address>();
            Navigate(Page.Online);
        }

        void BuildOnline(VisualElement panel)
        {
            onlineControls = new VisualElement();
            panel.Add(onlineControls);
            var addressRow = Row();
            onlineControls.Add(addressRow);
            var address = Field(addressRow, "Korean street address", addressQuery, v => addressQuery = v);
            address.style.flexGrow = 1;
            address.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                evt.StopPropagation();
                if (onlineWork == null) Run(SearchAddress);
            });
            Button(addressRow, "Search Address", SearchAddress);
            Button(addressRow, "Map Providers", () => OpenProviderSettings(Page.Online));
            candidates = new VisualElement();
            onlineControls.Add(candidates);
            DrawCandidates();

            var zoomBar = Row();
            onlineControls.Add(zoomBar);
            Button(zoomBar, "−", () => ChangeZoom(-1));
            Button(zoomBar, "+", () => ChangeZoom(1));
            Label(zoomBar, "Click to place a pin. Drag to move the map.");
            tileViewport = new VisualElement { style = { height = 310, overflow = Overflow.Hidden,
                backgroundColor = new Color(0.07f, 0.12f, 0.16f) } };
            onlineControls.Add(tileViewport);
            tileLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            Fill(tileLayer);
            tileViewport.Add(tileLayer);
            pinOverlay = new VisualElement { pickingMode = PickingMode.Ignore };
            Fill(pinOverlay);
            pinOverlay.generateVisualContent += DrawPin;
            tileViewport.Add(pinOverlay);
            tileViewport.RegisterCallback<GeometryChangedEvent>(_ => ScheduleTiles());
            tileViewport.RegisterCallback<PointerDownEvent>(BeginDrag);
            tileViewport.RegisterCallback<PointerMoveEvent>(DragMap);
            tileViewport.RegisterCallback<PointerUpEvent>(EndDrag);
            tileViewport.RegisterCallback<PointerCaptureOutEvent>(_ => mapPointer = -1);
            tileViewport.RegisterCallback<WheelEvent>(evt => { ChangeZoom(evt.delta.y < 0 ? 1 : -1); evt.StopPropagation(); });
            Label(onlineControls, OnlineCityImporter.GeoAttribution);
            tileStatus = Label(onlineControls, "");
            pinLabel = Label(onlineControls, "");
            onlineName = Field(onlineControls, "Map name", onlineDraft.name, v => onlineDraft.name = v);
            Field(onlineControls, "Map date", onlineDraft.creationDate, v => onlineDraft.creationDate = v);
            RadiusPicker(onlineControls, onlineDraft.radius, v =>
            {
                CancelStaleSelection();
                onlineDraft.radius = v;
                pinOverlay.MarkDirtyRepaint();
            });
            var actions = Row();
            onlineControls.Add(actions);
            Button(actions, "Back", () => { ReleaseTiles(); Navigate(Page.Create); });
            generateButton = Button(actions, "Generate Preview", GenerateOnline);
            onlineProgress = Label(panel, "");
            cancelButton = Button(panel, "Cancel", () =>
            {
                onlineWork?.Cancel();
                onlineProgress.text = "Cancelling…";
                cancelButton.SetEnabled(false);
            });
            SetOnlineBusy(false, "");
            ShowPin();
        }

        void DrawCandidates()
        {
            candidates.Clear();
            foreach (var result in addresses)
                Button(candidates, FormattableString.Invariant($"{result.formatted} · {result.result_type} · {result.lat:F5}, {result.lon:F5}"), () =>
                {
                    viewLon = result.lon; viewLat = result.lat; zoom = 16;
                    SetPin(result.lon, result.lat, result.formatted);
                    ScheduleTiles();
                    candidates.Clear();
                });
        }

        void SetPin(double lon, double lat, string address)
        {
            if (!KoreaProjection.InRegion(lon, lat))
                throw new InvalidDataException("Place the pin in South Korea.");
            CancelStaleSelection();
            pin = (lon, lat);
            onlineDraft.centerLabel = address ?? FormattableString.Invariant($"{lat:F6}, {lon:F6}");
            if (onlineDraft.name == "City Map" || onlineDraft.name == suggestedName || string.IsNullOrWhiteSpace(onlineDraft.name))
            {
                suggestedName = address ?? "Pinned City Map";
                onlineDraft.name = suggestedName;
                onlineName.SetValueWithoutNotify(suggestedName);
            }
            var center = KoreaProjection.Project(lon, lat);
            onlineDraft.east = center.east;
            onlineDraft.north = center.north;
            ShowPin();
        }
        string suggestedName;

        void ShowPin()
        {
            pinLabel.text = pin.HasValue ? onlineDraft.centerLabel : "Select an address result or click the map.";
            generateButton.SetEnabled(pin.HasValue);
            pinOverlay.MarkDirtyRepaint();
        }

        void DrawPin(MeshGenerationContext context)
        {
            if (!pin.HasValue) return;
            var center = KoreaProjection.Pixels(viewLon, viewLat, zoom);
            Vector2 ScreenPoint(double lon, double lat)
            {
                var p = KoreaProjection.Pixels(lon, lat, zoom);
                return new Vector2((float)(p.x - center.x) + pinOverlay.resolvedStyle.width / 2,
                    (float)(p.y - center.y) + pinOverlay.resolvedStyle.height / 2);
            }
            var painter = context.painter2D;
            painter.strokeColor = new Color(0.13f, 0.80f, 0.65f);
            painter.lineWidth = 2.5f;
            painter.BeginPath();
            for (int i = 0; i < 64; i++)
            {
                double angle = i * 2 * Math.PI / 64;
                var geo = KoreaProjection.Geographic(onlineDraft.east + Math.Cos(angle) * onlineDraft.radius,
                    onlineDraft.north + Math.Sin(angle) * onlineDraft.radius);
                var p = ScreenPoint(geo.lon, geo.lat);
                if (i == 0) painter.MoveTo(p); else painter.LineTo(p);
            }
            painter.ClosePath();
            painter.Stroke();
            painter.BeginPath();
            painter.fillColor = new Color(0.97f, 0.38f, 0.24f);
            painter.Arc(ScreenPoint(pin.Value.lon, pin.Value.lat), 6, 0, 360);
            painter.Fill();
        }

        void BeginDrag(PointerDownEvent evt)
        {
            if (evt.button != 0 || mapPointer != -1) return;
            mapPointer = evt.pointerId;
            mapPress = (Vector2)evt.position;
            viewAtPress = KoreaProjection.Pixels(viewLon, viewLat, zoom);
            dragged = false;
            tileViewport.CapturePointer(mapPointer);
            evt.StopPropagation();
        }
        void DragMap(PointerMoveEvent evt)
        {
            if (evt.pointerId != mapPointer) return;
            Vector2 delta = (Vector2)evt.position - mapPress;
            if (!dragged && delta.sqrMagnitude < 16) return;
            dragged = true;
            var geo = KoreaProjection.Unpixel(viewAtPress.x - delta.x, viewAtPress.y - delta.y, zoom);
            viewLon = Math.Max(124, Math.Min(133, geo.lon));
            viewLat = Math.Max(32, Math.Min(39, geo.lat));
            PositionTiles();
            evt.StopPropagation();
        }
        void EndDrag(PointerUpEvent evt)
        {
            if (evt.pointerId != mapPointer) return;
            tileViewport.ReleasePointer(mapPointer);
            mapPointer = -1;
            if (!dragged)
            {
                Vector2 local = tileViewport.WorldToLocal((Vector2)evt.position);
                var center = KoreaProjection.Pixels(viewLon, viewLat, zoom);
                var geo = KoreaProjection.Unpixel(center.x + local.x - tileViewport.resolvedStyle.width / 2,
                    center.y + local.y - tileViewport.resolvedStyle.height / 2, zoom);
                int x = (int)Math.Floor((center.x + local.x - tileViewport.resolvedStyle.width / 2) / 256);
                int y = (int)Math.Floor((center.y + local.y - tileViewport.resolvedStyle.height / 2) / 256);
                if (mapTiles.ContainsKey((zoom, x, y))) Run(() => SetPin(geo.lon, geo.lat, null));
                else SetError("Wait for the map tile to load before placing a pin, or select an address result.");
            }
            else ScheduleTiles();
            evt.StopPropagation();
        }
        void ChangeZoom(int delta)
        {
            zoom = Mathf.Clamp(zoom + delta, 7, 19);
            ScheduleTiles();
        }

        IEnumerable<(int z, int x, int y)> VisibleTiles()
        {
            float w = tileViewport.resolvedStyle.width, h = tileViewport.resolvedStyle.height;
            if (!float.IsFinite(w) || !float.IsFinite(h) || w <= 0 || h <= 0) yield break;
            var center = KoreaProjection.Pixels(viewLon, viewLat, zoom);
            int minX = (int)Math.Floor((center.x - w / 2) / 256);
            int minY = (int)Math.Floor((center.y - h / 2) / 256);
            int maxX = (int)Math.Floor((center.x + w / 2) / 256);
            int maxY = (int)Math.Floor((center.y + h / 2) / 256);
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                    yield return (zoom, x, y);
        }
        void PositionTiles()
        {
            tileLayer.Clear();
            var center = KoreaProjection.Pixels(viewLon, viewLat, zoom);
            foreach (var tile in VisibleTiles())
            {
                if (!mapTiles.TryGetValue(tile, out var texture)) continue;
                tileLayer.Add(new Image
                {
                    image = texture, pickingMode = PickingMode.Ignore,
                    style = { position = Position.Absolute, width = 256, height = 256,
                        left = (float)(tile.x * 256 - center.x) + tileViewport.resolvedStyle.width / 2,
                        top = (float)(tile.y * 256 - center.y) + tileViewport.resolvedStyle.height / 2 }
                });
            }
            pinOverlay.MarkDirtyRepaint();
        }

        async void ScheduleTiles()
        {
            if (page != Page.Online || tileViewport?.panel == null) return;
            tileWork?.Cancel();
            var request = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            tileWork = request;
            try
            {
                PositionTiles();
                var settings = MapProviderSettings.Load();
                settings.RequireGeoapify();
                var visible = VisibleTiles().ToArray();
                if (mapTiles.Count > 40)
                    foreach (var key in mapTiles.Keys.Where(key => !visible.Contains(key)).ToArray())
                    {
                        Destroy(mapTiles[key]);
                        mapTiles.Remove(key);
                    }
                var missing = visible.Where(key => !mapTiles.ContainsKey(key)).ToArray();
                tileStatus.text = missing.Length == 0 ? "" : "Loading map tiles…";
                for (int i = 0; i < missing.Length; i += 4)
                {
                    await Task.WhenAll(missing.Skip(i).Take(4).Select(async key =>
                    {
                        string url = $"https://maps.geoapify.com/v1/tile/osm-bright/{key.z}/{key.x}/{key.y}.png?apiKey=" +
                            OnlineMapRequests.Escape(settings.Geoapify);
                        byte[] bytes = await OnlineMapRequests.Get(url, "Geoapify map tiles", 1024 * 1024, request.Token);
                        request.Token.ThrowIfCancellationRequested();
                        var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (!ImageConversion.LoadImage(image, bytes, true))
                        {
                            Destroy(image);
                            throw new InvalidDataException("Geoapify map tiles did not return a valid image.");
                        }
                        mapTiles.Add(key, image);
                        PositionTiles();
                    }));
                }
                if (tileWork == request) tileStatus.text = "";
            }
            catch (OperationCanceledException)
            {
                if (tileWork == request) tileStatus.text = "Map tiles timed out. Pan or zoom to retry.";
            }
            catch (InvalidDataException ex)
            {
                if (tileWork == request)
                    tileStatus.text = ex.Message;
            }
            catch (Exception)
            {
                if (tileWork == request)
                    tileStatus.text = "Unable to load map tiles. Check the Geoapify key or try again.";
            }
            finally
            {
                if (tileWork == request) tileWork = null;
                request.Dispose();
            }
        }

        void SetOnlineBusy(bool busy, string status)
        {
            onlineControls.SetEnabled(!busy);
            onlineProgress.text = status;
            cancelButton.SetEnabled(busy);
            cancelButton.style.display = busy ? DisplayStyle.Flex : DisplayStyle.None;
        }

        async void SearchAddress()
        {
            if (onlineWork != null) return;
            string query = addressQuery.Trim();
            if (query.Length == 0) { SetError("Enter a Korean road-name address."); return; }
            await WithOnlineWork("Searching addresses…", async token =>
            {
                var matches = await OnlineCityImporter.Search(query, MapProviderSettings.Load(), token);
                token.ThrowIfCancellationRequested();
                addresses = matches;
                DrawCandidates();
                if (addresses.Length == 0) SetError("No Korean addresses matched. Try including the city, street and building number.");
            });
        }

        async void GenerateOnline()
        {
            if (!pin.HasValue || onlineWork != null) return;
            var attempt = new MapAttempt("generate", "Preparing preview…");
            attempt.Stage("start_frame", "Preparing preview…");
            await WithOnlineWork("Preparing preview…", async token =>
            {
                ShowAttempt(attempt, "Generating preview…", () =>
                {
                    attempt.NoteFailure();
                    attempt.Stage("cancel_wait", "Cancelling…");
                    onlineWork?.Cancel();
                });
                await ShowBeforeWork();
                token.ThrowIfCancellationRequested();
                var record = JsonUtility.FromJson<MapRecord>(JsonUtility.ToJson(onlineDraft));
                var model = await OnlineCityImporter.Generate(record, MapProviderSettings.Load(), attempt, token);
                attempt.Stage("preview_mesh_frame", "Preparing preview geometry…");
                await ShowBeforeWork();
                token.ThrowIfCancellationRequested();
                previewRecord = record;
                previewModel = model;
                try { ShowGeometry(model, record, attempt); }
                catch
                {
                    navigation.enabled = false;
                    DisposeModel();
                    previewModel = null;
                    previewRecord = null;
                    throw;
                }
                attempt.Stage("preview_ready", "Opening preview…");
                ReleaseTiles();
                Navigate(Page.OnlinePreview);
                await Awaitable.EndOfFrameAsync(destroyCancellationToken);
                attempt.Finish(record.coverage == MapCoverage.Partial ? "partial" : "verified");
            }, attempt);
        }

        async Task WithOnlineWork(string status, Func<CancellationToken, Task> operation, MapAttempt attempt = null)
        {
            using var request = new CancellationTokenSource();
            onlineWork = request;
            SetOnlineBusy(true, attempt == null ? status : "");
            if (attempt != null) cancelButton.style.display = DisplayStyle.None;
            try { await operation(request.Token); }
            catch (OperationCanceledException ex)
            {
                attempt?.Finish("cancelled", ex);
                if (onlineWork == request) SetError("Request cancelled. Generate Preview or search again.");
            }
            catch (InvalidDataException ex)
            {
                attempt?.Finish("failed", ex);
                if (onlineWork == request) SetError(ex.Message);
            }
            catch (Exception ex)
            {
                attempt?.Finish("failed", ex);
                if (onlineWork == request) SetError("Online map processing failed. Retry or use Import Local Files.");
            }
            finally
            {
                if (onlineWork == request)
                {
                    onlineWork = null;
                    if (page == Page.Online)
                    {
                        if (attempt != null) CloseModal();
                        SetOnlineBusy(false, "");
                    }
                }
            }
        }

        void BuildOnlinePreview()
        {
            world = new VisualElement();
            Fill(world);
            root.Add(world);
            var panel = Overlay(390, 12, right: 12, bottom: 12, scroll: true);
            Label(panel, "3D Map Preview", "title");
            errorLabel = Label(root, "", "error");
            errorLabel.AddToClassList("surface");
            errorLabel.style.position = Position.Absolute;
            errorLabel.style.left = 12;
            errorLabel.style.bottom = 12;
            errorLabel.style.maxWidth = Length.Percent(46);
            SetError(error);
            Field(panel, "Map name", previewRecord.name, v => previewRecord.name = onlineDraft.name = v);
            Field(panel, "Map date", previewRecord.creationDate, v => previewRecord.creationDate = onlineDraft.creationDate = v);
            Metadata(panel, previewRecord);
            Label(panel, "After saving, only the map name can be edited. To change the pin or radius, go back and regenerate.");
            Button(panel, "Edit Pin or Radius", () =>
            {
                navigation.enabled = false;
                DisposeModel();
                previewModel = null;
                previewRecord = null;
                Navigate(Page.Online);
            });
            Button(panel, "Save Map", () =>
            {
                if (savingMap || modal?.panel != null) return;
                if (previewRecord.coverage == MapCoverage.Partial) ConfirmPartialSave(panel);
                else SaveOnline(panel, new MapAttempt("save", "Saving map…"));
            });
        }

        async void SaveOnline(VisualElement panel, MapAttempt attempt)
        {
            if (savingMap) return;
            savingMap = true;
            panel.SetEnabled(false);
            MapRecord saved = null;
            try
            {
                attempt.MapResult(previewRecord);
                attempt.Stage("save_frame", "Preparing map files…");
                ShowAttempt(attempt, "Saving map…");
                await ShowBeforeWork();
                var record = JsonUtility.FromJson<MapRecord>(JsonUtility.ToJson(previewRecord));
                var model = previewModel;
                saved = await Task.Run(() => store.SaveSnapshot(record, model, attempt));
                if (this == null) { attempt.Finish("saved_window_closed"); return; }

                attempt.Stage("library_read", "Refreshing saved maps…");
                var errors = new List<string>();
                List<MapRecord> library;
                try { library = await Task.Run(() => store.List(errors)); }
                catch (Exception)
                {
                    if (this == null) { attempt.Finish("saved_window_closed"); return; }
                    library = new List<MapRecord>(maps);
                    errors.Add("The map was saved. The saved maps list could not be fully refreshed.");
                }
                if (this == null) { attempt.Finish("saved_window_closed"); return; }
                if (!library.Any(map => map.id == saved.id))
                {
                    library.Add(saved);
                    library.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.CurrentCulture));
                }

                attempt.Stage("library_ready", "Opening saved maps…");
                previewModel = null;
                previewRecord = null;
                PresentLibrary(library, errors);
                await Awaitable.EndOfFrameAsync(destroyCancellationToken);
                attempt.Finish(errors.Count == 0 ? "saved" : "saved_library_warning");
            }
            catch (Exception ex)
            {
                attempt.Finish(saved != null ? "saved_library_warning" : "failed", ex);
                if (this != null)
                {
                    if (saved != null)
                        PresentLibrary(new List<MapRecord> { saved }, new List<string> { "The map was saved. Reopen Saved Maps to refresh the list." });
                    else
                    {
                        string step = attempt.FailureLabel.TrimEnd('…');
                        SetError(ex is InvalidDataException ? ex.Message : $"Save failed at “{step}”. Retry from this preview.");
                    }
                }
            }
            finally
            {
                savingMap = false;
                if (this != null)
                {
                    CloseModal();
                    panel.SetEnabled(true);
                }
            }
        }

        void CancelOnlineWork()
        {
            onlineWork?.Cancel();
            onlineWork = null;
        }

        void CancelStaleSelection()
        {
            if (onlineWork == null) return;
            CancelOnlineWork();
            CloseModal();
            SetOnlineBusy(false, "");
        }
        void ReleaseTiles()
        {
            tileWork?.Cancel();
            tileWork = null;
            foreach (var texture in mapTiles.Values) Destroy(texture);
            mapTiles.Clear();
        }
        void DisposeOnline() { CancelOnlineWork(); ReleaseTiles(); }
    }
}
