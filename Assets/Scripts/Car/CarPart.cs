using UnityEngine;

namespace ShortDrive
{
    /// <summary>A door, the hood or the trunk lid: swings between shut and open about the hinge at its origin.</summary>
    [RequireComponent(typeof(MeshFilter))]
    public class CarPart : MonoBehaviour
    {
        public enum Kind { Door, Hood, Trunk }

        public Kind kind;
        [Tooltip("The hinge line, in the parent's space.")]
        public Vector3 axis = Vector3.up;
        [Tooltip("Degrees from shut to fully open.")]
        public float openAngle = 60f;
        [Tooltip("Seconds to swing all the way.")]
        public float swingTime = 0.45f;

        Quaternion shut;
        Bounds bounds;
        float swing;                // 0 shut, 1 open

        public bool IsOpen { get; private set; }
        public bool IsShut => !IsOpen && swing <= 0f;
        public string Label => kind.ToString().ToLowerInvariant();

        void Awake()
        {
            shut = transform.localRotation;
            bounds = GetComponent<MeshFilter>().sharedMesh.bounds;
        }

        public void Open() => IsOpen = true;
        public void Close() => IsOpen = false;
        public void Toggle() => IsOpen = !IsOpen;

        /// <summary>Whether a ray meets the box round this part, wherever it has swung to, and how far along.</summary>
        public bool Hit(Ray ray, out float distance)
        {
            var local = new Ray(transform.InverseTransformPoint(ray.origin),
                transform.InverseTransformDirection(ray.direction));
            return bounds.IntersectRay(local, out distance);
        }

        void Update()
        {
            float target = IsOpen ? 1f : 0f;
            if (swing == target) return;
            swing = Mathf.MoveTowards(swing, target, Time.deltaTime / swingTime);
            transform.localRotation =
                Quaternion.AngleAxis(openAngle * Mathf.SmoothStep(0f, 1f, swing), axis) * shut;
        }
    }
}
