using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OurCity.Maps
{
    internal sealed class RoofFootprint
    {
        readonly Vector2[][] rings;
        readonly Rect extent;
        public readonly float Roof;
        public readonly bool Estimated;

        public RoofFootprint(Vector2[][] rings, float roof, bool estimated)
        {
            this.rings = rings;
            Roof = roof;
            Estimated = estimated;
            Vector2 min = rings[0][0], max = min;
            foreach (var vertex in rings[0])
            {
                min = Vector2.Min(min, vertex);
                max = Vector2.Max(max, vertex);
            }
            extent = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        public bool Contains(Vector2 point)
        {
            if (point.x < extent.xMin || point.x > extent.xMax ||
                point.y < extent.yMin || point.y > extent.yMax) return false;
            if (Classify(rings[0], point) == -1) return false;
            // The courtyard interior is open. Its perimeter belongs to the wall.
            for (int i = 1; i < rings.Length; i++)
                if (Classify(rings[i], point) == 1) return false;
            return true;
        }

        static int Classify(Vector2[] ring, Vector2 point)
        {
            bool inside = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                Vector2 a = ring[j], b = ring[i];
                if (OnEdge(a, b, point)) return 0;
                if ((a.y > point.y) != (b.y > point.y) &&
                    point.x < a.x + ((double)b.x - a.x) * (point.y - a.y) / (b.y - a.y))
                    inside = !inside;
            }
            return inside ? 1 : -1;
        }

        static bool OnEdge(Vector2 a, Vector2 b, Vector2 p) =>
            p.x >= Math.Min(a.x, b.x) && p.x <= Math.Max(a.x, b.x) &&
            p.y >= Math.Min(a.y, b.y) && p.y <= Math.Max(a.y, b.y) &&
            Math.Abs(Cross(a, b, p)) <= 1e-5 * Vector2.Distance(a, b);

        static double Cross(Vector2 a, Vector2 b, Vector2 p) =>
            ((double)b.x - a.x) * ((double)p.y - a.y) - ((double)b.y - a.y) * ((double)p.x - a.x);

        public static bool CoversLegacyRoof(Vector3 a, Vector3 b, Vector3 c, Vector2 p)
        {
            if (a.y != b.y || a.y != c.y) return false;
            var x = new Vector2(a.x, a.z);
            var y = new Vector2(b.x, b.z);
            var z = new Vector2(c.x, c.z);
            return Cross(x, y, z) < 0 &&
                (Cross(x, y, p) <= 0 || OnEdge(x, y, p)) &&
                (Cross(y, z, p) <= 0 || OnEdge(y, z, p)) &&
                (Cross(z, x, p) <= 0 || OnEdge(z, x, p));
        }

        public static void Write(BinaryWriter writer, List<RoofFootprint> footprints)
        {
            writer.Write(footprints.Count);
            foreach (var part in footprints)
            {
                writer.Write(part.Roof);
                writer.Write(part.Estimated);
                writer.Write(part.rings.Length);
                foreach (var ring in part.rings)
                {
                    writer.Write(ring.Length);
                    foreach (var vertex in ring)
                    {
                        writer.Write(vertex.x);
                        writer.Write(vertex.y);
                    }
                }
            }
        }

        public static void Read(BinaryReader reader, List<RoofFootprint> footprints)
        {
            int count = ReadCount(reader, 0, 37);
            for (int i = 0; i < count; i++)
            {
                float roof = reader.ReadSingle();
                bool estimated = reader.ReadBoolean();
                var rings = new Vector2[ReadCount(reader, 1, 28)][];
                for (int j = 0; j < rings.Length; j++)
                {
                    var ring = new Vector2[ReadCount(reader, 3, 8)];
                    for (int k = 0; k < ring.Length; k++)
                    {
                        float x = reader.ReadSingle(), z = reader.ReadSingle();
                        if (!float.IsFinite(x) || !float.IsFinite(z))
                            throw new InvalidDataException("Invalid footprint position.");
                        ring[k] = new Vector2(x, z);
                    }
                    rings[j] = ring;
                }
                footprints.Add(new RoofFootprint(rings, roof, estimated));
            }
        }

        static int ReadCount(BinaryReader reader, int minimum, int stride)
        {
            int count = reader.ReadInt32();
            if (count < minimum || (long)count * stride > reader.BaseStream.Length - reader.BaseStream.Position)
                throw new InvalidDataException("Incomplete building clearance data.");
            return count;
        }
    }
}
