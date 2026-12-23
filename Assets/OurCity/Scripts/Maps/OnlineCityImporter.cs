using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace OurCity.Maps
{
    internal static class OnlineCityImporter
    {
        internal const string GeoAttribution = "Powered by Geoapify · © OpenMapTiles · © OpenStreetMap contributors";
        const int TerrainZoom = 14, GridSpacing = 10;
        const string TerrainEndpoint = "https://elevation-tiles-prod.s3.amazonaws.com/terrarium";

        [Serializable]
        internal sealed class Address
        {
            public string formatted, country_code, result_type, postcode;
            public double lon, lat;
        }

        [Serializable]
        sealed class SearchResponse { public Address[] results; }

        public static async Task<Address[]> Search(string query, MapProviderSettings settings, CancellationToken token)
        {
            settings.RequireGeoapify();
            string url = "https://api.geoapify.com/v1/geocode/search?format=json&lang=ko&limit=8&filter=countrycode%3Akr&text=" +
                OnlineMapRequests.Escape(query) + "&apiKey=" + OnlineMapRequests.Escape(settings.Geoapify);
            byte[] bytes = await OnlineMapRequests.Get(url, "Geoapify address search", 1024 * 1024, token);
            SearchResponse response;
            try { response = JsonUtility.FromJson<SearchResponse>(Encoding.UTF8.GetString(bytes)); }
            catch (ArgumentException) { response = null; }
            if (response?.results == null)
                throw new InvalidDataException("Geoapify returned an unexpected address response. Check the key and quota.");
            return response.results.Where(address => address != null && address.country_code == "kr" &&
                !string.IsNullOrWhiteSpace(address.formatted) && KoreaProjection.InRegion(address.lon, address.lat)).ToArray();
        }

        public static async Task<CityModel> Generate(MapRecord map, MapProviderSettings settings, MapAttempt progress,
            CancellationToken token)
        {
            map.footprints = new LayerSource
            {
                name = "MOLIT / VWorld GIS Integrated Building Information",
                fileName = OnlineBuildings.FeatureType + " · data.go.kr 15123970",
                url = "https://www.data.go.kr/data/15123970/openapi.do",
                attribution = "국토교통부 GIS건물통합정보 · VWorld · 공공누리 제1유형"
            };
            map.elevation = new LayerSource
            {
                name = "Mapzen Terrain Tiles on AWS", fileName = "Terrarium z14",
                url = "https://registry.opendata.aws/terrain-tiles/",
                attribution = "Mapzen / Tilezen Terrain Tiles · SRTM, GMTED2010 and other regional sources"
            };
            map.Validate();
            var model = new CityModel();
            ElevationGrid grid;
            using (var terrainBudget = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                terrainBudget.CancelAfter(TimeSpan.FromMinutes(2));
                try
                {
                    grid = await DownloadTerrain(map, progress, terrainBudget.Token);
                    progress.Stage("terrain_mesh", "Generating terrain relief…");
                    await Task.Run(() =>
                    {
                        grid.RequireCoverage(map);
                        grid.Mesh(map, model.terrain, terrainBudget.Token);
                    }, terrainBudget.Token);
                    terrainBudget.Token.ThrowIfCancellationRequested();
                }
                catch (InvalidDataException ex)
                {
                    token.ThrowIfCancellationRequested();
                    throw new InvalidDataException($"Failed · terrain unavailable. {ex.Message} Generate Preview to retry.");
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested)
                {
                    throw new InvalidDataException("Failed · terrain download timed out. Generate Preview to retry.");
                }
            }
            map.elevation.retrieved = DateTimeOffset.UtcNow.ToString("o");
            progress.Stage("wfs_request", "Checking VWorld building coverage…");
            OnlineBuildings.Result features;
            try
            {
                settings.RequireBuildings();
                features = await Task.Run(() => OnlineBuildings.Fetch(map, settings, token, progress), token);
            }
            catch (InvalidDataException ex)
            {
                token.ThrowIfCancellationRequested();
                features = new OnlineBuildings.Result { UnresolvedBoxes = 1 };
                features.Issues.Add(ex.Message);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                token.ThrowIfCancellationRequested();
                Debug.LogWarning($"[CityMaps WFS] building processing failed ({ex.GetType().Name}).");
                features = new OnlineBuildings.Result { UnresolvedBoxes = 1 };
                features.Issues.Add("VWorld building processing failed. Terrain is available for inspection.");
            }
            if (features.ReceivedCollection) map.footprints.retrieved = DateTimeOffset.UtcNow.ToString("o");
            progress.WfsResult(features.UnresolvedBoxes, features.Skipped);
            progress.Stage("extrusion", "Generating building meshes…", capacity: features.Features.Count);
            await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                map.skippedBuildings = features.Skipped;
                int completed = 0;
                foreach (var building in features.Features.Values)
                {
                    token.ThrowIfCancellationRequested();
                    try { Footprints.Add(building.wkt, building.height > 0 ? building.height : 10, building.height == 0, map, grid, model); }
                    catch (InvalidDataException) { map.skippedBuildings++; }
                    progress.Count(++completed);
                }
                if (map.skippedBuildings > features.Skipped)
                    features.Issues.Add("Some returned footprints could not produce valid building meshes.");
            }, token);
            token.ThrowIfCancellationRequested();
            map.unresolvedBuildingBoxes = features.UnresolvedBoxes;
            map.coverage = features.Issues.Count == 0 ? MapCoverage.Verified : MapCoverage.Partial;
            map.buildingCoverage = map.coverage == MapCoverage.Verified
                ? "Returned WFS counts and building geometry passed the coverage checks."
                : string.Join(" ", features.Issues);
            map.elevationCoverage = "Full selected circle with interpolation margin. Samples are spaced 10 m apart. Source resolution and accuracy vary by region.";
            map.importSettings = "EPSG:5179 easting/northing; WFS GML2 EPSG:4326; Terrarium z14 → bilinear 10 m grid; whole footprints inside the radius; 10 m estimated height.";
            map.mapReference = GeoAttribution + " · 2D reference only";
            progress.MapResult(map);
            return model;
        }

        static async Task<ElevationGrid> DownloadTerrain(MapRecord map, MapAttempt progress, CancellationToken token)
        {
            int cells = map.radius / GridSpacing;
            int size = (cells + 1) * 2 + 1;
            double west = map.east - (cells + 1) * GridSpacing, south = map.north - (cells + 1) * GridSpacing;
            progress.Stage("terrain_coordinates", "Locating elevation tiles…");
            // Project the sample grid into Web Mercator pixel-center coordinates (north to south).
            var locations = await Task.Run(() =>
            {
                var pixels = new (double x, double y)[size * size];
                for (int row = 0; row < size; row++)
                {
                    token.ThrowIfCancellationRequested();
                    for (int col = 0; col < size; col++)
                    {
                        var geo = KoreaProjection.Geographic(west + col * GridSpacing, south + row * GridSpacing);
                        var px = KoreaProjection.Pixels(geo.lon, geo.lat, TerrainZoom);
                        pixels[row * size + col] = (px.x - 0.5, px.y - 0.5);
                    }
                }
                return pixels;
            }, token);
            int x0 = (int)Math.Floor(locations.Min(p => p.x)) / 256, x1 = ((int)Math.Floor(locations.Max(p => p.x)) + 1) / 256;
            int y0 = (int)Math.Floor(locations.Min(p => p.y)) / 256, y1 = ((int)Math.Floor(locations.Max(p => p.y)) + 1) / 256;
            var tiles = new Dictionary<(int x, int y), Color32[]>();
            int total = (x1 - x0 + 1) * (y1 - y0 + 1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    progress.Stage("terrain_request", "Fetching elevation tiles…", tiles.Count, total);
                    byte[] bytes = await OnlineMapRequests.Get($"{TerrainEndpoint}/{TerrainZoom}/{x}/{y}.png",
                        "Mapzen elevation tiles (coverage)", 1024 * 1024, token, progress.Http,
                        observeAttempt: retry => progress.Request(true, retry));
                    token.ThrowIfCancellationRequested();
                    progress.Stage("terrain_decode", "Decoding elevation tiles…", tiles.Count, total);
                    // Linear texture, byte reads and no color-space conversions.
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                    try
                    {
                        if (!ImageConversion.LoadImage(texture, bytes) || texture.width != 256 || texture.height != 256)
                            throw new InvalidDataException("Mapzen returned a missing or invalid 256-pixel elevation tile.");
                        tiles.Add((x, y), texture.GetPixels32());
                        progress.Count(tiles.Count);
                    }
                    finally { UnityEngine.Object.Destroy(texture); }
                }
            progress.Stage("terrain_sample", "Sampling elevation grid…");
            return await Task.Run(() =>
            {
                float Read(int x, int y)
                {
                    // Unity arrays start at the bottom of the PNG, whereas slippy-map pixels start at the top.
                    var p = tiles[(x / 256, y / 256)][(255 - y % 256) * 256 + x % 256];
                    if (p.a != 255) throw new InvalidDataException("Mapzen tile contains missing elevation coverage.");
                    return p.r * 256 + p.g + p.b / 256f - 32768;
                }
                var samples = new float[locations.Length];
                for (int i = 0; i < locations.Length; i++)
                {
                    if (i % size == 0) token.ThrowIfCancellationRequested();
                    var (x, y) = locations[i];
                    int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
                    double u = x - ix, v = y - iy;
                    double a = Read(ix, iy) * (1 - u) + Read(ix + 1, iy) * u;
                    double b = Read(ix, iy + 1) * (1 - u) + Read(ix + 1, iy + 1) * u;
                    samples[i] = (float)(a * (1 - v) + b * v);
                }
                return ElevationGrid.FromSamples(west, south, GridSpacing, size, samples);
            }, token);
        }
    }
}
