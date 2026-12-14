using System;

namespace OurCity.Maps
{
    internal static class KoreaProjection
    {
        const double Radians = Math.PI / 180, Scale = 0.9996, Axis = 6378137;
        const double Flattening = 1 / 298.257222101;
        const double E2 = Flattening * (2 - Flattening), E4 = E2 * E2, E6 = E4 * E2;

        // KGD2002 uses the GRS80 ellipsoid and EPSG's zero-shift WGS84 transform.
        public static (double east, double north) Project(double lon, double lat)
        {
            double phi = lat * Radians, sin = Math.Sin(phi), cos = Math.Cos(phi), tan = Math.Tan(phi);
            double a = (lon - 127.5) * Radians * cos, t = tan * tan, c = E2 / (1 - E2) * cos * cos;
            double n = Axis / Math.Sqrt(1 - E2 * sin * sin);
            double a2 = a * a, a3 = a2 * a, a4 = a2 * a2, a5 = a4 * a, a6 = a4 * a2;
            return (1000000 + Scale * n * (a + (1 - t + c) * a3 / 6 +
                    (5 - 18 * t + t * t + 72 * c - 58 * E2 / (1 - E2)) * a5 / 120),
                2000000 + Scale * (Arc(phi) - Arc(38 * Radians) + n * tan * (a2 / 2 +
                    (5 - t + 9 * c + 4 * c * c) * a4 / 24 +
                    (61 - 58 * t + t * t + 600 * c - 330 * E2 / (1 - E2)) * a6 / 720)));
        }

        static double Arc(double p) => Axis * ((1 - E2 / 4 - 3 * E4 / 64 - 5 * E6 / 256) * p
            - (3 * E2 / 8 + 3 * E4 / 32 + 45 * E6 / 1024) * Math.Sin(2 * p)
            + (15 * E4 / 256 + 45 * E6 / 1024) * Math.Sin(4 * p) - 35 * E6 / 3072 * Math.Sin(6 * p));

        public static (double lon, double lat) Geographic(double east, double north)
        {
            double lat = 38 + (north - 2000000) / 111000;
            double lon = 127.5 + (east - 1000000) / (111000 * Math.Cos(lat * Radians));
            const double step = 0.00001;
            for (int i = 0; i < 5; i++)
            {
                var p = Project(lon, lat);
                double x = east - p.east, y = north - p.north;
                if (Math.Abs(x) + Math.Abs(y) < 0.0001) break;
                var q = Project(lon + step, lat);
                var r = Project(lon, lat + step);
                double a = q.east - p.east, b = r.east - p.east;
                double c = q.north - p.north, d = r.north - p.north;
                double det = a * d - b * c;
                lon += step * (x * d - y * b) / det;
                lat += step * (y * a - x * c) / det;
            }
            return (lon, lat);
        }

        public static bool InRegion(double lon, double lat) => lon >= 124 && lon <= 133 && lat >= 32 && lat <= 39;

        public static (double x, double y) Pixels(double lon, double lat, int zoom)
        {
            double side = 256 * (1 << zoom), sin = Math.Sin(lat * Radians);
            return ((lon + 180) / 360 * side, (0.5 - Math.Log((1 + sin) / (1 - sin)) / (4 * Math.PI)) * side);
        }

        public static (double lon, double lat) Unpixel(double x, double y, int zoom)
        {
            double side = 256 * (1 << zoom);
            return (x / side * 360 - 180, Math.Atan(Math.Sinh(Math.PI * (1 - 2 * y / side))) / Radians);
        }
    }
}
