using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// A door of the house: swings about the upright hinge at its origin, or, for the garage, rolls up toward its origin
    /// at the top of the opening. It lets the player through while it's moving, and stays that way until they're clear.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class HouseDoor : Openable
    {
        public string label = "door";
        public bool rolls;
        [Tooltip("Degrees a swinging door turns from shut to open.")]
        public float openAngle = 90f;
        [Tooltip("Seconds to open all the way.")]
        public float moveTime = 0.6f;
        [Tooltip("The player, who the door mustn't trap.")]
        public CharacterController player;
        [Tooltip("The car, which a rolling door won't shut on.")]
        public Transform car;

        // How much of a rolled-up door still shows, so it can be looked at and pulled down.
        const float RolledUp = 0.1f;

        BoxCollider box;
        Quaternion shut;
        Vector3 doorwayCentre, doorwayHalf;     // in the parent's space
        float travel;                           // 0 shut, 1 open

        public override bool IsShut => !IsOpen && travel <= 0f;
        public override string Label => label;

        public override bool CanClose
        {
            get
            {
                if (!rolls || car == null) return true;
                var centre = transform.parent.TransformPoint(doorwayCentre);
                foreach (var other in Physics.OverlapBox(centre, doorwayHalf, transform.parent.rotation, ~0,
                             QueryTriggerInteraction.Ignore))
                    if (other.transform.IsChildOf(car)) return false;
                return true;
            }
        }

        void Awake()
        {
            box = GetComponent<BoxCollider>();
            shut = transform.localRotation;
        }

        /// <summary>Call once the collider has its size, while the door is shut.</summary>
        public void Measure()
        {
            box = GetComponent<BoxCollider>();
            doorwayCentre = transform.localPosition + transform.localRotation * box.center;
            doorwayHalf = box.size * 0.5f;
        }

        public override bool Hit(Ray ray, out float distance)
        {
            var local = new Ray(transform.InverseTransformPoint(ray.origin),
                transform.InverseTransformVector(ray.direction));
            var bounds = new Bounds(box.center, box.size);
            if (!bounds.IntersectRay(local, out distance)) return false;
            // A rolled-up door is squashed, so measure the distance back in the scene.
            var at = transform.TransformPoint(local.GetPoint(distance));
            distance = Vector3.Distance(ray.origin, at);
            return true;
        }

        void Update()
        {
            float target = IsOpen ? 1f : 0f;
            bool moving = travel != target;
            if (moving)
            {
                travel = Mathf.MoveTowards(travel, target, Time.deltaTime / moveTime);
                float eased = Mathf.SmoothStep(0f, 1f, travel);
                if (rolls) transform.localScale = new Vector3(1f, Mathf.Lerp(1f, RolledUp, eased), 1f);
                else transform.localRotation = Quaternion.AngleAxis(openAngle * eased, Vector3.up) * shut;
                box.isTrigger = true;
            }
            else if (box.isTrigger) box.isTrigger = InTheWay();
        }

        bool InTheWay() => player != null && player.enabled && Physics.ComputePenetration(
            box, transform.position, transform.rotation, player, player.transform.position,
            player.transform.rotation, out _, out _);
    }
}
