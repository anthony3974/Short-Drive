using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// A door of the house, swinging about the upright hinge at its origin. It lets the player through while it's moving,
    /// and stays that way until they're clear.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class HouseDoor : Openable
    {
        public string label = "door";
        [Tooltip("Degrees from shut to open.")]
        public float openAngle = 90f;
        [Tooltip("Seconds to swing all the way.")]
        public float swingTime = 0.6f;
        [Tooltip("The player, who the door mustn't trap.")]
        public CharacterController player;

        BoxCollider box;
        Quaternion shut;
        float swing;                // 0 shut, 1 open

        public override bool IsShut => !IsOpen && swing <= 0f;
        public override string Label => label;

        void Awake()
        {
            box = GetComponent<BoxCollider>();
            shut = transform.localRotation;
        }

        public override bool Hit(Ray ray, out float distance)
        {
            var local = new Ray(transform.InverseTransformPoint(ray.origin),
                transform.InverseTransformDirection(ray.direction));
            return new Bounds(box.center, box.size).IntersectRay(local, out distance);
        }

        void Update()
        {
            float target = IsOpen ? 1f : 0f;
            if (swing != target)
            {
                swing = Mathf.MoveTowards(swing, target, Time.deltaTime / swingTime);
                transform.localRotation =
                    Quaternion.AngleAxis(openAngle * Mathf.SmoothStep(0f, 1f, swing), Vector3.up) * shut;
                box.isTrigger = true;
            }
            else if (box.isTrigger) box.isTrigger = InTheWay();
        }

        bool InTheWay() => player != null && player.enabled && Physics.ComputePenetration(
            box, transform.position, transform.rotation, player, player.transform.position,
            player.transform.rotation, out _, out _);
    }
}
