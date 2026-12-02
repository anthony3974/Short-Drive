using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ShortDrive.Tests
{
    /// <summary>
    /// Plays the Drive scene with an autopilot. Set the SHOTS_DIR environment variable (and run with graphics) to also
    /// save pictures along the way.
    /// </summary>
    public class DriveTests
    {
        WorldStreamer world;
        CarController car;

        // The game starts in the house; these tests start at the wheel, on the road.
        IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            world = Object.FindFirstObjectByType<WorldStreamer>();
            car = world.car;
            car.PlaceOnRoad(world, 0.0);
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();
            world.walker.GetIn();
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
        }

        [TearDown]
        public void Restore() => Time.timeScale = 1f;

        // Steers for a point on the road ahead, in the right-hand lane.
        void Autopilot(float targetKmh)
        {
            var shape = world.Shape;
            double ahead = world.CarWorldZ + 8.0 + Mathf.Abs(car.SpeedKmh) * 0.25;
            var aim = new Vector3((float)(shape.RoadX(ahead) - world.OriginX) + shape.HalfRoad * 0.5f,
                car.transform.position.y, (float)(ahead - world.OriginZ));
            float angle = Vector3.SignedAngle(car.transform.forward, aim - car.transform.position, Vector3.up);
            float throttle = Mathf.Clamp((targetKmh - car.SpeedKmh) * 0.2f, 0f, 1f);
            car.SetDrivingInput(throttle, Mathf.Clamp(angle / 12f, -1f, 1f), false);
        }

        // The ground must never stand above the road, including beside buildings and on bends.
        [Test]
        public void GroundStaysUnderTheRoad()
        {
            foreach (int seed in new[] { 1, 2, 3 })
            {
                var settings = ScriptableObject.CreateInstance<WorldSettings>();
                settings.seed = seed;
                settings.buildingSpacing = 150f;
                var shape = new WorldShape(settings);
                for (double z = -500.0; z < 20000.0; z += 1.5)
                for (int i = -4; i <= 4; i++)
                {
                    double slope = shape.RoadSlope(z);
                    double x = shape.RoadX(z) + i * 0.25 * shape.HalfRoad * Math.Sqrt(1.0 + slope * slope);
                    Assert.That(shape.Height(x, z), Is.EqualTo(shape.RoadHeight(z)).Within(0.02f),
                        $"Seed {seed}, {z:0} m along, {i * 0.25f:0.00} across.");
                }
                Object.DestroyImmediate(settings);
            }
        }

        // A gas station must always be near enough to reach on one tank (45 L, burning 5 L a km), with a margin.
        [Test]
        public void GasStationsAreCloseEnoughToReach()
        {
            foreach (int seed in new[] { 1, 2, 3, 4, 5, 6 })
            {
                var settings = ScriptableObject.CreateInstance<WorldSettings>();
                settings.seed = seed;
                var shape = new WorldShape(settings);
                double last = 0.0;
                for (long k = 1; k < 200; k++)
                {
                    var b = shape.BuildingAt(k);
                    if (b.Kind != WorldShape.BuildingKind.GasStation) continue;
                    double gap = b.Z - last;
                    Assert.That(gap / 1000.0 * 5.0, Is.LessThan(45.0 * 0.6),
                        $"Seed {seed}: {gap:0} m with no gas station before building {k}.");
                    last = b.Z;
                }
                Assert.That(last, Is.GreaterThan(10000.0), $"Seed {seed} has gas stations all along.");
                Assert.That(shape.BuildingAt(0).Kind, Is.EqualTo(WorldShape.BuildingKind.Home));
                Object.DestroyImmediate(settings);
            }
        }

        [UnityTest]
        public IEnumerator EmptyTankStopsTheCarAndAPumpFillsIt()
        {
            yield return Load();
            Assert.That(car.Fuel, Is.EqualTo(car.tankLitres).Within(0.01f), "Starts full.");
            car.SetFuel(0.5f);
            car.SetDrivingInput(1f, 0f, false);
            float start = Time.fixedTime;
            while (!car.OutOfFuel && Time.fixedTime - start < 60f) yield return new WaitForFixedUpdate();
            Assert.That(car.OutOfFuel, "The tank runs dry as the car drives.");
            start = Time.fixedTime;
            while (car.SpeedKmh > 1f && Time.fixedTime - start < 40f) yield return new WaitForFixedUpdate();
            Assert.That(car.SpeedKmh, Is.LessThan(1f), "With no fuel the car comes to a stop.");

            var pump = new GameObject("Pump", typeof(BoxCollider)).AddComponent<FuelPump>();
            pump.transform.position = car.transform.position + car.transform.right * 3f;
            pump.Open();
            yield return null;
            Assert.That(car.Fuel, Is.EqualTo(car.tankLitres).Within(0.01f), "The pump fills the tank.");
            Assert.That(pump.IsOpen, Is.False);
            Object.Destroy(pump.gameObject);
        }

        [UnityTest]
        public IEnumerator EngineNoteRisesWithSpeedAndStopsWithoutFuel()
        {
            yield return Load();
            var sound = car.GetComponent<CarSound>();
            Assert.That(sound, Is.Not.Null);
            yield return new WaitForSeconds(1f);
            float idle = sound.EnginePitch;
            Assert.That(sound.EngineVolume, Is.GreaterThan(0.05f), "Running at the wheel.");

            car.SetDrivingInput(1f, 0f, false);
            float start = Time.fixedTime;
            while (car.SpeedKmh < 60f && Time.fixedTime - start < 30f) yield return new WaitForFixedUpdate();
            yield return new WaitForSeconds(0.5f);
            Assert.That(sound.EnginePitch, Is.GreaterThan(idle + 0.1f), "Revs climb with speed.");

            car.SetFuel(0f);
            yield return new WaitForSeconds(2f);
            Assert.That(sound.EngineVolume, Is.LessThan(0.02f), "No fuel, no engine.");
        }

        [Test]
        public void ShopsStandAlongTheRoad()
        {
            var settings = ScriptableObject.CreateInstance<WorldSettings>();
            var shape = new WorldShape(settings);
            int shops = 0;
            for (long k = 1; k <= 100; k++) if (shape.BuildingAt(k).Kind == WorldShape.BuildingKind.Shop) shops++;
            Assert.That(shops, Is.InRange(15, 50), "About two in five of the plain buildings are shops.");
            Object.DestroyImmediate(settings);
        }

        [Test]
        public void MetersDrainAsYouDriveAndRefillFromFoodAndWater()
        {
            var needs = new Needs();
            Assert.That(needs.Food, Is.EqualTo(1f));
            Assert.That(needs.Consume(ItemKind.Food), Is.False, "Not hungry yet.");
            needs.Drive(15000f);
            Assert.That(needs.Food, Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(needs.Water, Is.EqualTo(0.25f).Within(0.01f));
            Assert.That(needs.Toilet, Is.EqualTo(0.6f).Within(0.01f));
            Assert.That(needs.Consume(ItemKind.Water));
            Assert.That(needs.Water, Is.EqualTo(0.65f).Within(0.01f));
            needs.Drive(1000000f);
            Assert.That(needs.Food, Is.EqualTo(0f), "Nothing goes below empty.");
            Assert.That(needs.NeedsToilet && needs.Hungry && needs.Thirsty);
            Assert.That(needs.GoToToilet());
            Assert.That(needs.Toilet, Is.EqualTo(0f));
            Assert.That(needs.GoToToilet(), Is.False, "No need to go again.");
        }

        [UnityTest]
        public IEnumerator FoodGoesFromTheShelfToTheTrunkAndBack()
        {
            yield return Load();
            var walker = world.walker;
            var parts = car.GetComponent<CarParts>();
            Assert.That(walker.StowPrompt(parts.trunk), Is.Null, "A shut trunk takes nothing.");
            parts.trunk.Open();
            Assert.That(walker.StowPrompt(parts.trunk), Is.Null, "Empty hands, empty trunk: nothing to do.");
            var item = Pickup.Make(car.transform, Vector3.up * 5f, ItemKind.Water, 999, 1, world.materials);
            walker.TakeInHand(ItemKind.Water);
            Object.Destroy(item.gameObject);
            Assert.That(walker.Held, Is.EqualTo(ItemKind.Water));
            Assert.That(walker.TakeInHand(ItemKind.Food), Is.False, "Hands are full.");

            Assert.That(walker.StowPrompt(parts.trunk), Does.Contain("put the bottle of water in the trunk"));
            walker.Stow(parts.trunk);
            Assert.That(walker.Held, Is.Null);
            Assert.That(parts.Count(ItemKind.Water), Is.EqualTo(1), "The bottle is in the trunk.");
            Assert.That(parts.trunk.IsOpen, "Putting something in doesn't shut it.");

            // The use button only opens and shuts it, so it can be closed with the bottle inside.
            walker.Use(parts.trunk);
            Assert.That(parts.trunk.IsOpen, Is.False);
            Assert.That(parts.Count(ItemKind.Water), Is.EqualTo(1), "Shutting it keeps what's inside.");
            Assert.That(walker.StowPrompt(parts.trunk), Is.Null, "And a shut trunk can't be stowed into.");

            walker.Use(parts.trunk);
            Assert.That(parts.trunk.IsOpen);
            Assert.That(walker.StowPrompt(parts.trunk), Does.Contain("take the bottle of water out"));
            walker.Stow(parts.trunk);
            Assert.That(walker.Held, Is.EqualTo(ItemKind.Water), "And can be taken out again.");
            Assert.That(parts.Stored, Is.Empty);
        }

        [UnityTest]
        public IEnumerator AnItemIsOnlyAimedAtWhenLookedAtClosely()
        {
            yield return Load();
            var item = Pickup.Make(car.transform, Vector3.up * 5f, ItemKind.Food, 999, 2, world.materials);
            yield return new WaitForFixedUpdate();
            var at = item.transform.position + Vector3.up * 0.1f;
            Assert.That(item.Hit(new Ray(at + Vector3.back * 2f, Vector3.forward), out _), "Looking straight at it.");
            Assert.That(item.Hit(new Ray(at + Vector3.back * 2f + Vector3.right * 0.5f, Vector3.forward), out _),
                Is.False, "Half a metre to the side is a different thing, such as the car's door.");
            Object.Destroy(item.gameObject);
        }

        [UnityTest]
        public IEnumerator SteeringWheelTurnsWithTheRoadWheels()
        {
            yield return Load();
            var wheel = car.steeringWheel;
            Assert.IsNotNull(wheel, "The car has no steering wheel to turn");
            var rest = wheel.localRotation;
            var mf = wheel.GetComponent<MeshFilter>().sharedMesh;
            // The top of the rim, in the car's space, before and after turning.
            var top = Vector3.ProjectOnPlane(Vector3.up, car.steeringAxis).normalized;
            Vector3 Rim() => wheel.localRotation * Quaternion.Inverse(rest) * top;   // both in the model's space

            car.SetDrivingInput(0.4f, 1f, false);
            for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate();
            yield return null;
            Assert.Greater(car.SteerAngle, 3f, "Steering right should turn the road wheels right");
            Assert.Greater(Rim().x, 0.1f, "A right turn should carry the top of the wheel toward the right (clockwise)");
            float turned = Quaternion.Angle(rest, wheel.localRotation);
            Assert.AreEqual(car.SteerAngle * car.steeringRatio, turned, 1.5f, "The wheel follows the road wheels by the ratio");

            car.SetDrivingInput(0.4f, -1f, false);
            for (int i = 0; i < 200; i++) yield return new WaitForFixedUpdate();
            yield return null;
            Assert.Less(car.SteerAngle, -3f);
            Assert.Less(Rim().x, -0.1f, "A left turn should carry the top of the wheel toward the left");

            car.SetDrivingInput(0.4f, 0f, false);
            for (int i = 0; i < 200; i++) yield return new WaitForFixedUpdate();
            yield return null;
            Assert.Less(Quaternion.Angle(rest, wheel.localRotation), 2f, "Straight ahead, the wheel is back where it started");
        }

        [UnityTest]
        public IEnumerator AcceleratesGently()
        {
            yield return Load();
            Assert.That(Mathf.Abs(car.SpeedKmh), Is.LessThan(2f), "The parked car should stay still.");

            float start = Time.fixedTime;
            while (car.SpeedKmh < 100f && Time.fixedTime - start < 30f)
            {
                car.SetDrivingInput(1f, 0f, false);
                yield return new WaitForFixedUpdate();
            }
            float seconds = Time.fixedTime - start;
            Debug.Log($"0 to 100 km/h: {seconds:0.0} s");
            Assert.That(seconds, Is.InRange(7f, 17f));
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator DrivesFarWithoutLeavingTheRoad()
        {
            yield return Load();
            string shots = Environment.GetEnvironmentVariable("SHOTS_DIR");
            // The first picture of a session comes out dark, before the sky's light is set up: take it twice.
            Shot(shots, "start");
            yield return null;
            Shot(shots, "start");

            Time.timeScale = 4f;
            float worst = 0f, furthestFromMiddle = 0f;
            int shot = 0;
            float started = Time.time;
            while (world.CarWorldZ < 3200.0 && Time.time - started < 300f)
            {
                Autopilot(70f);
                yield return new WaitForFixedUpdate();
                float off = world.Shape.RoadDistance(world.CarWorldX, world.CarWorldZ);
                worst = Mathf.Max(worst, off);
                var at = car.transform.position;
                furthestFromMiddle = Mathf.Max(furthestFromMiddle, Mathf.Max(Mathf.Abs(at.x), Mathf.Abs(at.z)));
                float above = at.y - world.Shape.Height(world.CarWorldX, world.CarWorldZ);
                Assert.That(above, Is.InRange(-0.5f, 2f), $"Car left the ground at {world.CarWorldZ:0} m.");
                Assert.That(car.transform.up.y, Is.GreaterThan(0.8f), $"Car tipped at {world.CarWorldZ:0} m.");
                if (world.CarWorldZ > 600.0 * (shot + 1) - 25.0)
                    Shot(shots, $"drive{++shot}");
            }

            Debug.Log($"Reached {world.CarWorldZ:0} m; furthest from road middle {worst:0.0} m; " +
                      $"furthest from scene middle {furthestFromMiddle:0} m; {world.LandCount} land tiles.");
            Assert.That(world.CarWorldZ, Is.GreaterThanOrEqualTo(3200.0));
            Assert.That(worst, Is.LessThan(world.Shape.HalfRoad), "Autopilot should stay on the road.");
            Assert.That(world.OriginZ, Is.GreaterThan(0.0), "The origin should have shifted.");
            Assert.That(furthestFromMiddle, Is.LessThan(world.originShiftDistance + 5f));
            Assert.That(world.LandCount, Is.LessThan(130), "Old land should be dropped.");

            Object.FindFirstObjectByType<DriveCamera>().Toggle();
            yield return null;
            Shot(shots, "cockpit");
        }

        internal static void Shot(string folder, string name)
        {
            if (string.IsNullOrEmpty(folder) || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var picture = Capture();
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), picture.EncodeToPNG());
            Object.Destroy(picture);
        }

        /// <summary>What the main camera sees right now, at 1920 by 1080.</summary>
        internal static Texture2D Capture()
        {
            var camera = Camera.main;
            var target = new RenderTexture(1920, 1080, 24);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            RenderPipeline.SubmitRenderRequest(camera, request);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var picture = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            RenderTexture.active = previous;
            target.Release();
            Object.Destroy(target);
            return picture;
        }
    }
}
