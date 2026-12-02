using System.Collections;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// A part for a phone to play on its own, for Tools/test-together.sh: with no one at the controls, walk about, get in and
    /// out of the car and drive it, while the other copy of the game does its part, and write down what each one saw.
    /// Chosen on the command line with <c>-together-script stroll|lead|ride</c>.
    /// <list type="bullet">
    /// <item><c>stroll</c>: both walk about in the open, each watching the other.</item>
    /// <item><c>lead</c> (the host): walk to the car, get in, wait for the other to get in beside, drive, stop and get out.</item>
    /// <item><c>ride</c> (the other phone): get in beside the host, ride, and get out once the host has.</item>
    /// </list>
    /// </summary>
    public static class TogetherScript
    {
        static bool ok;

        static Companion C => Companion.Current;

        public static IEnumerator Run(Together together, string script, bool host)
        {
            yield return null;
            while (C == null || C.world == null || C.world.Shape == null) yield return null;
            // A phone's pace, so the smoothness of what's shown means something.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            // The host starts in the open, with the car on the road; the other phone arrives wherever the host is.
            if (host) GoOutside();

            switch (script)
            {
                case "stroll": yield return Stroll(together, host); break;
                case "lead": yield return Lead(together); break;
                case "ride": yield return Ride(together); break;
            }
        }

        static float Heading(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

        static void GoOutside()
        {
            var world = C.world;
            var home = world.Shape.BuildingAt(0);
            C.car.PlaceOnRoad(world, 0.0);
            var feet = new Vector3((float)(home.X - world.OriginX) - 6f,
                world.Shape.Height(home.X - 6.0, home.Z) + 0.05f, (float)(home.Z - world.OriginZ));
            C.walker.Stand(feet, Heading(feet, C.car.transform.position));
        }

        static IEnumerator Until(System.Func<bool> done, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            ok = false;
            while (Time.realtimeSinceStartup < until)
            {
                if (done())
                {
                    ok = true;
                    yield break;
                }
                yield return null;
            }
        }

        static IEnumerator Wait(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        // Both walk, each in their own direction, and then stand still while the other's last steps arrive.
        static IEnumerator Stroll(Together together, bool host)
        {
            yield return Until(() => C.PeerHere && (host || C.Arrivals > 0), 40f);
            together.Notes["met"] = ok ? "yes" : "no";
            yield return Wait(2f);
            var walker = C.walker;
            float heading = walker.Yaw + (host ? 25f : -25f);
            walker.Face(heading);
            walker.SetWalkingInput(Vector2.up, false);
            yield return Wait(3f);
            walker.Face(heading + 80f);
            yield return Wait(2f);
            walker.SetWalkingInput(Vector2.zero, false);
            yield return Wait(4f);
        }

        // To the nearer front door, opened, and in range of getting in.
        static IEnumerator WalkToDoor(float seconds)
        {
            var walker = C.walker;
            var car = C.car;
            var parts = car.GetComponent<CarParts>();
            bool right = car.transform.InverseTransformPoint(walker.transform.position).x > 0f;
            var door = right ? parts.passengerDoor : parts.driverDoor;
            var spot = right ? walker.PassengerSpot : walker.DriverSpot;
            walker.Operate(door, true);
            float until = Time.realtimeSinceStartup + seconds;
            while (!walker.CanGetIn && Time.realtimeSinceStartup < until)
            {
                walker.Face(Heading(walker.transform.position, car.transform.TransformPoint(spot)));
                walker.SetWalkingInput(Vector2.up, false);
                yield return null;
            }
            walker.SetWalkingInput(Vector2.zero, false);
            ok = walker.CanGetIn;
        }

        static IEnumerator Lead(Together together)
        {
            yield return Until(() => C.PeerHere, 40f);
            together.Notes["met"] = ok ? "yes" : "no";
            yield return WalkToDoor(30f);
            together.Notes["atDoor"] = ok ? "yes" : "no";
            C.walker.GetIn();

            // Wait for the other to get in beside.
            yield return Until(() => C.PeerSeat == Seat.Passenger, 60f);
            together.Notes["boarded"] = ok ? "yes" : "no";
            yield return Wait(1f);

            var car = C.car;
            car.SetDrivingInput(1f, 0f, false);
            yield return Wait(5f);
            car.SetDrivingInput(1f, 0.3f, false);
            yield return Wait(2f);
            car.SetDrivingInput(1f, 0f, false);
            yield return Wait(2f);
            together.Notes["topSpeedKmh"] = car.SpeedKmh.ToString("0");

            // Brake to a stop, then hold the car.
            car.SetDrivingInput(-1f, 0f, false);
            yield return Until(() => car.SpeedKmh < 3f, 20f);
            car.SetDrivingInput(0f, 0f, true);
            yield return Wait(1.5f);
            together.Notes["stopped"] = ok ? "yes" : "no";
            together.Notes["out"] = C.walker.TryGetOut() ? "yes" : "no";

            yield return Until(() => C.PeerSeat == Seat.None, 20f);
            together.Notes["otherOut"] = ok ? "yes" : "no";
            yield return Wait(4f);
        }

        static IEnumerator Ride(Together together)
        {
            yield return Until(() => C.Arrivals > 0 && C.PeerHere, 60f);
            together.Notes["met"] = ok ? "yes" : "no";
            yield return Wait(1f);
            yield return WalkToDoor(40f);
            together.Notes["atDoor"] = ok ? "yes" : "no";
            C.walker.GetIn();
            together.Notes["seated"] = C.walker.Seat.ToString();

            // Ride, and measure how steadily the car is shown while it's driven. Every short while the car's movement as drawn
            // is set beside the speed the host reports: a car shown in steps would be way off, now too slow and now too fast.
            int count = 0;
            double sum = 0, worst = 0;
            float windowStart = Time.realtimeSinceStartup;
            double x0 = C.world.CarWorldX, z0 = C.world.CarWorldZ;
            bool drove = false, openAtSpeed = false;
            float until = Time.realtimeSinceStartup + 60f;
            while (Time.realtimeSinceStartup < until)
            {
                if (C.PeerSeat == Seat.Driver) drove = true;
                else if (drove) break;
                // Nothing stays open on a car at speed, and the guest's car shows it.
                if (C.car.SpeedKmh > 20f && C.car.GetComponent<CarParts>().passengerDoor.IsOpen) openAtSpeed = true;

                float span = Time.realtimeSinceStartup - windowStart;
                if (span >= 0.05f)
                {
                    double x = C.world.CarWorldX, z = C.world.CarWorldZ;
                    double shown = System.Math.Sqrt((x - x0) * (x - x0) + (z - z0) * (z - z0)) / span;
                    float told = C.car.Velocity.magnitude;
                    if (told > 8f)
                    {
                        double error = System.Math.Abs(shown - told) / told;
                        sum += error;
                        worst = System.Math.Max(worst, error);
                        count++;
                    }
                    windowStart = Time.realtimeSinceStartup;
                    x0 = x;
                    z0 = z;
                }
                yield return null;
            }
            together.Notes["shownWindows"] = count.ToString();
            together.Notes["shownAvgError"] = count > 0 ? (sum / count).ToString("0.000") : "none";
            together.Notes["shownWorstError"] = worst.ToString("0.000");
            together.Notes["doorOpenAtSpeed"] = openAtSpeed ? "yes" : "no";

            // The host stopped and got out; now the passenger does.
            yield return Wait(1f);
            together.Notes["out"] = C.walker.TryGetOut() ? "yes" : "no";
            together.Notes["seatAfter"] = C.walker.Seat.ToString();
            yield return Wait(4f);
        }
    }
}
