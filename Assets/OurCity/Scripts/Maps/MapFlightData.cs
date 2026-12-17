using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using UnityEngine;

namespace OurCity.Maps
{
    internal enum FlightPointColor { Mint, Blue, Gold, Pink, Violet }

    [Serializable]
    internal sealed class MapFlightPoint
    {
        public string id;
        public string name;
        public float x, z;
        public int altitude;
        public bool enabled = true;
        public string purposeLabel = "";
        public FlightPointColor color;
        // JsonUtility serializes null inline objects as empty objects. A list preserves absence.
        public List<MapFlightGroup> groups = new List<MapFlightGroup>();
        public MapFlightGroup Group => groups.Count == 0 ? null : groups[0];

        [NonSerialized] public string nameInput, clearance;
        [NonSerialized] public Vector3 Position;
        [NonSerialized] public bool HasGround, Blocked;
        public bool Active => enabled && !Blocked;
        public string Status => Blocked ? "Blocked" : enabled ? "Active" : "Disabled";
    }

    [Serializable]
    internal sealed class MapFlightGroup
    {
        public string name;
        public int count = 1;
        public List<string> routeIds = new List<string>();
        [NonSerialized] public string routeInput, countInput;
    }

    [Serializable]
    internal sealed class MapFlightData
    {
        public const int CurrentVersion = 2;
        static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
        public int version = CurrentVersion;
        public List<MapFlightPoint> points = new List<MapFlightPoint>();

        [DataContract]
        sealed class LegacyData
        {
            [DataMember] public LegacyPoint[] points;
        }

        [DataContract]
        sealed class LegacyPoint
        {
            [DataMember] public int? purpose;
        }

        public static MapFlightData Read(string json)
        {
            var data = JsonUtility.FromJson<MapFlightData>(json);
            if (data?.points == null || (data.version != 1 && data.version != CurrentVersion))
                throw new InvalidDataException("Unsupported flight configuration.");
            if (data.version == CurrentVersion) return data;

            using var bytes = new MemoryStream(Encoding.UTF8.GetBytes(json));
            var legacy = (LegacyData)new DataContractJsonSerializer(typeof(LegacyData)).ReadObject(bytes);
            if (legacy?.points?.Length != data.points.Count)
                throw new InvalidDataException("Invalid legacy flight configuration.");
            for (int i = 0; i < data.points.Count; i++)
            {
                if (data.points[i] == null) continue;
                data.points[i].purposeLabel = legacy.points[i]?.purpose switch
                {
                    0 => "Waypoint",
                    1 => "Sender",
                    2 => "Receiver",
                    3 => "Company/depot",
                    _ => ""
                };
            }
            data.version = CurrentVersion;
            return data;
        }

        public void Restore()
        {
            var ids = new Dictionary<string, MapFlightPoint>(StringComparer.Ordinal);
            var names = new HashSet<string>(Names);
            foreach (var point in points)
            {
                if (point == null || !Guid.TryParseExact(point.id, "N", out _) ||
                    point.name == null || point.name != point.name.Trim() || PointNameError(point.name) != null ||
                    !float.IsFinite(point.x) || !float.IsFinite(point.z) || point.altitude < 0 ||
                    !Enum.IsDefined(typeof(FlightPointColor), point.color) ||
                    point.groups == null || point.groups.Count > 1 || !ids.TryAdd(point.id, point) ||
                    !names.Add(point.name))
                    throw new InvalidDataException("The saved flight configuration contains an invalid point.");
                point.nameInput = point.name;
                point.purposeLabel ??= "";
            }
            foreach (var point in points.Where(p => p.groups.Count != 0))
            {
                var group = point.Group;
                if (group == null || group.routeIds == null ||
                    group.routeIds.Any(id => id == null || !ids.ContainsKey(id)))
                    throw new InvalidDataException($"Invalid saved group at '{point.name}'.");
                group.routeInput = string.Join(", ", group.routeIds.Select(id => ids[id].name));
                group.countInput = group.count.ToString(CultureInfo.InvariantCulture);
            }
        }

        public MapFlightPoint Add(Vector3 ground)
        {
            int number = points.Count + 1;
            while (points.Any(p => Names.Equals(p.name, $"Point {number}"))) number++;
            string name = $"Point {number}";
            var point = new MapFlightPoint
            {
                id = Guid.NewGuid().ToString("N"), name = name, nameInput = name,
                x = ground.x, z = ground.z
            };
            points.Add(point);
            return point;
        }

        static string PointNameError(string name)
        {
            if (name.Length == 0) return "Enter a point name.";
            return name.Contains(',') ? "A point name cannot contain a comma." : null;
        }

        public string NameError(MapFlightPoint point)
        {
            string proposed = point.nameInput.Trim();
            return PointNameError(proposed) ?? (points.Any(p => p != point && Names.Equals(p.name, proposed))
                ? $"A point named '{proposed}' already exists." : null);
        }

        public void Rename(MapFlightPoint point)
        {
            string error = NameError(point);
            if (error != null) throw new InvalidDataException(error);
            string proposed = point.nameInput.Trim();
            foreach (var owner in points)
            {
                var group = owner.Group;
                if (group == null) continue;
                group.routeInput = string.Join(",", group.routeInput.Split(',').Select(name =>
                    Names.Equals(name.Trim(), point.name) ? name.Replace(name.Trim(), proposed) : name));
            }
            point.name = point.nameInput = proposed;
        }

        public static bool Integer(string text, int min, out int value) =>
            int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= min;

        public string RouteError(MapFlightPoint owner, out List<MapFlightPoint> route)
        {
            route = new List<MapFlightPoint>();
            foreach (string entry in owner.Group.routeInput.Split(','))
            {
                string name = entry.Trim();
                if (name.Length == 0) return "Route contains an empty point name.";
                var point = points.Find(p => Names.Equals(p.name, name));
                if (point == null) return $"Point '{name}' does not exist.";
                route.Add(point);
            }
            if (route[0] != owner || route[route.Count - 1] != owner)
                return $"Start and end the route at '{owner.name}'.";
            if (!route.Any(p => p != owner)) return "Include at least one other point in the loop.";
            if (!route.Any(p => !p.Position.Equals(owner.Position))) return "The loop must have nonzero travel distance.";
            return null;
        }

        public List<FlightLoop> Validate(bool starting)
        {
            foreach (var point in points)
            {
                string error = NameError(point);
                if (error != null) throw new InvalidDataException($"{point.name} · Name: {error}");
                if (point.nameInput.Trim() != point.name)
                    throw new InvalidDataException($"Apply the pending name change for '{point.name}'.");
                if (!point.HasGround) throw new InvalidDataException($"Point '{point.name}' is outside valid terrain.");
            }

            var loops = new List<FlightLoop>();
            foreach (var owner in points)
            {
                var group = owner.Group;
                if (group == null) continue;
                string label = string.IsNullOrWhiteSpace(group.name) ? owner.name : group.name.Trim();
                if (string.IsNullOrWhiteSpace(group.name))
                    throw new InvalidDataException($"{owner.name} · Group: enter a group name.");
                if (!Integer(group.countInput, 1, out group.count))
                    throw new InvalidDataException($"{label} · Drone count: enter a positive integer.");
                string error = RouteError(owner, out var route);
                if (error != null) throw new InvalidDataException($"{label} · Route: {error}");
                if (starting)
                {
                    var inactive = route.Find(p => !p.Active);
                    if (inactive != null)
                        throw new InvalidDataException($"Group '{label}' cannot use '{inactive.name}': " +
                            (inactive.Blocked ? inactive.clearance : "point disabled."));
                    loops.Add(new FlightLoop(group.count, route.Select(p => p.Position).ToArray()));
                }
                group.routeIds = route.Select(p => p.id).ToList();
            }
            return loops;
        }
    }
}
