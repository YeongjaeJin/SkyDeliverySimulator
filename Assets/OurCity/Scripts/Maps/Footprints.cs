using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace OurCity.Maps
{
    internal static class Footprints
    {
        internal readonly struct Point
        {
            public readonly double x, z;
            public Point(double x, double z) { this.x = x; this.z = z; }
        }

        internal readonly struct Edge
        {
            public readonly Point a, b;
            public Edge(Point a, Point b) { this.a = a; this.b = b; }
            public double XAt(double z) => a.x + (b.x-a.x)*((z-a.z)/(b.z-a.z));
        }

        sealed class Polygon
        {
            public readonly List<List<Point>> rings = new List<List<Point>>();
            public IEnumerable<Edge> Edges => rings.SelectMany(EdgesOf);
            public bool Contains(Point p) => Inside(rings[0], p) && !rings.Skip(1).Any(r => Inside(r, p));
        }

        static IEnumerable<Edge> EdgesOf(List<Point> ring)
        {
            for (int i = 0; i < ring.Count; i++) yield return new Edge(ring[i], ring[(i+1)%ring.Count]);
        }

        static double Cross(Point a, Point b, Point p) => (b.x-a.x)*(p.z-a.z)-(b.z-a.z)*(p.x-a.x);
        static bool Inside(List<Point> ring, Point p) =>
            EdgesOf(ring).Count(e => (e.a.z > p.z) != (e.b.z > p.z) && p.x < e.XAt(p.z)) % 2 == 1;

        static bool Intersects(Edge e, Edge f)
        {
            if (Math.Max(e.a.x,e.b.x) < Math.Min(f.a.x,f.b.x) || Math.Max(f.a.x,f.b.x) < Math.Min(e.a.x,e.b.x) ||
                Math.Max(e.a.z,e.b.z) < Math.Min(f.a.z,f.b.z) || Math.Max(f.a.z,f.b.z) < Math.Min(e.a.z,e.b.z)) return false;
            return Math.Sign(Cross(e.a,e.b,f.a))*Math.Sign(Cross(e.a,e.b,f.b)) <= 0 &&
                Math.Sign(Cross(f.a,f.b,e.a))*Math.Sign(Cross(f.a,f.b,e.b)) <= 0;
        }

        static void ValidateRing(List<Point> ring, bool outer)
        {
            if (ring.Count < 4 || !ring[0].Equals(ring[ring.Count-1]))
                throw new InvalidDataException("Each ring needs three distinct vertices and a repeated closing point.");
            ring.RemoveAt(ring.Count-1);
            if (ring.Distinct().Count() != ring.Count) throw new InvalidDataException("Ring repeats a vertex.");
            var edges = EdgesOf(ring).ToArray();
            double area = 0;
            for (int i = 0; i < edges.Length; i++)
            {
                var e = edges[i];
                area += Cross(ring[0],e.a,e.b);
                var c = edges[(i+1)%edges.Length].b;
                if (Cross(e.a,e.b,c) == 0 && (e.b.x-e.a.x)*(c.x-e.b.x)+(e.b.z-e.a.z)*(c.z-e.b.z) < 0)
                    throw new InvalidDataException("Footprint edge doubles back.");
                for (int j = i+2; j < edges.Length; j++)
                    if (!(i == 0 && j == edges.Length-1) && Intersects(e,edges[j]))
                        throw new InvalidDataException("Footprint ring crosses itself.");
            }
            if (Math.Abs(area) < 1e-8) throw new InvalidDataException("Footprint has zero area.");
            if ((area > 0) != outer) ring.Reverse();
        }

        sealed class Wkt
        {
            static readonly Regex Token = new Regex(@"\G\s*(POLYGON|MULTIPOLYGON|[(),]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[Ee][-+]?\d+)?)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            readonly string input;
            readonly MapRecord map;
            int offset;
            string current;
            public Wkt(string input, MapRecord map) { this.input = input.Trim(); this.map = map; Advance(); }
            void Advance()
            {
                if (offset == input.Length) { current = null; return; }
                var match = Token.Match(input, offset);
                if (!match.Success) throw new InvalidDataException("Unsupported WKT near character " + (offset+1));
                offset += match.Length;
                current = match.Groups[1].Value;
            }
            bool Take(string token)
            {
                if (!string.Equals(current,token,StringComparison.OrdinalIgnoreCase)) return false;
                Advance();
                return true;
            }
            void Need(string token) { if (!Take(token)) throw new InvalidDataException("Expected '" + token + "' in 2D WKT."); }
            double Number()
            {
                double n = MapNumbers.Parse(current,"footprint coordinate");
                if (!MapNumbers.Coordinate(n)) throw new InvalidDataException("Coordinate exceeds projected meter range.");
                Advance();
                return n;
            }
            Polygon ReadPolygon()
            {
                var polygon = new Polygon();
                Need("(");
                do
                {
                    Need("(");
                    var ring = new List<Point>();
                    do { ring.Add(new Point(Number()-map.east,Number()-map.north)); } while (Take(","));
                    Need(")");
                    ValidateRing(ring,polygon.rings.Count == 0);
                    if (polygon.rings.Count > 0 && (!Inside(polygon.rings[0],ring[0]) ||
                        polygon.Edges.Any(e => EdgesOf(ring).Any(f => Intersects(e,f))) ||
                        polygon.rings.Skip(1).Any(r => Inside(r,ring[0]) || Inside(ring,r[0]))))
                        throw new InvalidDataException("Courtyards must be disjoint and strictly inside the shell.");
                    polygon.rings.Add(ring);
                } while (Take(","));
                Need(")");
                return polygon;
            }
            public List<Polygon> Read()
            {
                bool multi = Take("MULTIPOLYGON");
                if (multi) Need("("); else Need("POLYGON");
                var parts = new List<Polygon>();
                do
                {
                    var part = ReadPolygon();
                    if (parts.Any(p => p.Contains(part.rings[0][0]) || part.Contains(p.rings[0][0]) ||
                        p.Edges.Any(e => part.Edges.Any(f => Intersects(e,f)))))
                        throw new InvalidDataException("Multipolygon parts must be disjoint.");
                    parts.Add(part);
                } while (multi && Take(","));
                if (multi) Need(")");
                if (current != null) throw new InvalidDataException("Unexpected text following WKT.");
                return parts;
            }
        }

        // Horizontal slabs paired by the even-odd rule cover concavities and courtyards.
        static void Extrude(Polygon polygon, double height, bool estimated, MapRecord m, ElevationGrid grid, CityModel model)
        {
            double Ground(Point p) => grid.Sample(m.east+p.x,m.north+p.z)-m.elevationReference;
            var edges = polygon.Edges.ToArray();
            float roof = (float)(edges.Max(e => Ground(e.a))+height);
            model.clearance.Add(new RoofFootprint(polygon.rings.Select(ring =>
                ring.Select(p => new Vector2((float)p.x, (float)p.z)).ToArray()).ToArray(), roof, estimated));
            var mesh = model.buildings;
            foreach (var e in edges)
            {
                int a = mesh.Point((float)e.a.x,(float)Ground(e.a),(float)e.a.z);
                int b = mesh.Point((float)e.b.x,(float)Ground(e.b),(float)e.b.z);
                int c = mesh.Point((float)e.a.x,roof,(float)e.a.z);
                int d = mesh.Point((float)e.b.x,roof,(float)e.b.z);
                mesh.Triangle(a,c,b);
                mesh.Triangle(b,c,d);
            }
            var levels = edges.Select(e => e.a.z).Distinct().OrderBy(v => v).ToArray();
            for (int i = 1; i < levels.Length; i++)
            {
                double lo = levels[i-1], hi = levels[i], mid = (hi+lo)/2;
                var cuts = edges.Where(e => (e.a.z > mid) != (e.b.z > mid)).OrderBy(e => e.XAt(mid)).ToArray();
                for (int k = 0; k < cuts.Length; k += 2)
                {
                    var left = cuts[k];
                    var right = cuts[k+1];
                    int a = mesh.Point((float)left.XAt(lo),roof,(float)lo);
                    int b = mesh.Point((float)right.XAt(lo),roof,(float)lo);
                    int c = mesh.Point((float)left.XAt(hi),roof,(float)hi);
                    int d = mesh.Point((float)right.XAt(hi),roof,(float)hi);
                    if (left.XAt(lo) < right.XAt(lo)) mesh.Triangle(a,c,b);
                    if (left.XAt(hi) < right.XAt(hi)) mesh.Triangle(b,c,d);
                }
            }
        }

        // QGIS CSV: comma delimiter, doubled quotes, one physical line per building.
        static List<string> Fields(string line)
        {
            var fields = new List<string>();
            int i = 0;
            while (true)
            {
                var value = new StringBuilder();
                if (i < line.Length && line[i] == '"')
                {
                    i++;
                    while (true)
                    {
                        if (i == line.Length) throw new InvalidDataException("Unclosed CSV quote.");
                        char c = line[i++];
                        if (c != '"') { value.Append(c); continue; }
                        if (i == line.Length || line[i] != '"') break;
                        i++;
                        value.Append('"');
                    }
                }
                else
                {
                    while (i < line.Length && line[i] != ',')
                    {
                        if (line[i] == '"') throw new InvalidDataException("Unexpected CSV quote.");
                        value.Append(line[i++]);
                    }
                }
                fields.Add(value.ToString().Trim());
                if (i == line.Length) return fields;
                if (line[i++] != ',') throw new InvalidDataException("Expected a CSV comma.");
            }
        }

        public static void Read(string path, MapRecord map, ElevationGrid grid, CityModel model)
        {
            using var reader = new StreamReader(path, new UTF8Encoding(false,true),false);
            string line = reader.ReadLine();
            if (line == null) throw new InvalidDataException("Building CSV is empty.");
            var header = Fields(line.TrimStart('\uFEFF'));
            int Column(string key)
            {
                var matches = header.FindAll(s => s.Equals(key,StringComparison.OrdinalIgnoreCase));
                if (matches.Count != 1) throw new InvalidDataException("Building CSV needs one " + key + " column.");
                return header.IndexOf(matches[0]);
            }
            int wkt = Column("WKT"), h = Column("height_m");
            int row = 1;
            while ((line = reader.ReadLine()) != null)
            {
                row++;
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    var values = Fields(line);
                    if (values.Count != header.Count) throw new InvalidDataException("Column count differs from header. Quote the WKT.");
                    bool unknown = values[h].Equals("unknown",StringComparison.OrdinalIgnoreCase);
                    double height = unknown ? 10 : MapNumbers.Parse(values[h],"height_m");
                    if (height <= 0 || height > 10000) throw new InvalidDataException("Use a positive height in meters or 'unknown'.");
                    Add(values[wkt], height, unknown, map, grid, model);
                }
                catch (InvalidDataException ex) { throw new InvalidDataException($"Building CSV row {row}: {ex.Message}",ex); }
            }
        }

        internal static void Add(string wkt, double height, bool unknown, MapRecord map, ElevationGrid grid, CityModel model)
        {
            var parts = new Wkt(wkt, map).Read();
            if (parts.SelectMany(p => p.rings[0]).Any(p => p.x*p.x+p.z*p.z > (double)map.radius*map.radius))
            {
                map.outsideBuildings++;
                return;
            }
            foreach (var part in parts) Extrude(part, height, unknown, map, grid, model);
            map.buildings++;
            if (unknown) map.unknownHeights++;
        }
    }
}
