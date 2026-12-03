using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// How full the food and water meters are (1 is full), and how much the need for the toilet has built up (1 is
    /// desperate). They change as the car drives, and nothing bad happens at the end: running low is a nudge to stop.
    /// </summary>
    public class Needs
    {
        /// <summary>Kilometres of driving that take a meter from one end to the other.</summary>
        public const float FoodKm = 30f, WaterKm = 20f, ToiletKm = 25f;
        public const float Low = 0.2f;
        // A meal fills this much of the food meter, a drink this much of the water meter.
        public const float Meal = 0.35f, Drink = 0.4f;

        public float Food { get; private set; } = 1f;
        public float Water { get; private set; } = 1f;
        public float Toilet { get; private set; }

        public bool Hungry => Food <= Low;
        public bool Thirsty => Water <= Low;
        public bool NeedsToilet => Toilet >= 1f - Low;

        public void Drive(float metres)
        {
            float km = metres * 0.001f;
            Food = Mathf.Max(0f, Food - km / FoodKm);
            Water = Mathf.Max(0f, Water - km / WaterKm);
            Toilet = Mathf.Min(1f, Toilet + km / ToiletKm);
        }

        /// <summary>Eats or drinks. False if that meter is nearly full already.</summary>
        public bool Consume(ItemKind kind)
        {
            if (kind == ItemKind.Food)
            {
                if (Food > 0.95f) return false;
                Food = Mathf.Min(1f, Food + Meal);
            }
            else
            {
                if (Water > 0.95f) return false;
                Water = Mathf.Min(1f, Water + Drink);
            }
            return true;
        }

        /// <summary>Empties the bladder. False if there was no need.</summary>
        public bool GoToToilet()
        {
            if (Toilet < 0.1f) return false;
            Toilet = 0f;
            return true;
        }

        /// <summary>Takes the meters from the host, whose they are.</summary>
        public void Set(float food, float water, float toilet)
        {
            Food = Mathf.Clamp01(food);
            Water = Mathf.Clamp01(water);
            Toilet = Mathf.Clamp01(toilet);
        }

        public void Fill()
        {
            Food = Water = 1f;
            Toilet = 0f;
        }
    }
}
