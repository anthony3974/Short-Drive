using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// The main camera: through the player's eyes on foot; following behind the car, or in the driver's seat, when
    /// driving.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class DriveCamera : MonoBehaviour
    {
        public CarController car;
        public WorldStreamer world;
        public Transform driverEyes;
        public Walker walker;

        public float distance = 7f;
        public float height = 2.4f;
        [Tooltip("How quickly the camera swings round behind the car.")]
        public float turnSpeed = 4f;

        // Near home the chase camera rides low enough to follow the car out of the garage.
        const float GarageHeight = 2.05f, NearHome = 16f, Gap = 0.3f;
        // Once the car is out of the house, with this much room behind it, the camera follows it out.
        const float RoomOutside = 3.5f;

        float yaw, back, lift;
        bool started;

        /// <summary>Driving seen from the driver's seat rather than from behind.</summary>
        public bool DriverView { get; set; }

        public void Toggle() => DriverView = !DriverView;

        CarGlass glass;

        void Start()
        {
            glass = car.GetComponent<CarGlass>();
            if (glass == null) glass = car.gameObject.AddComponent<CarGlass>();
        }

        void LateUpdate()
        {
            var target = car.transform;
            var lens = GetComponent<Camera>();
            // Seen from the driver's seat, the windows are clear; from anywhere else they're tinted.
            if (glass != null) glass.Clear = DriverView && !(walker != null && walker.OnFoot);
            if (walker != null && walker.OnFoot)
            {
                lens.fieldOfView = 65f;
                transform.SetPositionAndRotation(walker.EyePosition, walker.Look);
                // Back in the car, the chase view starts behind it.
                started = false;
                return;
            }
            if (DriverView)
            {
                lens.fieldOfView = 68f;
                if (walker != null && walker.Seat == Seat.Passenger)
                {
                    // The other front seat, a mirror of the driver's, and free to look about from it.
                    var eyes = target.InverseTransformPoint(driverEyes.position);
                    eyes.x = -eyes.x;
                    transform.SetPositionAndRotation(target.TransformPoint(eyes), target.rotation * walker.SeatLook);
                    return;
                }
                transform.SetPositionAndRotation(driverEyes.position, target.rotation);
                return;
            }

            lens.fieldOfView = 60f;
            var forward = target.forward;
            float heading = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            yaw = started ? Mathf.LerpAngle(yaw, heading, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime)) : heading;

            var home = world.Home;
            bool nearHome = home != null && home.gameObject.activeInHierarchy &&
                            (home.transform.position - target.position).sqrMagnitude < NearHome * NearHome;
            float wanted = nearHome ? Mathf.Min(height, GarageHeight) : height;
            lift = started ? Mathf.MoveTowards(lift, wanted, Time.deltaTime) : wanted;

            // Never look through a wall: come in at once if one is in the way, and ease back out afterwards.
            var behind = Quaternion.Euler(0f, yaw, 0f) * Vector3.back;
            float most = distance, best = distance;
            if (nearHome)
            {
                var from = target.position + Vector3.up * lift;
                most = best = Mathf.Max(0.5f, home.Clear(from, behind, distance + Gap) - Gap);
                if (!home.Contains(target.position))
                {
                    float outside = home.Outside(from, behind, distance + Gap) - Gap;
                    if (outside >= RoomOutside) best = Mathf.Min(best, outside);
                }
            }
            back = started ? Mathf.Min(most, Mathf.MoveTowards(back, best, 8f * Time.deltaTime)) : best;
            started = true;

            var position = target.position + behind * back + Vector3.up * lift;
            // Stay above the ground behind the car on crests.
            if (world.Shape != null)
                position.y = Mathf.Max(position.y,
                    world.Shape.Height(world.OriginX + position.x, world.OriginZ + position.z) + 0.8f);
            transform.position = position;
            transform.LookAt(target.position + Vector3.up * 1.1f);
        }
    }
}
