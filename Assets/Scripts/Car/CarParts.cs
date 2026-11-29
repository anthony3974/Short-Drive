using UnityEngine;

namespace ShortDrive
{
    /// <summary>Everything on the car that opens. All of it swings shut once the car picks up speed.</summary>
    [RequireComponent(typeof(CarController))]
    public class CarParts : MonoBehaviour
    {
        public CarPart driverDoor, passengerDoor, rearLeftDoor, rearRightDoor, hood, trunk;
        public float shutAboveKmh = 12f;

        // How far behind the car's solid middle a part may be and still be picked: its panels stand just proud of it.
        const float Leeway = 0.3f;

        CarController car;

        public CarPart[] All => new[] { driverDoor, passengerDoor, rearLeftDoor, rearRightDoor, hood, trunk };

        void Awake() => car = GetComponent<CarController>();

        /// <summary>The part being looked at, within reach, or null. Parts on the far side of the car don't count.</summary>
        public CarPart Aimed(Ray ray, float reach) => Aimed(ray, reach, out _);

        public CarPart Aimed(Ray ray, float reach, out float away)
        {
            float body = float.MaxValue;
            foreach (var box in GetComponents<BoxCollider>())
                if (box.Raycast(ray, out var hit, reach)) body = Mathf.Min(body, hit.distance);

            CarPart best = null;
            float nearest = Mathf.Min(reach, body + Leeway);
            foreach (var part in All)
                if (part.Hit(ray, out float distance) && distance <= nearest)
                {
                    best = part;
                    nearest = distance;
                }
            away = nearest;
            return best;
        }

        void Update()
        {
            if (car.Body.linearVelocity.magnitude * 3.6f <= shutAboveKmh) return;
            foreach (var part in All) part.Close();
        }
    }
}
