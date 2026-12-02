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
    /// <summary>Walking, and getting in and out of the car, out in the open. The house has its own tests.</summary>
    public class WalkTests
    {
        WorldStreamer world;
        CarController car;
        CarParts parts;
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
            parts = walker.parts;
            input = Object.FindFirstObjectByType<DriveInput>();

            // Out of the house: the car on the road, and the player a short walk from it.
            car.PlaceOnRoad(world, 0.0);
            var home = world.Shape.BuildingAt(0);
            var feet = new Vector3((float)home.X - 6f, 0.05f, (float)home.Z);
            walker.Stand(feet, Heading(feet, car.transform.position));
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

        // Opens the front door on the near side and walks at its doorway until near enough to get in.
        IEnumerator WalkToCar()
        {
            bool right = car.transform.InverseTransformPoint(walker.transform.position).x > 0f;
            (right ? parts.passengerDoor : parts.driverDoor).Open();
            var spot = car.transform.InverseTransformPoint(walker.exitPoint.position);
            if (right) spot.x = -spot.x;
            float until = Time.time + 20f;
            while (!walker.CanGetIn && Time.time < until)
            {
                walker.Face(Heading(walker.transform.position, car.transform.TransformPoint(spot)));
                walker.SetWalkingInput(Vector2.up, false);
                yield return null;
            }
            walker.SetWalkingInput(Vector2.zero, false);
            Assert.That(walker.CanGetIn, "Should reach the car on foot.");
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
            Assert.That(parts.driverDoor.IsOpen, "Getting out opens the door.");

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
            Assert.That(parts.passengerDoor.IsOpen);
            Assert.That(parts.driverDoor.IsShut);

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

        // Stands the player at a place beside the car, given in the car's space.
        IEnumerator StandBeside(Vector3 local)
        {
            var at = car.transform.TransformPoint(local);
            walker.Stand(at, car.transform.eulerAngles.y);
            walker.StandOnGround();
            walker.SetWalkingInput(Vector2.zero, false);
            yield return Seconds(0.2f);
        }

        static Vector3 Middle(CarPart part) => part.GetComponent<Renderer>().bounds.center;

        [UnityTest]
        public IEnumerator GettingInNeedsAnOpenFrontDoor()
        {
            yield return Load();
            var spot = car.transform.InverseTransformPoint(walker.exitPoint.position);
            yield return StandBeside(spot);
            Assert.That(walker.CanGetIn, Is.False, "The door is shut.");
            parts.rearLeftDoor.Open();
            Assert.That(walker.CanGetIn, Is.False, "The driver can't get in through a back door.");
            parts.driverDoor.Open();
            Assert.That(walker.CanGetIn);
            parts.driverDoor.Close();
            parts.passengerDoor.Open();
            Assert.That(walker.CanGetIn, Is.False, "That door is on the other side.");
            yield return StandBeside(new Vector3(-spot.x, spot.y, spot.z));
            Assert.That(walker.CanGetIn);
        }

        [UnityTest]
        public IEnumerator EveryPartCanBeAimedAtAndOpens()
        {
            yield return Load();
            var places = new (CarPart part, Vector3 from)[]
            {
                (parts.driverDoor, new Vector3(-2.4f, 0f, 0.1f)), (parts.passengerDoor, new Vector3(2.4f, 0f, 0.1f)),
                (parts.rearLeftDoor, new Vector3(-2.4f, 0f, -0.75f)),
                (parts.rearRightDoor, new Vector3(2.4f, 0f, -0.75f)),
                (parts.hood, new Vector3(0f, 0f, 3.5f)), (parts.trunk, new Vector3(0f, 0f, -3.5f)),
            };
            foreach (var (part, from) in places)
            {
                yield return StandBeside(from);
                walker.LookToward(Middle(part));
                Assert.That(walker.AimedPart, Is.EqualTo(part), $"Aiming at {part.name} while shut.");

                var shut = car.transform.InverseTransformPoint(Middle(part));
                part.Open();
                yield return Seconds(part.swingTime + 0.2f);
                var open = car.transform.InverseTransformPoint(Middle(part));
                if (part.kind == CarPart.Kind.Door)
                    Assert.That(Mathf.Abs(open.x), Is.GreaterThan(Mathf.Abs(shut.x) + 0.25f),
                        $"{part.name} should swing out.");
                else
                    Assert.That(open.y, Is.GreaterThan(shut.y + 0.25f), $"{part.name} should lift.");
                walker.LookToward(Middle(part));
                Assert.That(walker.AimedPart, Is.EqualTo(part), $"Aiming at {part.name} while open.");

                part.Close();
                yield return Seconds(part.swingTime + 0.2f);
                Assert.That(part.IsShut);
                Assert.That(Vector3.Distance(car.transform.InverseTransformPoint(Middle(part)), shut),
                    Is.LessThan(0.001f), $"{part.name} should shut where it started.");
            }

            yield return StandBeside(new Vector3(-6f, 0f, 0f));
            walker.LookToward(car.transform.position + Vector3.up * 0.7f);
            Assert.That(walker.AimedPart, Is.Null, "Too far away.");

            foreach (var part in parts.All) part.Open();
            yield return Seconds(0.7f);
            var views = new (string name, Vector3 from)[]
            {
                ("open-front", new Vector3(-3.4f, 0f, 3.2f)), ("open-rear", new Vector3(-3.0f, 0f, -3.6f)),
                ("open-bay", new Vector3(-0.9f, 0f, 3.0f)), ("open-trunk", new Vector3(-0.7f, 0f, -3.4f)),
                ("open-door", new Vector3(-2.2f, 0f, -0.9f)),
            };
            foreach (var (name, from) in views)
            {
                yield return StandBeside(from);
                var target = name == "open-bay" ? parts.hood.transform.position + car.transform.forward * 0.5f
                    : name == "open-trunk" ? parts.trunk.transform.position - car.transform.forward * 0.3f
                    : car.transform.position + Vector3.up * 0.7f;
                walker.LookToward(target);
                yield return null;
                DriveTests.Shot(Shots, name);
            }
        }

        [UnityTest]
        public IEnumerator PartsSwingShutWhenDrivingOff()
        {
            yield return Load();
            foreach (var part in parts.All) part.Open();
            yield return Seconds(0.7f);
            walker.GetIn();
            Assert.That(parts.driverDoor.IsOpen, "Getting in leaves the door open.");
            car.SetDrivingInput(1f, 0f, false);
            yield return Seconds(4f);
            Assert.That(car.SpeedKmh, Is.GreaterThan(parts.shutAboveKmh));
            foreach (var part in parts.All) Assert.That(part.IsShut, $"{part.name} should be shut.");
        }

        [UnityTest]
        public IEnumerator KeyboardOpensAndShutsParts()
        {
            yield return Load();
            var keys = InputSystem.AddDevice<Keyboard>();
            device = keys;

            IEnumerator Tap(Key key)
            {
                InputSystem.QueueStateEvent(keys, new KeyboardState(key));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return Seconds(0.6f);
            }

            yield return StandBeside(new Vector3(0f, 0f, 3.5f));
            walker.LookToward(Middle(parts.hood));
            yield return Tap(Key.E);
            Assert.That(parts.hood.IsOpen, "E should open what's aimed at.");
            walker.LookToward(Middle(parts.hood));
            yield return Tap(Key.E);
            Assert.That(parts.hood.IsOpen, Is.False, "E again should shut it.");

            walker.GetIn();
            yield return Tap(Key.E);
            Assert.That(parts.driverDoor.IsOpen, "E at the wheel opens the driver's door.");
            yield return Tap(Key.E);
            Assert.That(parts.driverDoor.IsOpen, Is.False);
        }

        [UnityTest]
        public IEnumerator FPutsFoodInTheOpenTrunkAndEShutsIt()
        {
            yield return Load();
            var keys = InputSystem.AddDevice<Keyboard>();
            device = keys;

            IEnumerator Tap(Key key)
            {
                InputSystem.QueueStateEvent(keys, new KeyboardState(key));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                yield return Seconds(0.6f);
            }

            yield return StandBeside(new Vector3(0f, 0f, -3.5f));
            walker.LookToward(Middle(parts.trunk));
            yield return Tap(Key.E);
            Assert.That(parts.trunk.IsOpen, "E opens the trunk.");

            walker.TakeInHand(ItemKind.Food);
            walker.LookToward(Middle(parts.trunk));
            yield return Tap(Key.F);
            Assert.That(walker.Held, Is.Null, "F puts what's in the hands into the open trunk.");
            Assert.That(parts.Count(ItemKind.Food), Is.EqualTo(1));
            Assert.That(parts.trunk.IsOpen, "Putting it in leaves the trunk open.");
            Assert.That(walker.OnFoot, "F at the trunk doesn't get into the car.");

            walker.LookToward(Middle(parts.trunk));
            yield return Tap(Key.E);
            Assert.That(parts.trunk.IsOpen, Is.False, "E shuts the trunk with the food still in it.");
            Assert.That(parts.Count(ItemKind.Food), Is.EqualTo(1));

            walker.LookToward(Middle(parts.trunk));
            yield return Tap(Key.F);
            Assert.That(parts.Count(ItemKind.Food), Is.EqualTo(1), "F does nothing at a shut trunk.");
            Assert.That(walker.Held, Is.Null);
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
            Touch(3, TouchPhase.Ended, thumb);
            yield return Seconds(0.5f);

            // CLOSE DOOR, under GET OUT at the top right.
            var door = parts.driverDoor.IsOpen ? parts.driverDoor : parts.passengerDoor;
            door.Close();
            parts.driverDoor.Open();
            float small = h * 0.11f, pad = h * 0.04f;
            float right = safe.xMax - pad - 2f * (small * 1.6f + pad) - small * 1.1f;
            Touch(4, TouchPhase.Began, new Vector2(right, safe.yMax - pad - small - pad * 0.5f - small * 0.5f));
            yield return null;
            yield return null;
            Assert.That(parts.driverDoor.IsOpen, Is.False, "The button should shut the door.");
            Touch(4, TouchPhase.Ended, thumb);
            yield return Seconds(0.5f);

            // On foot, the button above GET IN works the part in the middle of the view.
            yield return StandBeside(new Vector3(0f, 0f, -3.5f));
            walker.LookToward(Middle(parts.trunk));
            Touch(5, TouchPhase.Began, new Vector2(safe.center.x,
                safe.yMin + pad + small * 1.4f + pad * 0.5f + small * 0.7f));
            yield return null;
            yield return null;
            Assert.That(parts.trunk.IsOpen, "The button should open the trunk.");
        }
    }
}
