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
            public readonly SortedSet<string> Issues = new SortedSet<string>(StringComparer.Ordinal);
            public int Skipped, UnresolvedBoxes;
            public bool ReceivedCollection;
        }

        const int MaxDepth = 5;
        static readonly XNamespace Wfs2 = "http://www.opengis.net/wfs/2.0";

        readonly struct Box
        {
            public readonly double South, West, North, East;

            public Box(double south, double west, double north, double east)
            {
                South = south;
                West = west;
                North = north;
                East = east;
            }

            public string Query => FormattableString.Invariant($"{South:R},{West:R},{North:R},{East:R},EPSG:4326");

            public Box[] Split()
            {
                double lat = (South + North) / 2, lon = (West + East) / 2;
                return new[]
                {
                    new Box(South, West, lat, lon), new Box(South, lon, lat, East),
                    new Box(lat, West, North, lon), new Box(lat, lon, North, East)
                };
            }
        }

        sealed class Collection
        {
            public readonly List<XElement> Records = new List<XElement>();
            public int? Matched, Features, Returned;
            public bool HasMatched, Damaged, UnknownContent, Continuation;

            public bool Uncertain => Damaged || UnknownContent || Continuation;
            public int? HitsCount => !HasMatched ? Features :
                Features.HasValue && Matched != Features ? null : Matched;
        }

        sealed class QueryFailure : Exception
        {
            public readonly bool StopSurvey;

            public QueryFailure(string message, bool stopSurvey = false) : base(message)
            {
                StopSurvey = stopSurvey;
            }
        }

        public static async Task<Result> Fetch(MapRecord map, MapProviderSettings settings, CancellationToken token,
            MapAttempt progress = null)
        {
            // EPSG:4326 BBOX uses latitude/longitude. GML2 geometries use longitude/latitude.
            double margin = map.radius + 25;
            var corners = new[] { (-margin, -margin), (-margin, margin), (margin, margin), (margin, -margin) }
                .Select(p => KoreaProjection.Geographic(map.east + p.Item1, map.north + p.Item2)).ToArray();
            var result = new Result();
            var rejected = new HashSet<string>(StringComparer.Ordinal);
            int unidentifiedRejected = 0;
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
            budget.CancelAfter(TimeSpan.FromSeconds(90));
            int requests = 0;
            bool useHits = true;
            string stopped = null;

            await FetchBox(new Box(corners.Min(p => p.lat), corners.Min(p => p.lon),
                corners.Max(p => p.lat), corners.Max(p => p.lon)), 0).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            result.Skipped = rejected.Count + unidentifiedRejected;
            if (progress == null) UnityEngine.Debug.Log($"[CityMaps WFS] requests={requests} unique={result.Features.Count} " +
                $"rejected={result.Skipped} unresolvedBoxes={result.UnresolvedBoxes}");
            return result;

            void Unresolved(string issue)
            {
                result.UnresolvedBoxes++;
                result.Issues.Add(issue);
                progress?.WfsResult(result.UnresolvedBoxes, rejected.Count + unidentifiedRejected);
            }

            async Task<Collection> Request(Box box, string type)
            {
                if (requests >= MaxRequests)
                    throw new QueryFailure("VWorld request limit reached before the area was fully checked.", true);
                requests++;
                progress?.Stage("wfs_request", "Fetching VWorld coverage batches…", requests - 1);
                string url = Endpoint + "?typename=" + FeatureType + "&srsName=EPSG%3A4326&bbox=" +
                    OnlineMapRequests.Escape(box.Query) + "&maxFeatures=1000&resultType=" + type +
                    "&output=" + OnlineMapRequests.Escape("text/xml; subtype=gml/2.1.2") +
                    "&key=" + OnlineMapRequests.Escape(settings.VWorld);
                if (!string.IsNullOrWhiteSpace(settings.Domain)) url += "&domain=" + OnlineMapRequests.Escape(settings.Domain);
                int status = 0;
                byte[] interrupted = null;
                int interruptedStatus = 0;
                try
                {
                    var bytes = await OnlineMapRequests.Get(url, Service, 24 * 1024 * 1024, budget.Token,
                        code => { status = code; progress?.Http(code); }, partial =>
                        {
                            if (type != "results" || partial.Length <= (interrupted?.Length ?? 0)) return;
                            interrupted = partial;
                            interruptedStatus = status;
                        }, retry => progress?.Request(false, retry)).ConfigureAwait(false);
                    progress?.Stage("wfs_parse", "Reading VWorld coverage batches…", requests - 1);
                    var collection = Parse(bytes, budget.Token, out string root);
                    return Report(collection, root, status);
                }
                catch (QueryFailure ex)
                {
                    // The parser only creates fixed diagnostic messages. Never print server exception bodies.
                    if (progress == null) UnityEngine.Debug.LogWarning($"[CityMaps WFS] type={type} status={status} {ex.Message}");
                    throw;
                }
                catch (InvalidDataException ex)
                {
                    if (progress == null) UnityEngine.Debug.LogWarning($"[CityMaps WFS] type={type} status={status}");
                    if (interrupted != null && status != 401 && status != 403 && status != 429)
                    {
                        try
                        {
                            // A dropped HTTP stream may have contained complete GML members.
                            progress?.Stage("wfs_parse", "Reading usable VWorld records…", requests - 1);
                            var collection = Parse(interrupted, budget.Token, out string root);
                            collection.Damaged = true;
                            return Report(collection, root, interruptedStatus);
                        }
                        catch (QueryFailure) { } // Keep the sanitized HTTP failure if no collection was usable.
                    }
                    bool stop = status == 0 || status == 401 || status == 403 || status == 429 ||
                        status == 408 || status >= 500;
                    throw new QueryFailure(ex.Message, stop);
                }

                Collection Report(Collection collection, string root, int code)
                {
                    result.ReceivedCollection = true;
                    if (progress != null) { progress.Count(requests); return collection; }
                    static string CountText(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "unavailable";
                    UnityEngine.Debug.Log($"[CityMaps WFS] type={type} status={code} root={root} " +
                        $"numberMatched={CountText(collection.Matched)} numberOfFeatures={CountText(collection.Features)} " +
                        $"numberReturned={CountText(collection.Returned)} records={collection.Records.Count} " +
                        $"damaged={collection.Damaged} continuation={collection.Continuation}");
                    return collection;
                }
            }

            async Task<bool> FetchBox(Box box, int depth)
            {
                token.ThrowIfCancellationRequested();
                if (stopped != null) { Unresolved(stopped); return false; }

                int? expected = null;
                bool hitsCap = false;
                try
                {
                    if (useHits)
                    {
                        var hits = await Request(box, "hits").ConfigureAwait(false);
                        expected = hits.Uncertain ? null : hits.HitsCount;
                        if (expected == 0 && (hits.Records.Count > 0 || hits.Returned > 0)) expected = null;
                        hitsCap = hits.Matched >= Cap || hits.Features >= Cap || hits.Records.Count >= Cap;
                        if (!expected.HasValue) useHits = false;
                        if (expected == 0) return true;
                        if (hitsCap && depth < MaxDepth) return await Subdivide(box, depth).ConfigureAwait(false);
                    }

                    var records = await Request(box, "results").ConfigureAwait(false);
                    int returned = records.Records.Count;
                    bool capped = hitsCap || records.Matched >= Cap || records.Features >= Cap ||
                        records.Returned >= Cap || returned >= Cap;
                    if (capped && depth < MaxDepth)
                    {
                        bool childrenComplete = await Subdivide(box, depth).ConfigureAwait(false);
                        if (!childrenComplete) KeepRecords(records, box);
                        return childrenComplete;
                    }

                    bool accepted = KeepRecords(records, box);
                    int? total = records.Matched ?? expected;
                    if (capped) Unresolved("VWorld's 1,000-feature response cap was reached in an unsplittable box.");
                    else if (records.Damaged || records.Continuation)
                        Unresolved("VWorld returned a truncated or paged feature collection.");
                    else if (records.UnknownContent)
                        Unresolved("Some VWorld feature collection elements were unrecognized.");
                    else if ((expected.HasValue && expected != returned) ||
                        (records.Matched.HasValue && records.Matched != returned) ||
                        (records.Features.HasValue && records.Features != returned) ||
                        (records.Returned.HasValue && records.Returned != returned))
                        Unresolved("VWorld's reported counts did not match the returned records.");
                    else if (!total.HasValue)
                        Unresolved(returned == 0 ? "VWorld returned no records and did not verify that the area was empty."
                            : "VWorld returned below-cap records without a verified total.");
                    else if (!accepted)
                        Unresolved("Some VWorld building records had unsupported geometry or a location outside the query.");
                    else return true;
                }
                catch (QueryFailure ex)
                {
                    if (ex.StopSurvey) stopped = ex.Message;
                    Unresolved(ex.Message);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested && budget.IsCancellationRequested)
                {
                    stopped = "The VWorld coverage check timed out.";
                    Unresolved(stopped);
                }
                return false;
            }

            async Task<bool> Subdivide(Box box, int depth)
            {
                bool complete = true;
                foreach (var child in box.Split())
                    complete &= await FetchBox(child, depth + 1).ConfigureAwait(false);
                return complete;
            }

            bool KeepRecords(Collection records, Box box)
            {
                progress?.Stage("wfs_filter", "Checking projected building footprints…", requests);
                var cornersOfBox = new[]
                {
                    KoreaProjection.Project(box.West, box.South), KoreaProjection.Project(box.West, box.North),
                    KoreaProjection.Project(box.East, box.South), KoreaProjection.Project(box.East, box.North)
                };
                double west = cornersOfBox.Min(p => p.east), east = cornersOfBox.Max(p => p.east);
                double south = cornersOfBox.Min(p => p.north), north = cornersOfBox.Max(p => p.north);
                int invalid = 0;
                foreach (var member in records.Records)
                {
                    token.ThrowIfCancellationRequested();
                    string id = Field(member, "buld_idntfc_no") ?? (string)member?.Attribute("fid") ??
                        (string)member?.Attribute(Gml + "id") ?? "";
                    try
                    {
                        string wkt = Geometry(member, west, south, east, north);
                        if (!double.TryParse(Field(member, "hg"), NumberStyles.Float, CultureInfo.InvariantCulture,
                            out var height) || !(height > 0 && height <= 10000)) height = 0;
                        string key = id + "\n" + wkt;
                        if (!result.Features.TryGetValue(key, out var earlier) || height > earlier.height)
                            result.Features[key] = (wkt, height);
                    }
                    catch (InvalidDataException)
                    {
                        invalid++;
                        if (member == null) { unidentifiedRejected++; continue; }
                        // Retain a digest for deduplication, not the raw response or its contents in logs.
                        using var digest = System.Security.Cryptography.SHA256.Create();
                        byte[] data = System.Text.Encoding.UTF8.GetBytes(member.ToString(SaveOptions.DisableFormatting));
                        rejected.Add(id + ":" + Convert.ToBase64String(digest.ComputeHash(data)));
                    }
                }
                progress?.WfsResult(result.UnresolvedBoxes, rejected.Count + unidentifiedRejected);
                if (progress == null) UnityEngine.Debug.Log($"[CityMaps WFS] records={records.Records.Count} rejected={invalid}");
                return invalid == 0;
            }
        }

        static string Field(XElement record, string name) =>
            record?.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value;

        static int? Count(XmlReader reader, string name) =>
            int.TryParse(reader.GetAttribute(name)?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                && value >= 0 ? value : (int?)null;

        static Collection Parse(byte[] bytes, CancellationToken token, out string root)
        {
            using var reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 32 * 1024 * 1024
            });
            root = "unreadable";
            Collection collection = null;
            try
            {
                if (reader.MoveToContent() != XmlNodeType.Element)
                    throw new QueryFailure("root=unreadable. VWorld did not return WFS XML.");
                if (reader.LocalName != "FeatureCollection")
                {
                    bool exception = reader.LocalName == "ServiceExceptionReport" || reader.LocalName == "ExceptionReport" ||
                        reader.LocalName == "ServiceException" || reader.LocalName == "Exception";
                    if (!exception) throw new QueryFailure("root=unexpected. VWorld did not return a building collection.");
                    root = reader.LocalName;
                    var report = XElement.Load(reader);
                    var codes = report.DescendantsAndSelf()
                        .Select(e => ((string)e.Attribute("code") ?? (string)e.Attribute("exceptionCode") ?? "").ToUpperInvariant())
                        .ToArray();
                    if (codes.Any(c => c == "429" || c.Contains("LIMIT") || c.Contains("QUOTA") || c.Contains("OVER_REQUEST")))
                        throw new QueryFailure($"root={root}. VWorld reported a quota or rate limit.", true);
                    if (codes.Any(c => c == "401" || c == "403" || c.Contains("KEY") || c.Contains("DOMAIN") ||
                        c.Contains("AUTH") || c.Contains("ACCESS")))
                        throw new QueryFailure($"root={root}. VWorld rejected the key or registered domain.", true);
                    throw new QueryFailure($"root={root}. VWorld returned a WFS service exception.", true);
                }

                root = "FeatureCollection";
                collection = new Collection
                {
                    HasMatched = reader.GetAttribute("numberMatched") != null,
                    Matched = Count(reader, "numberMatched"), Features = Count(reader, "numberOfFeatures"),
                    Returned = Count(reader, "numberReturned"), Continuation = !string.IsNullOrWhiteSpace(reader.GetAttribute("next"))
                };
                reader.Read();
                bool plural = false;
                while (!reader.EOF)
                {
                    token.ThrowIfCancellationRequested();
                    if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == 1) plural = false;
                    if (reader.NodeType == XmlNodeType.Element)
                    {
                        var name = XName.Get(reader.LocalName, reader.NamespaceURI);
                        if (reader.Depth == 1 && (name == Gml + "featureMember" || name == Wfs + "member" || name == Wfs2 + "member"))
                        {
                            var wrapper = ReadElement(reader);
                            collection.Records.AddRange(wrapper.Elements().DefaultIfEmpty());
                            reader.Read();
                            continue;
                        }
                        if (reader.Depth == 2 && plural)
                        {
                            collection.Records.Add(ReadElement(reader));
                            reader.Read();
                            continue;
                        }
                        if (reader.Depth == 1)
                        {
                            if (name == Gml + "featureMembers") plural = !reader.IsEmptyElement;
                            else if (name == Wfs2 + "truncatedResponse") collection.Damaged = true;
                            else if (name != Gml + "boundedBy" && name != Wfs2 + "boundedBy")
                                collection.UnknownContent = true;
                        }
                    }
                    reader.Read();
                }
                return collection;
            }
            catch (XmlException)
            {
                if (collection == null) throw new QueryFailure($"root={root}. VWorld returned malformed WFS XML.");
                // Complete records parsed before the broken XML tail are usable.
                collection.Damaged = true;
                return collection;
            }
        }

        static XElement ReadElement(XmlReader reader)
        {
            using var element = reader.ReadSubtree();
            return XElement.Load(element);
        }

        static string Geometry(XElement member, double west, double south, double east, double north)
        {
            if (member?.Name.LocalName != FeatureType)
                throw new InvalidDataException("Unexpected VWorld feature type.");
            var property = member.Elements().FirstOrDefault(e => e.Name.LocalName == "ag_geom");
            var shape = property?.Elements().FirstOrDefault();
            if (shape == null || (shape.Name != Gml + "Polygon" && shape.Name != Gml + "MultiPolygon" &&
                shape.Name != Gml + "MultiSurface"))
                throw new InvalidDataException("Missing VWorld ag_geom polygon.");
            foreach (var attr in shape.DescendantsAndSelf().Attributes("srsName"))
                if (attr.Value != "EPSG:4326" && !attr.Value.EndsWith("epsg.xml#4326", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Unsupported VWorld response CRS or coordinate axis declaration.");
            double minX = double.PositiveInfinity, minZ = double.PositiveInfinity;
            double maxX = double.NegativeInfinity, maxZ = double.NegativeInfinity;
            void Track(double x, double z)
            {
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
            }
            var polygons = shape.DescendantsAndSelf(Gml + "Polygon").Select(p => Polygon(p, Track)).ToArray();
            if (polygons.Length == 0) throw new InvalidDataException("Empty VWorld polygon.");
            // The projection of a geographic rectangle has slightly curved edges.
            const double margin = 2;
            if (maxX < west - margin || minX > east + margin || maxZ < south - margin || minZ > north + margin)
                throw new InvalidDataException("Projected building does not overlap the VWorld query.");
            return shape.Name == Gml + "Polygon" ? "POLYGON" + polygons[0] :
                "MULTIPOLYGON(" + string.Join(",", polygons) + ")";
        }

        static string Polygon(XElement polygon, Action<double, double> track)
        {
            var outer = polygon.Element(Gml + "outerBoundaryIs");
            if (outer == null) throw new InvalidDataException("VWorld polygon is missing its outer ring.");
            var rings = new[] { outer }.Concat(polygon.Elements(Gml + "innerBoundaryIs"));
            return "(" + string.Join(",", rings.Select(r => Ring(r, track))) + ")";
        }

        static string Ring(XElement boundary, Action<double, double> track)
        {
            var coordinates = boundary.Element(Gml + "LinearRing")?.Element(Gml + "coordinates");
            if (coordinates == null || ((string)coordinates.Attribute("decimal") ?? ".") != "." ||
                ((string)coordinates.Attribute("cs") ?? ",") != "," || ((string)coordinates.Attribute("ts") ?? " ") != " ")
                throw new InvalidDataException("Unsupported GML2 coordinate encoding.");
            var vertices = coordinates.Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (vertices.Length < 4) throw new InvalidDataException("Incomplete building ring.");
            return "(" + string.Join(",", vertices.Select(vertex =>
            {
                var values = vertex.Split(',');
                if (values.Length < 2) throw new InvalidDataException("Missing VWorld coordinate.");
                double lon = MapNumbers.Parse(values[0], "longitude"), lat = MapNumbers.Parse(values[1], "latitude");
                if (!KoreaProjection.InRegion(lon, lat)) throw new InvalidDataException("Invalid VWorld longitude/latitude order.");
                var p = KoreaProjection.Project(lon, lat);
                track(p.east, p.north);
                return FormattableString.Invariant($"{p.east:R} {p.north:R}");
            })) + ")";
        }
    }
}
