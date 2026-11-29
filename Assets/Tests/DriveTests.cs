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
            var camera = Camera.main;
            var target = new RenderTexture(1920, 1080, 24);
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            RenderPipeline.SubmitRenderRequest(camera, request);
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var picture = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            RenderTexture.active = previous;
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), picture.EncodeToPNG());
            Object.Destroy(picture);
            target.Release();
            Object.Destroy(target);
        }
    }
}
