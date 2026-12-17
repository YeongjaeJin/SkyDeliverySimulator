using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace OurCity.Maps
{
    internal sealed class ElevationGrid
    {
        int width, height;
        double west, south, cell, noData;
        float[] samples;
        static string[] Tokens(string s) => s.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

        internal static ElevationGrid FromSamples(double west, double south, double cell, int size, float[] samples) =>
            new ElevationGrid { width = size, height = size, west = west, south = south, cell = cell, samples = samples };

        public static ElevationGrid Read(string path)
        {
            var grid = new ElevationGrid();
            using var reader = File.OpenText(path);
            var header = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            string line;
            string[] row = null;
            while ((line = reader.ReadLine()) != null)
            {
                row = Tokens(line);
                if (row.Length == 0) continue;
                if (!char.IsLetter(row[0][0])) break;
                if (row.Length != 2 || header.ContainsKey(row[0]))
                    throw new InvalidDataException("Malformed or duplicate ASCII Grid header: " + line);
                header.Add(row[0], MapNumbers.Parse(row[1], row[0]));
                row = null;
            }
            double Required(string key) => header.TryGetValue(key, out double v) ? v :
                throw new InvalidDataException("ASCII Grid is missing " + key + ".");
            int Dimension(string key)
            {
                double v = Required(key);
                if (v < 2 || v > int.MaxValue || v != Math.Floor(v))
                    throw new InvalidDataException("Invalid ASCII Grid dimension: " + key);
                return (int)v;
            }
            grid.width = Dimension("ncols");
            grid.height = Dimension("nrows");
            grid.cell = Required("cellsize");
            if (grid.cell <= 0 || (long)grid.width * grid.height > 32000000)
                throw new InvalidDataException("Use a positive square cell size and clip the DEM to at most 32 million cells.");
            bool corner = header.ContainsKey("xllcorner");
            grid.west = Required(corner ? "xllcorner" : "xllcenter") + (corner ? grid.cell / 2 : 0);
            grid.south = Required(corner ? "yllcorner" : "yllcenter") + (corner ? grid.cell / 2 : 0);
            grid.noData = header.TryGetValue("NODATA_value", out double missing) ? missing : -9999;
            grid.samples = new float[grid.width * grid.height];
            for (int y = grid.height - 1; y >= 0; y--)
            {
                if (row == null || row.Length != grid.width)
                    throw new InvalidDataException($"ASCII Grid data row {grid.height-y} must contain {grid.width} cells.");
                for (int x = 0; x < grid.width; x++)
                {
                    double v = MapNumbers.Parse(row[x], "DEM elevation");
                    if (v != grid.noData && Math.Abs(v) > 100000)
                        throw new InvalidDataException("DEM elevations must be in meters.");
                    grid.samples[y * grid.width + x] = v == grid.noData ? float.NaN : (float)v;
                }
                do { line = reader.ReadLine(); } while (line != null && string.IsNullOrWhiteSpace(line));
                row = line == null ? null : Tokens(line);
            }
            if (row != null) throw new InvalidDataException("ASCII Grid has more rows than nrows.");
            return grid;
        }

        public void RequireCoverage(MapRecord m)
        {
            if (m.east-m.radius < west || m.north-m.radius < south ||
                m.east+m.radius > west+(width-1)*cell || m.north+m.radius > south+(height-1)*cell)
                throw new InvalidDataException("DEM coverage is too small. Include the full radius plus a one-cell margin around the center.");
            // Any missing vertex of a bilinear interpolation cell intersecting the disk leaves a gap.
            int left = (int)Math.Floor((m.east-m.radius-west)/cell);
            int bottom = (int)Math.Floor((m.north-m.radius-south)/cell);
            for (int y = bottom; y < height-1 && south+y*cell <= m.north+m.radius; y++)
            for (int x = left; x < width-1 && west+x*cell <= m.east+m.radius; x++)
            {
                double dx = Math.Max(0, Math.Abs(west+(x+0.5)*cell-m.east)-cell/2);
                double dz = Math.Max(0, Math.Abs(south+(y+0.5)*cell-m.north)-cell/2);
                if (dx*dx+dz*dz > (double)m.radius*m.radius) continue;
                int i = y*width+x;
                if (float.IsNaN(samples[i]+samples[i+1]+samples[i+width]+samples[i+width+1]))
                    throw new InvalidDataException("DEM coverage contains NoData inside the selected extent. Fill the gap or choose another center.");
            }
        }

        public double Sample(double e, double n)
        {
            double gx = (e-west)/cell, gy = (n-south)/cell;
            int x = Math.Max(0, Math.Min(width-2, (int)Math.Floor(gx)));
            int y = Math.Max(0, Math.Min(height-2, (int)Math.Floor(gy)));
            double u = Math.Max(0, Math.Min(1, gx-x)), v = Math.Max(0, Math.Min(1, gy-y));
            int i = y*width+x;
            // At exact sample edges the neighboring interpolation cell can be outside the disk.
            double Mix(double a, double b, double t) => t == 0 ? a : t == 1 ? b : a+(b-a)*t;
            return Mix(Mix(samples[i], samples[i+1], u), Mix(samples[i+width], samples[i+width+1], u), v);
        }

        public void Mesh(MapRecord m, MapSurface surface, CancellationToken token = default)
        {
            m.elevationReference = Sample(m.east, m.north);
            // A square-to-disk transform gives a continuous grid and puts all perimeter vertices on the radius.
            int half = Math.Min(256, Math.Max(24, (int)Math.Min(256, Math.Ceiling(m.radius/cell))));
            int steps = 2*half;
            for (int j = 0; j <= steps; j++)
            {
                token.ThrowIfCancellationRequested();
                for (int i = 0; i <= steps; i++)
                {
                    double u = (i-half)/(double)half, v = (j-half)/(double)half;
                    double x = m.radius*u*Math.Sqrt(1-v*v/2), z = m.radius*v*Math.Sqrt(1-u*u/2);
                    double y = Sample(m.east+x,m.north+z) - m.elevationReference;
                    int a = surface.Point((float)x, (float)y, (float)z);
                    if (i == 0 || j == 0) continue;
                    int b = a-steps-1;
                    surface.Triangle(b-1, a-1, a);
                    surface.Triangle(b-1, a, b);
                }
            }
            m.MeasureTerrain(surface);
        }
    }
}
