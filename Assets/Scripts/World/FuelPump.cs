using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// A petrol pump at a gas station. Look at it on foot and press the use button to fill the car's tank, if the car is
    /// parked close enough to reach.
    /// </summary>
    public class FuelPump : Openable
    {
        public const float CarReach = 12f;

        public static readonly List<FuelPump> All = new();
        /// <summary>What to tell the player.</summary>
        public static event Action<string> Said;

        public override bool IsShut => true;
        public override string Label => "pump";
        public override string Prompt => "fill the tank";

        Collider box;

        void OnEnable() => All.Add(this);

        void OnDisable() => All.Remove(this);

        public override bool Hit(Ray ray, out float distance)
        {
            distance = 0f;
            if (box == null) box = GetComponent<Collider>();
            if (box == null || !box.Raycast(ray, out var hit, 100f)) return false;
            distance = hit.distance;
            return true;
        }

        // Pressing use "opens" the pump, which fills the tank and shuts it again at once.
        void Update()
        {
            if (!IsOpen) return;
            Close();
            var car = FindFirstObjectByType<CarController>();
            if (car == null) return;
            if ((car.transform.position - transform.position).magnitude > CarReach)
            {
                Said?.Invoke("Park the car closer to the pump");
                return;
            }
            float added = car.Refuel(car.tankLitres);
            Said?.Invoke(added < 0.5f ? "The tank is already full" : $"Filled the tank with {added:0} L");
        }
    }
}
