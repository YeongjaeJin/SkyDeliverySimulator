using System;
using UnityEngine;

namespace OurCity.Flight
{
    public enum FlightPhase { GroundedAtA, TakingOff, Cruising, Landing, LandedAtB }

    /// <summary>A single kinematic mission. Positions are ground-contact points in world meters.</summary>
    public sealed class FlightPlan
    {
        readonly Vector3 origin, destination, aboveOrigin, aboveDestination;
        readonly float verticalSpeed, horizontalSpeed;
        float pauseRemaining;

        public Vector3 Position { get; private set; }
        public FlightPhase Phase { get; private set; } = FlightPhase.GroundedAtA;
        public float CruiseAltitude => aboveOrigin.y;

        public FlightPlan(Vector3 origin, Vector3 destination, float cruiseHeight,
            float horizontalSpeed, float verticalSpeed, float departureDelay)
        {
            if (!Finite(origin) || !Finite(destination) || !Positive(cruiseHeight) ||
                !Positive(horizontalSpeed) || !Positive(verticalSpeed) ||
                float.IsNaN(departureDelay) || float.IsInfinity(departureDelay) || departureDelay < 0)
                throw new ArgumentOutOfRangeException(nameof(cruiseHeight), "Use finite positions, positive heights/speeds and a nonnegative delay.");

            this.origin = origin;
            this.destination = destination;
            this.horizontalSpeed = horizontalSpeed;
            this.verticalSpeed = verticalSpeed;
            pauseRemaining = departureDelay;
            float altitude = Mathf.Max(origin.y, destination.y) + cruiseHeight;
            aboveOrigin = new Vector3(origin.x, altitude, origin.z);
            aboveDestination = new Vector3(destination.x, altitude, destination.z);
            Position = origin;
        }

        public void Tick(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0)
                throw new ArgumentOutOfRangeException(nameof(seconds));

            // Carry unused time across boundaries so a long frame never skips distance or adds pauses.
            while (seconds > 0 && Phase != FlightPhase.LandedAtB)
            {
                if (Phase == FlightPhase.GroundedAtA)
                {
                    float elapsed = Mathf.Min(seconds, pauseRemaining);
                    pauseRemaining -= elapsed;
                    seconds -= elapsed;
                    if (pauseRemaining > 0) return;
                    Phase = FlightPhase.TakingOff;
                    continue;
                }

                Vector3 target = Phase == FlightPhase.TakingOff ? aboveOrigin :
                    Phase == FlightPhase.Cruising ? aboveDestination : destination;
                float speed = Phase == FlightPhase.Cruising ? horizontalSpeed : verticalSpeed;
                float travelTime = Vector3.Distance(Position, target) / speed;
                if (seconds < travelTime)
                {
                    Position = Vector3.MoveTowards(Position, target, speed * seconds);
                    return;
                }

                Position = target;
                seconds -= travelTime;
                Phase = Phase == FlightPhase.TakingOff ? FlightPhase.Cruising :
                    Phase == FlightPhase.Cruising ? FlightPhase.Landing : FlightPhase.LandedAtB;
            }
        }

        static bool Positive(float value) => value > 0 && !float.IsInfinity(value);
        static bool Finite(Vector3 value) => !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
            !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
            !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }
}
