using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace OurCity.Maps
{
    public enum MapCoverage { Unassessed, Verified, Partial }

    [Serializable]
    public sealed class LayerSource
    {
        public string name = "", url = "", fileName = "", referenceDate = "unknown", imported, attribution = "", retrieved;

        public void Validate(string layer)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(fileName))
                throw new InvalidDataException($"Enter the {layer} source name and dataset or file name.");
            if (url != "" && (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != "http" && uri.Scheme != "https")))
                throw new InvalidDataException($"Enter an HTTP(S) source URL for {layer}, or leave it blank for a local source.");
            if (referenceDate != "unknown") MapRecord.CheckDate(referenceDate, layer + " source date");
        }
    }

    [Serializable]
    public sealed class MapRecord
    {
        public int version = 1;
        public string id, name = "", creationDate = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        public string centerLabel = "", crs = "EPSG:5179", axes = "X east, Y up, Z north; meters";
        public double east, north, elevationReference;
        public int radius = 500, buildings, unknownHeights;
        public int skippedBuildings, outsideBuildings;
        public MapCoverage coverage;
        public int unresolvedBuildingBoxes;
        public string buildingCoverage;
        public float terrainMin, terrainMax;
        public string importSettings, elevationCoverage, mapReference;
        public LayerSource footprints = new LayerSource(), elevation = new LayerSource();

        internal static void CheckDate(string value, string label)
        {
            if (!DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out _)) throw new InvalidDataException($"Use YYYY-MM-DD for {label}.");
        }

        public static string CheckName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new InvalidDataException("Enter a map name.");
            return value.Trim();
        }

        public void Validate()
        {
            name = CheckName(name);
            CheckDate(creationDate, "creation date");
            if (!MapNumbers.Coordinate(east) || !MapNumbers.Coordinate(north))
                throw new InvalidDataException("Enter finite EPSG:5179 center coordinates in meters.");
            if (radius != 500 && radius != 1000 && radius != 2000)
                throw new InvalidDataException("Choose a radius of 500, 1000 or 2000 m.");
            footprints.Validate("building");
            elevation.Validate("elevation");
        }

        internal void MeasureTerrain(MapSurface terrain)
        {
            if (terrain.vertices.Count == 0)
                throw new InvalidDataException("The map has no terrain vertices.");
            terrainMin = float.PositiveInfinity;
            terrainMax = float.NegativeInfinity;
            foreach (var vertex in terrain.vertices)
            {
                if (!float.IsFinite(vertex.y)) throw new InvalidDataException("The terrain contains missing elevation samples.");
                terrainMin = Math.Min(terrainMin, vertex.y);
                terrainMax = Math.Max(terrainMax, vertex.y);
            }
        }
    }

    internal static class MapNumbers
    {
        public static double Parse(string value, string label)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ||
                double.IsNaN(n) || double.IsInfinity(n)) throw new InvalidDataException($"Invalid {label}: '{value}'. Use a number with a decimal point.");
            return n;
        }

        public static bool Coordinate(double n) => Math.Abs(n) <= 100000000;
    }

    public sealed class MapSurface
    {
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<int> triangles = new List<int>();
        public int Point(float x, float y, float z)
        {
            vertices.Add(new Vector3(x, y, z));
            return vertices.Count - 1;
        }
        public void Triangle(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }
    }

    public sealed class CityModel
    {
        public readonly MapSurface terrain = new MapSurface(), buildings = new MapSurface();
        internal readonly List<RoofFootprint> clearance = new List<RoofFootprint>();
        internal bool legacyClearance;
    }
}
