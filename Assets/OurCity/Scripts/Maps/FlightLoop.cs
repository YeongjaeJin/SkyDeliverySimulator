using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OurCity.Maps
{
    internal sealed class FlightLoop
    {
        const double DepartureIntervalSeconds = 5;
        const double MetresPerSecond = 20;
        readonly int count;
        readonly Vector3[] stops;
        readonly double[] distanceAtStop;
        readonly List<Transform> drones = new List<Transform>();

        public FlightLoop(int count, Vector3[] stops)
        {
            this.count = count;
            this.stops = stops;
            distanceAtStop = new double[stops.Length];
            for (int i = 1; i < stops.Length; i++)
                distanceAtStop[i] = distanceAtStop[i - 1] + Vector3.Distance(stops[i - 1], stops[i]);
        }

        public void Advance(double time, Transform template, Transform parent)
        {
            int due = (int)Math.Min(count, Math.Floor(time / DepartureIntervalSeconds) + 1);
            while (drones.Count < due)
            {
                var drone = Object.Instantiate(template, stops[0], Quaternion.identity, parent);
                drone.gameObject.SetActive(true);
                drones.Add(drone);
            }
            double lapLength = distanceAtStop[distanceAtStop.Length - 1];
            for (int i = 0; i < drones.Count; i++)
            {
                double distance = ((time - i * DepartureIntervalSeconds) * MetresPerSecond) % lapLength;
                // Find the first stop strictly beyond this distance, skipping zero-length legs.
                int lo = 1, hi = distanceAtStop.Length - 1;
                while (lo < hi)
                {
                    int mid = lo + (hi - lo) / 2;
                    if (distanceAtStop[mid] <= distance) lo = mid + 1;
                    else hi = mid;
                }
                double fraction = (distance - distanceAtStop[lo - 1]) / (distanceAtStop[lo] - distanceAtStop[lo - 1]);
                var drone = drones[i];
                drone.position = Vector3.Lerp(stops[lo - 1], stops[lo], (float)fraction);
                Vector3 direction = stops[lo] - stops[lo - 1];
                direction.y = 0;
                if (direction.sqrMagnitude > 0.0001f)
                    drone.rotation = Quaternion.LookRotation(direction);
            }
        }
    }
}
