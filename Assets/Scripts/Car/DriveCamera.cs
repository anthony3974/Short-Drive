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

        float yaw;
        bool started;

        /// <summary>Driving seen from the driver's seat rather than from behind.</summary>
        public bool DriverView { get; private set; }

        public void Toggle() => DriverView = !DriverView;

        void LateUpdate()
        {
            var target = car.transform;
            var lens = GetComponent<Camera>();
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
                transform.SetPositionAndRotation(driverEyes.position, target.rotation);
                return;
            }

            lens.fieldOfView = 60f;
            var forward = target.forward;
            float heading = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            yaw = started ? Mathf.LerpAngle(yaw, heading, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime)) : heading;
            started = true;

            var position = target.position + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, height, -distance);
            // Stay above the ground behind the car on crests.
            if (world.Shape != null)
                position.y = Mathf.Max(position.y,
                    world.Shape.Height(world.OriginX + position.x, world.OriginZ + position.z) + 0.8f);
            transform.position = position;
            transform.LookAt(target.position + Vector3.up * 1.1f);
        }
    }
}
