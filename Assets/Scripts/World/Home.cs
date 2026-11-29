using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// The player's house, built by <see cref="HomeBuilder"/>. Places in it are given in the floor plan's metres: X from
    /// the front wall away from the road, Y from the garage end toward the bedroom end (see Docs/starter-house.svg). The
    /// object stands at the middle of the house on the ground, with -X toward the road.
    /// </summary>
    public class Home : MonoBehaviour
    {
        public const float Depth = 6.8f;
        /// <summary>
        /// The plan's Y at each end of the house. The garage was widened past where the plan first started, so it begins
        /// below zero.
        /// </summary>
        public const float NorthEnd = -1.8f, SouthEnd = 12.9f;
        public const float Width = SouthEnd - NorthEnd, Middle = (NorthEnd + SouthEnd) * 0.5f;
        /// <summary>How far the floors indoors stand above the ground. The garage floor is at ground level.</summary>
        public const float FloorHeight = 0.12f;
        public const float CeilingHeight = FloorHeight + 2.7f;
        /// <summary>Where the wall between the garage and the living room starts, in plan Y.</summary>
        public const float GarageEnd = 4.6f;

        public HouseDoor frontDoor, garageSideDoor, bathroomDoor, bedroomDoor, garageDoor;

        HouseDoor[] doors;
        public IReadOnlyList<HouseDoor> Doors =>
            doors ??= new[] { frontDoor, garageSideDoor, bathroomDoor, bedroomDoor, garageDoor };

        /// <summary>A place in the plan, in the house's own space.</summary>
        public static Vector3 Local(float x, float y, float up = 0f) =>
            new(x - Depth * 0.5f, up, Middle - y);

        /// <summary>A place in the plan, in the scene.</summary>
        public Vector3 Point(float x, float y, float up = 0f) => transform.TransformPoint(Local(x, y, up));

        /// <summary>A place in the scene, in the plan: X and Y as above, and Z the height above the ground.</summary>
        public Vector3 Plan(Vector3 scene)
        {
            var local = transform.InverseTransformPoint(scene);
            return new Vector3(local.x + Depth * 0.5f, Middle - local.z, local.y);
        }

        public bool Contains(Vector3 scene)
        {
            var at = Plan(scene);
            return at.x > 0f && at.x < Depth && at.y > NorthEnd && at.y < SouthEnd;
        }

        /// <summary>Where the player starts, on the living room floor, and the way they face: at the garage.</summary>
        public Vector3 StartFeet => Point(2.55f, 7.75f, FloorHeight + 0.05f);
        public float StartHeading
        {
            get
            {
                var to = Point(4.95f, GarageEnd) - Point(2.55f, 7.75f);
                return Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            }
        }

        /// <summary>Where the car waits in the garage, its nose toward the road.</summary>
        public Vector3 CarPosition => Point(3.4f, 1.7f, 0.15f);
        public Quaternion CarRotation => transform.rotation * Quaternion.Euler(0f, -90f, 0f);

        /// <summary>
        /// For a ray starting outside: how far along it first passes over the house's footprint, or
        /// <paramref name="reach"/> if it doesn't.
        /// </summary>
        public float Outside(Vector3 from, Vector3 direction, float reach)
        {
            var footprint = new Bounds(Vector3.zero, new Vector3(Depth, 100f, Width));
            var ray = new Ray(transform.InverseTransformPoint(from), transform.InverseTransformDirection(direction));
            return footprint.IntersectRay(ray, out float distance) ? Mathf.Clamp(distance, 0f, reach) : reach;
        }

        /// <summary>How far along a ray the house first stands in the way, or <paramref name="reach"/> if it doesn't.</summary>
        public float Clear(Vector3 from, Vector3 direction, float reach)
        {
            foreach (var hit in Physics.RaycastAll(from, direction, reach, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.transform.IsChildOf(transform)) reach = Mathf.Min(reach, hit.distance);
            return reach;
        }
    }
}
