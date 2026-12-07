using UnityEngine;

namespace OurCity.Flight
{
    /// <summary>Scene-owned route inputs; the drone prefab contains only vehicle geometry.</summary>
    public sealed class DroneMission : MonoBehaviour
    {
        [SerializeField] Transform drone;
        [SerializeField] Transform padA;
        [SerializeField] Transform padB;
        [SerializeField, Min(0.1f)] float cruiseHeight = 8;
        [SerializeField, Min(0.1f)] float horizontalSpeed = 4;
        [SerializeField, Min(0.1f)] float verticalSpeed = 2;
        [SerializeField, Min(0)] float departureDelay = 1.5f;
        [SerializeField] FlightPhase phase;
        FlightPlan plan;

        public bool IsPaused { get; private set; }
        public Transform Drone => drone;
        public Transform PadA => padA;
        public Transform PadB => padB;
        public FlightPhase Phase => phase;
        public float CruiseAltitude => plan == null ? Mathf.Max(padA.position.y, padB.position.y) + cruiseHeight : plan.CruiseAltitude;

        void Start() => RestartMission();

        public void TogglePlayback()
        {
            if (phase == FlightPhase.LandedAtB)
            {
                RestartMission();
                return;
            }
            IsPaused = !IsPaused;
        }

        public void ResetToStart()
        {
            RestartMission();
            IsPaused = true;
        }

        public void RestartMission()
        {
            if (drone == null || padA == null || padB == null)
            {
                Debug.LogError("DroneMission requires the drone and both pad anchors.", this);
                enabled = false;
                return;
            }
            IsPaused = false;
            plan = new FlightPlan(padA.position, padB.position, cruiseHeight,
                horizontalSpeed, verticalSpeed, departureDelay);
            drone.position = plan.Position;
            phase = plan.Phase;
        }

        void Update()
        {
            if (plan == null || IsPaused) return;
            plan.Tick(Time.deltaTime);
            drone.position = plan.Position;
            phase = plan.Phase;
        }

        void OnDrawGizmosSelected()
        {
            if (padA == null || padB == null) return;
            float height = Mathf.Max(padA.position.y, padB.position.y) + cruiseHeight;
            var a = new Vector3(padA.position.x, height, padA.position.z);
            var b = new Vector3(padB.position.x, height, padB.position.z);
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(padA.position, a);
            Gizmos.DrawLine(a, b);
            Gizmos.DrawLine(b, padB.position);
        }
    }
}
