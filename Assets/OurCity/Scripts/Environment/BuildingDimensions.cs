using UnityEngine;

namespace OurCity.Environment
{
    /// <summary>Root is the base center. Scale the child volume, keeping its collider in meters.</summary>
    [ExecuteAlways]
    public sealed class BuildingDimensions : MonoBehaviour
    {
        [SerializeField] Transform volume;
        [SerializeField] Vector2 footprint = new Vector2(8, 7);
        [SerializeField, Min(0.1f)] float height = 6;

        void OnEnable() => ApplyDimensions();
        void OnValidate() => ApplyDimensions();

        public void ApplyDimensions()
        {
            if (volume == null) return;
            footprint = new Vector2(Mathf.Max(0.1f, footprint.x), Mathf.Max(0.1f, footprint.y));
            height = Mathf.Max(0.1f, height);
            volume.localPosition = new Vector3(0, height / 2, 0);
            volume.localScale = new Vector3(footprint.x, height, footprint.y);
        }
    }
}
