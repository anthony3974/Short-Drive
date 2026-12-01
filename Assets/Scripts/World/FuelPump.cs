using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// A petrol pump at a gas station. Look at it on foot and press the use button to fill the car's tank, if the car is
    /// parked close enough to reach.
    /// </summary>
    public class FuelPump : Usable
    {
        public const float CarReach = 12f;

        public override string Label => "pump";
        public override string Prompt => "fill the tank";

        protected override void Use()
        {
            var car = FindFirstObjectByType<CarController>();
            if (car == null) return;
            if ((car.transform.position - transform.position).magnitude > CarReach)
            {
                Notices.Say("Park the car closer to the pump");
                return;
            }
            float added = car.Refuel(car.tankLitres);
            Notices.Say(added < 0.5f ? "The tank is already full" : $"Filled the tank with {added:0} L");
        }
    }
}
