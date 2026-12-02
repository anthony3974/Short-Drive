using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// The car: a Rigidbody on four WheelColliders, adapted from the Real House project's. Power is set as an
    /// acceleration so it's easy to tune, and fades toward the top speed. Input comes from <see cref="DriveInput"/>
    /// unless a test or script overrides it.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        [Header("Wheels (front left, front right, rear left, rear right)")]
        public WheelCollider[] wheels = new WheelCollider[4];
        public Transform[] wheelMeshes = new Transform[4];
        public DriveInput input;

        [Header("Steering wheel (seen from the driver's seat)")]
        public Transform steeringWheel;
        [Tooltip("The column the wheel turns about, in the space of the model the wheel sits in: 22 degrees below forward.")]
        public Vector3 steeringAxis = new(0f, -0.375f, 0.927f);
        [Tooltip("Degrees the steering wheel turns for each degree the road wheels turn.")]
        public float steeringRatio = 5f;

        [Header("Power")]
        [Tooltip("Metres per second per second from a standstill. The Real House car had about 8.")]
        public float acceleration = 4f;
        [Tooltip("Share of that power left at top speed.")]
        [Range(0.1f, 1f)] public float powerAtTopSpeed = 0.55f;
        public float topSpeedKmh = 110f;
        public float reverseAcceleration = 1.8f;
        public float reverseTopSpeedKmh = 25f;

        [Header("Brakes and steering")]
        [Tooltip("Torque on each wheel, newton metres.")]
        public float brakeTorque = 1300f;
        public float engineBrakeTorque = 60f;
        public float maxSteerAngle = 32f;
        public float highSpeedSteerAngle = 6f;
        [Tooltip("Degrees per second the front wheels turn into a corner.")]
        public float steerRate = 55f;
        [Tooltip("Degrees per second they come back toward straight ahead.")]
        public float steerReturnRate = 120f;

        [Header("Fuel")]
        [Tooltip("Litres the tank holds. It starts full.")]
        public float tankLitres = 45f;
        [Tooltip("Litres burned for each kilometre driven, 5 is about 9 km from a full tank.")]
        public float litresPerKm = 5f;

        [Header("Stability")]
        public float downforce = 40f;
        public Vector3 centerOfMass = new(0f, 0.36f, 0.05f);

        Rigidbody body;
        float steerAngle;
        bool overridden;
        float overrideThrottle, overrideSteer;
        bool overrideHandbrake;
        float parkedFor;
        Vector3 remoteVelocity, resumeVelocity;
        float remoteThrottle, spinAngle;

        public Rigidbody Body => body;
        /// <summary>How far the front wheels are turned now, in degrees, positive to the right.</summary>
        public float SteerAngle => steerAngle;
        /// <summary>Nobody at the wheel: the handbrake is on and driving input is ignored.</summary>
        public bool Parked { get; private set; }
        /// <summary>
        /// A parked car that has come to rest is held where it is, so it can't creep down a slope, or fall when the land
        /// under it is unloaded because the player walked away.
        /// </summary>
        public bool Frozen => body.isKinematic && !Remote;
        /// <summary>
        /// Another phone's car, shown here: it is told where to be and does no physics of its own. Its wheels are off and the
        /// body only follows.
        /// </summary>
        public bool Remote { get; private set; }
        /// <summary>How fast it's going, as a vector. A remote car takes this from what the host says.</summary>
        public Vector3 Velocity => Remote ? remoteVelocity : body.linearVelocity;
        /// <summary>How hard the pedal is pressed (negative for reverse), for the engine's sound.</summary>
        public float PedalForSound => Remote ? remoteThrottle : input != null ? input.Throttle : 0f;
        /// <summary>Forward speed; negative in reverse.</summary>
        public float SpeedKmh => body == null ? 0f : Vector3.Dot(Velocity, transform.forward) * 3.6f;
        public float Odometer { get; private set; }
        public float Fuel { get; private set; } = -1f;
        public float FuelFraction => Mathf.Clamp01(Fuel / tankLitres);
        public bool OutOfFuel => Fuel <= 0f;

        /// <summary>Pours fuel in, up to a full tank. Returns how many litres went in.</summary>
        public float Refuel(float litres)
        {
            float added = Mathf.Clamp(litres, 0f, tankLitres - Fuel);
            Fuel += added;
            return added;
        }

        public void SetFuel(float litres) => Fuel = Mathf.Clamp(litres, 0f, tankLitres);

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (Fuel < 0f) Fuel = tankLitres;
            if (GetComponent<CarSound>() == null) gameObject.AddComponent<CarSound>();
            body.centerOfMass = centerOfMass;
            // More physics steps for the wheels at low speed, where they jitter most.
            wheels[0].ConfigureVehicleSubsteps(6f, 12, 8);
        }

        public void SetDrivingInput(float throttle, float steer, bool handbrake)
        {
            overridden = true;
            overrideThrottle = Mathf.Clamp(throttle, -1f, 1f);
            overrideSteer = Mathf.Clamp(steer, -1f, 1f);
            overrideHandbrake = handbrake;
        }

        public void Park()
        {
            Parked = true;
            parkedFor = 0f;
        }

        public void TakeWheel()
        {
            Parked = false;
            Unfreeze();
        }

        public void Freeze()
        {
            if (body.isKinematic) return;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            // A kinematic body can't use Continuous.
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.isKinematic = true;
        }

        void Unfreeze()
        {
            if (!body.isKinematic) return;
            body.isKinematic = false;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            body.linearVelocity = resumeVelocity;
            resumeVelocity = Vector3.zero;
            body.WakeUp();
        }

        /// <summary>
        /// Makes this the car of the host's game: it stops doing physics and is moved by <see cref="ApplyRemote"/>. Its wheel
        /// colliders are switched off, as nothing is driving them.
        /// </summary>
        public void BecomeRemote()
        {
            if (Remote) return;
            Freeze();
            body.interpolation = RigidbodyInterpolation.None;
            foreach (var wheel in wheels) wheel.enabled = false;
            Remote = true;
            remoteVelocity = Vector3.zero;
        }

        /// <summary>Back to being a car of this phone's own, parked where it is and going on at the speed it had.</summary>
        public void BecomeLocal()
        {
            if (!Remote) return;
            Remote = false;
            resumeVelocity = remoteVelocity;
            remoteVelocity = Vector3.zero;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            foreach (var wheel in wheels) wheel.enabled = true;
            Park();
        }

        /// <summary>Puts a remote car where the host says it is.</summary>
        public void ApplyRemote(Vector3 position, Quaternion rotation, Vector3 velocity, float steer, float throttle,
            float fuel, float odometer, bool parked)
        {
            transform.SetPositionAndRotation(position, rotation);
            remoteVelocity = velocity;
            steerAngle = steer;
            remoteThrottle = throttle;
            Fuel = fuel;
            Odometer = odometer;
            Parked = parked;
        }

        // A remote car's wheels turn with the steering and roll at the speed of the road; the springs aren't shown. A wheel
        // collider's pose, which the meshes follow on a car of this phone's own, is the car's turn, then the steering, then the roll.
        void PoseRemoteWheels()
        {
            spinAngle = Mathf.Repeat(spinAngle + SpeedKmh / 3.6f / wheels[0].radius * Mathf.Rad2Deg * Time.deltaTime, 360f);
            for (int i = 0; i < wheelMeshes.Length; i++)
            {
                float turn = i < 2 ? steerAngle : 0f;
                wheelMeshes[i].rotation = transform.rotation * Quaternion.Euler(0f, turn, 0f) *
                                          Quaternion.Euler(spinAngle, 0f, 0f);
            }
        }

        /// <summary>Stands the car on the road at a world Z, facing along it (+Z), stopped.</summary>
        public void PlaceOnRoad(WorldStreamer world, double z)
        {
            var shape = world.Shape;
            // In the right-hand lane.
            float lane = shape.HalfRoad * 0.5f;
            var position = new Vector3((float)(shape.RoadX(z) - world.OriginX) + lane,
                shape.RoadHeight(z) + 0.15f, (float)(z - world.OriginZ));
            var forward = new Vector3((float)shape.RoadSlope(z),
                shape.RoadHeight(z + 0.5) - shape.RoadHeight(z - 0.5), 1f);
            Place(position, Quaternion.LookRotation(forward.normalized, Vector3.up));
        }

        /// <summary>Stands the car somewhere in the scene, stopped.</summary>
        public void Place(Vector3 position, Quaternion rotation)
        {
            // A parked car settles on its wheels again, then freezes.
            Unfreeze();
            parkedFor = 0f;
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            steerAngle = 0f;
            foreach (var wheel in wheels)
            {
                wheel.motorTorque = 0f;
                wheel.rotationSpeed = 0f;
            }
            Physics.SyncTransforms();
        }

        /// <summary>Moves the car with the world (origin shift), keeping its speed.</summary>
        public void Shift(Vector3 by)
        {
            var interpolation = body.interpolation;
            body.interpolation = RigidbodyInterpolation.None;
            var position = body.position + by;
            body.position = position;
            transform.position = position;
            body.interpolation = interpolation;
        }

        void FixedUpdate()
        {
            if (body.isKinematic) return;
            float throttle = 0f, steer = 0f;
            bool handbrake = false;
            if (Parked) handbrake = true;
            else if (overridden)
            {
                throttle = overrideThrottle;
                steer = overrideSteer;
                handbrake = overrideHandbrake;
            }
            else if (input != null)
            {
                throttle = input.Throttle;
                steer = input.Steer;
                handbrake = input.Handbrake;
            }

            float speed = SpeedKmh;
            float moved = body.linearVelocity.magnitude * Time.fixedDeltaTime;
            Odometer += moved;
            if (!Parked) Fuel = Mathf.Max(0f, Fuel - moved * litresPerKm * 0.001f);
            // An empty tank gives no power, and the engine drags the car to a stop.
            if (OutOfFuel) throttle = 0f;

            float ratio = Mathf.Clamp01(Mathf.Abs(speed) / topSpeedKmh);
            float target = steer * Mathf.Lerp(maxSteerAngle, highSpeedSteerAngle, Mathf.Sqrt(ratio));
            bool turningIn = steerAngle * target >= 0f && Mathf.Abs(target) > Mathf.Abs(steerAngle);
            float rate = turningIn ? steerRate : steerReturnRate;
            steerAngle = Mathf.MoveTowards(steerAngle, target, rate * Time.fixedDeltaTime);
            wheels[0].steerAngle = steerAngle;
            wheels[1].steerAngle = steerAngle;

            // Pushing against the way the car is rolling brakes; once stopped, "back" reverses.
            bool against = (throttle > 0.05f && speed < -2f) || (throttle < -0.05f && speed > 2f);
            float drive = 0f, brake = 0f;
            if (against) brake = brakeTorque * Mathf.Abs(throttle);
            else if (Mathf.Abs(throttle) > 0.01f)
            {
                if (throttle > 0f && speed < topSpeedKmh)
                    drive = acceleration * Mathf.Lerp(1f, powerAtTopSpeed, ratio) * throttle;
                else if (throttle < 0f && speed > -reverseTopSpeedKmh)
                    drive = reverseAcceleration * throttle;
            }
            else brake = Mathf.Abs(speed) < 3f ? brakeTorque * 0.5f : OutOfFuel ? brakeTorque * 0.3f : engineBrakeTorque;

            // The whole car's push, shared 40 front to 60 rear.
            float torque = body.mass * drive * wheels[0].radius;
            for (int i = 0; i < wheels.Length; i++)
            {
                bool rear = i >= 2;
                wheels[i].motorTorque = torque * (rear ? 0.3f : 0.2f);
                wheels[i].brakeTorque = handbrake && rear ? brakeTorque * 2.5f : brake;
                // A parked wheel with a trace of torque doesn't fall asleep and ignore the throttle.
                if (Mathf.Abs(drive) < 0.001f) wheels[i].motorTorque = 0.0001f;
            }

            body.AddForce(-transform.up * (downforce * body.linearVelocity.magnitude));

            if (!Parked) return;
            parkedFor += Time.fixedDeltaTime;
            bool still = body.linearVelocity.sqrMagnitude < 0.02f && body.angularVelocity.sqrMagnitude < 0.01f;
            // A second to settle on the springs; after three it's held even if still creeping.
            if ((parkedFor > 1f && still) || parkedFor > 3f) Freeze();
        }

        void Update()
        {
            TurnSteeringWheel();
            if (Remote)
            {
                PoseRemoteWheels();
                return;
            }
            // Frozen wheels keep their last pose: with no land under them they would drop.
            if (body.isKinematic) return;
            for (int i = 0; i < wheels.Length; i++)
            {
                wheels[i].GetWorldPose(out var position, out var rotation);
                wheelMeshes[i].SetPositionAndRotation(position, rotation);
            }
        }

        Quaternion restWheel;
        bool restKnown;

        /// <summary>Turns the steering wheel with the road wheels, clockwise seen from the driver's seat for a right turn.</summary>
        void TurnSteeringWheel()
        {
            if (steeringWheel == null) return;
            if (!restKnown)
            {
                restWheel = steeringWheel.localRotation;
                restKnown = true;
            }
            // The axis points away from the driver, and a positive Unity turn is anticlockwise from behind.
            steeringWheel.localRotation = Quaternion.AngleAxis(-steerAngle * steeringRatio, steeringAxis) * restWheel;
        }
    }
}
