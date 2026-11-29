using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace ShortDrive.Tests
{
    /// <summary>Starting at home on foot, walking, and getting in and out of the car.</summary>
    public class WalkTests
    {
        WorldStreamer world;
        CarController car;
        Walker walker;
        DriveInput input;
        InputDevice device;
        InputSettings.BackgroundBehavior background;
        InputSettings.EditorInputBehaviorInPlayMode editorInput;

        static string Shots => Environment.GetEnvironmentVariable("SHOTS_DIR");

        [SetUp]
        public void ListenWithoutFocus()
        {
            background = InputSystem.settings.backgroundBehavior;
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        }

        [TearDown]
        public void Restore()
        {
            Time.timeScale = 1f;
            if (device != null) InputSystem.RemoveDevice(device);
            device = null;
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
        }

        IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            world = Object.FindFirstObjectByType<WorldStreamer>();
            car = world.car;
            walker = world.walker;
            input = Object.FindFirstObjectByType<DriveInput>();
            yield return Seconds(1.5f);
        }

        static IEnumerator Seconds(float seconds)
        {
            float until = Time.fixedTime + seconds;
            while (Time.fixedTime < until) yield return new WaitForFixedUpdate();
        }

        static float Heading(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

        float GroundUnderWalker()
        {
            var at = walker.transform.position;
            return world.Shape.Height(world.OriginX + at.x, world.OriginZ + at.z);
        }

        // Walks straight at the driver's door until near enough to get in.
        IEnumerator WalkToCar()
        {
            float until = Time.time + 20f;
            while (!walker.CanGetIn && Time.time < until)
            {
                walker.Face(Heading(walker.transform.position, walker.exitPoint.position));
                walker.SetWalkingInput(Vector2.up, false);
                yield return null;
            }
            walker.SetWalkingInput(Vector2.zero, false);
            Assert.That(walker.CanGetIn, "Should reach the car on foot.");
        }

        [UnityTest]
        public IEnumerator StartsOnFootByHome()
        {
            yield return Load();
            Assert.That(walker.OnFoot);
            Assert.That(car.Parked && car.Frozen, "The waiting car should be held still.");
            Assert.That(walker.CanGetIn, Is.False, "The car is a short walk away.");
            var home = world.Shape.BuildingAt(0);
            var at = walker.transform.position;
            Assert.That(Vector2.Distance(new Vector2(at.x, at.z), new Vector2((float)home.X, (float)home.Z)),
                Is.LessThan(8f));
            Assert.That(at.y - GroundUnderWalker(), Is.InRange(-0.05f, 0.2f));
            var camera = Camera.main.transform;
            Assert.That(Vector3.Distance(camera.position, walker.EyePosition), Is.LessThan(0.05f));
            Assert.That(Vector3.Angle(camera.forward, car.transform.position - camera.position), Is.LessThan(20f),
                "Should start looking at the car.");
            DriveTests.Shot(Shots, "walk-start");
            yield return null;
            DriveTests.Shot(Shots, "walk-start");
        }

        [UnityTest]
        public IEnumerator WalksToTheCarDrivesAndGetsOut()
        {
            yield return Load();
            var parked = car.transform.position;
            yield return WalkToCar();
            Assert.That(Vector3.Distance(car.transform.position, parked), Is.LessThan(0.001f));
            DriveTests.Shot(Shots, "walk-at-car");

            walker.GetIn();
            car.SetDrivingInput(1f, 0f, false);
            yield return Seconds(4f);
            Assert.That(car.SpeedKmh, Is.GreaterThan(30f));
            Assert.That(walker.TryGetOut(), Is.False, "No getting out at speed.");
            Assert.That(walker.OnFoot, Is.False);

            car.SetDrivingInput(0f, 0f, true);
            float until = Time.time + 15f;
            while (!walker.CanGetOut && Time.time < until) yield return new WaitForFixedUpdate();
            Assert.That(walker.TryGetOut(), "Should get out once stopped.");
            var side = car.transform.InverseTransformPoint(walker.transform.position);
            Assert.That(side.x, Is.LessThan(-1f), "Should step out of the driver's side, on the left.");

            // Pushing the pedal does nothing to a parked car.
            car.SetDrivingInput(1f, 0f, false);
            yield return Seconds(4f);
            Assert.That(car.Frozen);
            parked = car.transform.position;
            yield return Seconds(2f);
            Assert.That(Vector3.Distance(car.transform.position, parked), Is.LessThan(0.001f));
            Assert.That(walker.transform.position.y - GroundUnderWalker(), Is.InRange(-0.05f, 0.3f));
            Assert.That(walker.CanGetIn);
            walker.Face(Heading(walker.transform.position, car.transform.position));
            yield return null;
            DriveTests.Shot(Shots, "walk-got-out");

            walker.GetIn();
            yield return Seconds(3f);
            Assert.That(car.Frozen, Is.False);
            Assert.That(car.SpeedKmh, Is.GreaterThan(10f), "Should drive off again.");
        }

        [UnityTest]
        public IEnumerator StepsOutElsewhereWhenTheDoorIsBlocked()
        {
            yield return Load();
            walker.GetIn();
            yield return Seconds(1f);

            GameObject Block(Vector3 local)
            {
                var wall = new GameObject("Blocker");
                wall.AddComponent<BoxCollider>().size = new Vector3(1f, 3f, 1f);
                wall.transform.position = car.transform.TransformPoint(local);
                return wall;
            }

            Block(new Vector3(-1.58f, 0.5f, 0f));
            Physics.SyncTransforms();
            Assert.That(walker.TryGetOut());
            Assert.That(car.transform.InverseTransformPoint(walker.transform.position).x, Is.GreaterThan(1f),
                "Should use the other door.");

            walker.GetIn();
            Block(new Vector3(1.58f, 0.5f, 0f));
            Block(new Vector3(0f, 0.5f, -3f));
            Block(new Vector3(0f, 0.5f, 3f));
            Physics.SyncTransforms();
            Assert.That(walker.TryGetOut(), Is.False, "Nowhere to stand.");
            Assert.That(walker.OnFoot, Is.False);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator ParkedCarWaitsWhileThePlayerWalksFarAway()
        {
            yield return Load();
            var carX = world.CarWorldX;
            var carZ = world.CarWorldZ;
            float carY = car.transform.position.y;

            // Along the left lane, away from the parked car, past the first move of the world.
            IEnumerator WalkTo(double goal)
            {
                float until = Time.time + 400f;
                while (Math.Abs(world.OriginZ + walker.transform.position.z - goal) > 3.0 && Time.time < until)
                {
                    double z = world.OriginZ + walker.transform.position.z;
                    double ahead = z + Math.Sign(goal - z) * Math.Min(8.0, Math.Abs(goal - z));
                    var aim = new Vector3((float)(world.Shape.RoadX(ahead) - 2.0 - world.OriginX), 0f,
                        (float)(ahead - world.OriginZ));
                    walker.Face(Heading(walker.transform.position, aim));
                    walker.SetWalkingInput(Vector2.up, true);
                    yield return null;
                    Assert.That(walker.transform.position.y - GroundUnderWalker(), Is.InRange(-0.5f, 1f),
                        $"Left the ground {z:0} m along.");
                }
                walker.SetWalkingInput(Vector2.zero, false);
                Assert.That(world.OriginZ + walker.transform.position.z, Is.EqualTo(goal).Within(4.0));
            }

            Time.timeScale = 8f;
            yield return WalkTo(1200.0);
            Assert.That(world.OriginZ, Is.GreaterThan(0.0), "The world should have moved back.");
            Assert.That(world.HasLand(carX, carZ), Is.False, "The land round the car should be unloaded.");
            Assert.That(world.CarWorldX, Is.EqualTo(carX).Within(0.01));
            Assert.That(world.CarWorldZ, Is.EqualTo(carZ).Within(0.01));
            Assert.That(car.transform.position.y, Is.EqualTo(carY).Within(0.001f));

            yield return WalkTo(carZ);
            Time.timeScale = 1f;
            Assert.That(world.HasLand(carX, carZ));
            Assert.That(world.CarWorldZ, Is.EqualTo(carZ).Within(0.01));
            yield return WalkToCar();
            walker.GetIn();
            car.SetDrivingInput(1f, 0f, false);
            yield return Seconds(3f);
            Assert.That(car.SpeedKmh, Is.GreaterThan(10f));
            Assert.That(car.transform.position.y, Is.EqualTo(carY).Within(0.5f));
        }

        [UnityTest]
        public IEnumerator KeyboardWalksAndGetsInAndOut()
        {
            yield return Load();
            var keys = InputSystem.AddDevice<Keyboard>();
            device = keys;
            var from = walker.transform.position;

            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W));
            yield return Seconds(1f);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return null;
            Assert.That(Vector3.Distance(from, walker.transform.position), Is.InRange(2f, 4f));

            yield return WalkToCar();
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.F));
            yield return null;
            yield return null;
            Assert.That(walker.OnFoot, Is.False, "F should get in.");
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Seconds(1f);

            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.F));
            yield return null;
            yield return null;
            Assert.That(walker.OnFoot, "F should get out.");
        }

        [UnityTest]
        public IEnumerator TouchWalksLooksAndGetsIn()
        {
            yield return Load();
            var screen = InputSystem.AddDevice<Touchscreen>();
            device = screen;
            float w = Screen.width, h = Screen.height;

            void Touch(int id, TouchPhase phase, Vector2 position, Vector2 delta = default) =>
                InputSystem.QueueStateEvent(screen,
                    new TouchState { touchId = id, phase = phase, position = position, delta = delta });

            // A drag up on the left walks forward.
            var thumb = new Vector2(w * 0.2f, h * 0.3f);
            Touch(1, TouchPhase.Began, thumb);
            yield return null;
            var from = walker.transform.position;
            Touch(1, TouchPhase.Moved, thumb + Vector2.up * h * 0.12f);
            yield return Seconds(1f);
            Assert.That(input.Move.y, Is.EqualTo(1f).Within(0.01f));
            Assert.That(input.Run, Is.False);
            Assert.That(Vector3.Distance(from, walker.transform.position), Is.InRange(2f, 4f));
            Touch(1, TouchPhase.Moved, thumb + Vector2.up * h * 0.3f);
            yield return null;
            yield return null;
            Assert.That(input.Run, "A long drag runs.");
            Touch(1, TouchPhase.Ended, thumb + Vector2.up * h * 0.3f);
            yield return null;
            yield return null;
            Assert.That(input.Move, Is.EqualTo(Vector2.zero));

            // A drag on the right looks round without walking.
            walker.Face(0f);
            var finger = new Vector2(w * 0.7f, h * 0.5f);
            Touch(2, TouchPhase.Began, finger);
            yield return null;
            Touch(2, TouchPhase.Moved, finger + Vector2.right * h * 0.2f, Vector2.right * h * 0.2f);
            yield return null;
            yield return null;
            Touch(2, TouchPhase.Ended, finger + Vector2.right * h * 0.2f);
            yield return null;
            Assert.That(walker.Look.eulerAngles.y, Is.EqualTo(30f).Within(1f));

            // The GET IN button, bottom middle.
            walker.SetWalkingInput(Vector2.zero, false);
            yield return WalkToCar();
            var safe = Screen.safeArea;
            Touch(3, TouchPhase.Began,
                new Vector2(safe.center.x, safe.yMin + h * 0.04f + h * 0.11f * 0.7f));
            yield return null;
            yield return null;
            Assert.That(walker.OnFoot, Is.False, "The button should get in.");
            Assert.That(input.Throttle, Is.EqualTo(0f));
        }
    }
}
