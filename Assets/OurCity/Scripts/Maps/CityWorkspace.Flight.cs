using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OurCity.Maps
{
    public sealed partial class CityWorkspace
    {
        CityModel city;
        Bounds cityBounds;
        MeshCollider terrain;
        MapFlightData flight;
        MapFlightPoint activePoint;
        List<FlightLoop> loops;
        Transform fleet;
        double elapsed;
        bool playing, placing, menuOpen, detailsOpen;
        string search = "";
        bool searchOpen;

        void UpdateFlight()
        {
            if (!playing) return;
            elapsed += Time.deltaTime;
            foreach (var group in loops) group.Advance(elapsed, droneTemplate, fleet);
        }

        void ResetFlight()
        {
            playing = false;
            elapsed = 0;
            loops = null;
            if (fleet != null)
            {
                fleet.gameObject.SetActive(false);
                Destroy(fleet.gameObject);
            }
            fleet = null;
        }

        void ClearFlightView()
        {
            CancelMarkerGesture();
            ResetFlight();
            activePoint = null;
            placing = menuOpen = detailsOpen = searchOpen = false;
            flight = null;
            city = null;
            terrain = null;
            search = "";
            markers.Clear();
            if (navigation != null)
            {
                navigation.ViewLocked = navigation.KeyboardCaptured = false;
            }
        }

        void PlayPause()
        {
            if (loops != null) { playing = !playing; return; }
            if (droneTemplate == null) throw new InvalidOperationException("The scene drone prefab instance is missing.");
            var plan = flight.Validate(true);
            if (plan.Count == 0) throw new InvalidDataException("Define at least one flight group before starting.");
            CancelMarkerGesture();
            StopPlacement();
            fleet = new GameObject("Scheduled drones").transform;
            fleet.SetParent(modelRoot.transform, false);
            try
            {
                foreach (var group in plan) group.Advance(0, droneTemplate, fleet);
                loops = plan;
                playing = true;
            }
            catch
            {
                ResetFlight();
                throw;
            }
        }

        void SaveAndExit()
        {
            flight.Validate(false);
            store.SaveFlight(selected.id, flight);
            ShowLibrary();
        }

        void StopPlacement() => placing = navigation.ViewLocked = false;

        void TogglePlacement()
        {
            if (placing) { StopPlacement(); return; }
            CancelMarkerGesture();
            if (!navigation.IsTopDown) navigation.ToggleView();
            placing = navigation.ViewLocked = true;
        }

        bool GroundAt(float x, float z, out RaycastHit hit)
        {
            var origin = new Vector3(x, cityBounds.max.y + 10, z);
            return terrain.Raycast(new Ray(origin, Vector3.down), out hit, cityBounds.size.y + 20);
        }

        void RefreshClearance(MapFlightPoint point)
        {
            if (!GroundAt(point.x, point.z, out var ground))
            {
                point.HasGround = false;
                point.Blocked = true;
                point.Position = new Vector3(point.x, cityBounds.center.y, point.z);
                point.clearance = "No valid terrain at this point.";
                return;
            }
            RefreshClearance(point, ground);
        }

        void MovePoint(MapFlightPoint point, float eastOffset, float northOffset, int aboveGround)
        {
            if (loops != null || placing)
                throw new InvalidOperationException("Stop placing points or reset the run before moving a flight point.");
            if (!float.IsFinite(eastOffset) || !float.IsFinite(northOffset) || aboveGround < 0)
                throw new InvalidDataException("Enter finite X and Y offsets and a nonnegative whole number for Z.");
            if (Math.Abs(eastOffset) > selected.radius || Math.Abs(northOffset) > selected.radius ||
                !GroundAt(eastOffset, northOffset, out var ground))
                throw new InvalidDataException("The position is outside valid map terrain. The previous position is still applied.");

            point.x = eastOffset;
            point.z = northOffset;
            point.altitude = aboveGround;
            RefreshClearance(point, ground);
        }

        void RefreshClearance(MapFlightPoint point, RaycastHit ground)
        {
            point.HasGround = true;
            point.Blocked = true;
            var mesh = city.terrain;
            int first = ground.triangleIndex * 3;
            double aY = mesh.vertices[mesh.triangles[first]].y;
            double bY = mesh.vertices[mesh.triangles[first + 1]].y;
            double cY = mesh.vertices[mesh.triangles[first + 2]].y;
            var weights = ground.barycentricCoordinate;
            double groundY = aY + (bY - aY) * weights.y + (cY - aY) * weights.z;
            double pointY = groundY + point.altitude;
            point.Position = new Vector3(point.x, (float)pointY, point.z);

            var horizontal = new Vector2(point.x, point.z);
            float highestRoof = float.NegativeInfinity;
            bool estimated = false;
            foreach (var part in city.clearance)
            {
                if (!part.Contains(horizontal)) continue;
                if (!float.IsFinite(part.Roof))
                {
                    point.clearance = "Unknown clearance for an overlapping building.";
                    return;
                }
                highestRoof = Mathf.Max(highestRoof, part.Roof);
                estimated |= part.Estimated;
            }
            if (city.legacyClearance)
            {
                var buildings = city.buildings;
                for (int i = 0; i < buildings.triangles.Count; i += 3)
                {
                    var a = buildings.vertices[buildings.triangles[i]];
                    var b = buildings.vertices[buildings.triangles[i + 1]];
                    var c = buildings.vertices[buildings.triangles[i + 2]];
                    if (RoofFootprint.CoversLegacyRoof(a, b, c, horizontal))
                        highestRoof = Mathf.Max(highestRoof, a.y);
                }
            }
            point.Blocked = pointY <= (double)highestRoof + 1;
            if (float.IsNegativeInfinity(highestRoof))
            {
                point.clearance = "Outside building footprints.";
                return;
            }
            string roofNote = estimated ? " An overlapping roof uses an estimated height." :
                city.legacyClearance && selected.unknownHeights > 0
                    ? " This older map contains estimated roofs. Per-roof provenance is unavailable." : "";
            point.clearance = (point.Blocked ? "Must be more than 1 m above the roof." : "More than 1 m above the roof.") +
                FormattableString.Invariant($" Highest roof is {highestRoof - groundY:F2} m above local ground.") + roofNote;
        }

        void SelectPoint(MapFlightPoint point, bool focus)
        {
            activePoint = point;
            if (focus) navigation.FocusCity(point.Position);
        }

    }
}
