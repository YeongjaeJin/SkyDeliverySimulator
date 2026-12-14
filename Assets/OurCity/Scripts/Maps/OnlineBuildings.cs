using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace OurCity.Maps
{
    internal static class OnlineBuildings
    {
        internal const string Endpoint = "https://api.vworld.kr/ned/wfs/getBldgisSpceWFS";
        internal const string FeatureType = "dt_d010";
        const int Cap = 1000, MaxRequests = 256;
        const string Service = "VWorld GIS Building WFS";
        static readonly XNamespace Gml = "http://www.opengis.net/gml";
        static readonly XNamespace Wfs = "http://www.opengis.net/wfs";

        internal sealed class Result
        {
            public readonly SortedDictionary<string, (string wkt, double height)> Features =
                new SortedDictionary<string, (string, double)>(StringComparer.Ordinal);
            public int Skipped;
        }

        public static async Task<Result> Fetch(MapRecord map, MapProviderSettings settings, CancellationToken token)
        {
            // WFS uses latitude then longitude for EPSG:4326 query bounding boxes.
            // GML 2 coordinates in the documented response are longitude then latitude.
            double margin = map.radius + 25;
            var corners = new[] { (-margin, -margin), (-margin, margin), (margin, margin), (margin, -margin) }
                .Select(p => KoreaProjection.Geographic(map.east + p.Item1, map.north + p.Item2)).ToArray();
            var result = new Result();
            var skipped = new HashSet<string>(StringComparer.Ordinal);
            int requests = 0;
            await FetchBox(corners.Min(p => p.lat), corners.Min(p => p.lon),
                corners.Max(p => p.lat), corners.Max(p => p.lon), 0);
            result.Skipped = skipped.Count;
            if (result.Features.Count == 0 && result.Skipped != 0)
                throw new InvalidDataException("VWorld returned building features, but no geometry matched the documented EPSG:4326 GML2 polygon format.");
            return result;

            async Task<XElement> Request(string query, string type)
            {
                if (++requests > MaxRequests)
                    throw new InvalidDataException("VWorld response cap prevented a complete survey. Try a smaller radius.");
                string url = Endpoint + "?typename=" + FeatureType + "&srsName=EPSG%3A4326&bbox=" +
                    OnlineMapRequests.Escape(query) + "&maxFeatures=1000&resultType=" + type +
                    "&output=" + OnlineMapRequests.Escape("text/xml; subtype=gml/2.1.2") +
                    "&key=" + OnlineMapRequests.Escape(settings.VWorld);
                if (!string.IsNullOrWhiteSpace(settings.Domain)) url += "&domain=" + OnlineMapRequests.Escape(settings.Domain);
                var bytes = await OnlineMapRequests.Get(url, Service, 24 * 1024 * 1024, token).ConfigureAwait(false);
                return Parse(bytes);
            }

            async Task FetchBox(double south, double west, double north, double east, int depth)
            {
                token.ThrowIfCancellationRequested();
                string query = FormattableString.Invariant($"{south:R},{west:R},{north:R},{east:R},EPSG:4326");
                var hits = await Request(query, "hits").ConfigureAwait(false);
                int count = Count(hits, "numberMatched", "numberOfFeatures");
                if (count < 0)
                    throw new InvalidDataException("VWorld did not report a numeric WFS hits count. Building coverage could not be verified.");
                if (count >= Cap)
                {
                    if (depth >= 5)
                        throw new InvalidDataException("VWorld's 1,000-feature response cap was reached. Try a smaller radius.");
                    double lat = (south + north) / 2, lon = (west + east) / 2;
                    await FetchBox(south, west, lat, lon, depth + 1).ConfigureAwait(false);
                    await FetchBox(south, lon, lat, east, depth + 1).ConfigureAwait(false);
                    await FetchBox(lat, west, north, lon, depth + 1).ConfigureAwait(false);
                    await FetchBox(lat, lon, north, east, depth + 1).ConfigureAwait(false);
                    return;
                }
                if (count == 0) return;
                var collection = await Request(query, "results").ConfigureAwait(false);
                var members = collection.Elements(Gml + "featureMember").Concat(collection.Elements(Wfs + "member"))
                    .SelectMany(e => e.Elements()).Concat(collection.Elements(Gml + "featureMembers")
                    .SelectMany(e => e.Elements())).ToArray();
                if (members.Length != count || members.Any(e => e.Name.LocalName != FeatureType))
                    throw new InvalidDataException("VWorld results did not match the expected WFS layer or hits count. Coverage is incomplete.");
                foreach (var member in members)
                {
                    token.ThrowIfCancellationRequested();
                    string id = (string)member.Attribute("fid") ?? (string)member.Attribute(Gml + "id") ?? "";
                    try
                    {
                        string wkt = Geometry(member);
                        var field = member.Elements().FirstOrDefault(e => e.Name.LocalName == "hg");
                        if (!double.TryParse(field?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var height) ||
                            !(height > 0 && height <= 10000)) height = 0;
                        string key = id + "\n" + wkt + "\n" + height.ToString("R", CultureInfo.InvariantCulture);
                        result.Features[key] = (wkt, height);
                    }
                    catch (InvalidDataException)
                    {
                        skipped.Add(id + "\n" + member.ToString(SaveOptions.DisableFormatting));
                    }
                }
            }
        }

        static int Count(XElement root, params string[] names)
        {
            foreach (string name in names)
                if (int.TryParse((string)root.Attribute(name), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int value) && value >= 0) return value;
            return -1;
        }

        static XElement Parse(byte[] bytes)
        {
            XElement root;
            try
            {
                using var reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 32 * 1024 * 1024
                });
                root = XElement.Load(reader);
            }
            catch (XmlException)
            {
                throw new InvalidDataException("VWorld did not return WFS XML. Check entitlement to GIS Building WFS and the registered domain.");
            }
            if (root.Name.LocalName == "FeatureCollection") return root;
            string code = root.Descendants().Select(e => (string)e.Attribute("code") ??
                (string)e.Attribute("exceptionCode")).FirstOrDefault(c => !string.IsNullOrEmpty(c))?.ToUpperInvariant() ?? "";
            if (code.Contains("LIMIT") || code.Contains("QUOTA") || code.Contains("OVER_REQUEST"))
                throw new InvalidDataException("VWorld quota reached. Check your API usage and try again later.");
            if (code.Contains("KEY") || code.Contains("DOMAIN") || code.Contains("AUTH") || code.Contains("ACCESS"))
                throw new InvalidDataException("VWorld rejected the key or domain. Check GIS Building WFS entitlement and the registered domain.");
            throw new InvalidDataException("VWorld did not return a building collection. Verify key, registered domain and GIS Building WFS entitlement.");
        }

        static string Geometry(XElement member)
        {
            var property = member.Elements().FirstOrDefault(e => e.Name.LocalName == "ag_geom");
            var shape = property?.Elements().FirstOrDefault();
            if (shape == null || (shape.Name != Gml + "Polygon" && shape.Name != Gml + "MultiPolygon" &&
                shape.Name != Gml + "MultiSurface"))
                throw new InvalidDataException("Missing VWorld ag_geom polygon.");
            foreach (var attr in shape.DescendantsAndSelf().Attributes("srsName"))
                if (attr.Value != "EPSG:4326" && !attr.Value.EndsWith("epsg.xml#4326", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Unsupported VWorld response CRS or coordinate axis declaration.");
            var polygons = shape.DescendantsAndSelf(Gml + "Polygon").Select(Polygon).ToArray();
            if (polygons.Length == 0) throw new InvalidDataException("Empty VWorld polygon.");
            return shape.Name == Gml + "Polygon" ? "POLYGON" + polygons[0] :
                "MULTIPOLYGON(" + string.Join(",", polygons) + ")";
        }

        static string Polygon(XElement polygon)
        {
            var outer = polygon.Element(Gml + "outerBoundaryIs");
            if (outer == null) throw new InvalidDataException("VWorld polygon is missing its outer ring.");
            var rings = new[] { outer }.Concat(polygon.Elements(Gml + "innerBoundaryIs"));
            return "(" + string.Join(",", rings.Select(Ring)) + ")";
        }

        static string Ring(XElement boundary)
        {
            var coordinates = boundary.Element(Gml + "LinearRing")?.Element(Gml + "coordinates");
            if (coordinates == null || ((string)coordinates.Attribute("decimal") ?? ".") != "." ||
                ((string)coordinates.Attribute("cs") ?? ",") != "," || ((string)coordinates.Attribute("ts") ?? " ") != " ")
                throw new InvalidDataException("Unsupported GML2 coordinate encoding.");
            var vertices = coordinates.Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return "(" + string.Join(",", vertices.Select(vertex =>
            {
                var values = vertex.Split(',');
                if (values.Length < 2) throw new InvalidDataException("Missing VWorld coordinate.");
                double lon = MapNumbers.Parse(values[0], "longitude"), lat = MapNumbers.Parse(values[1], "latitude");
                if (!KoreaProjection.InRegion(lon, lat)) throw new InvalidDataException("Invalid VWorld longitude/latitude order.");
                var p = KoreaProjection.Project(lon, lat);
                return FormattableString.Invariant($"{p.east:R} {p.north:R}");
            })) + ")";
        }
    }
}
