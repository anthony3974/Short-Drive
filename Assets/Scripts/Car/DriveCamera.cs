using UnityEngine;

namespace ShortDrive
{
    /// <summary>The main camera: following behind the car, or in the driver's seat.</summary>
    [RequireComponent(typeof(Camera))]
    public class DriveCamera : MonoBehaviour
    {
        public CarController car;
        public WorldStreamer world;
        public Transform driverEyes;

        public float distance = 7f;
        public float height = 2.4f;
        [Tooltip("How quickly the camera swings round behind the car.")]
        public float turnSpeed = 4f;

        float yaw;
        bool started;

        public bool InCar { get; private set; }

        public void Toggle() => InCar = !InCar;

        void LateUpdate()
        {
            var target = car.transform;
            var lens = GetComponent<Camera>();
            if (InCar)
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
