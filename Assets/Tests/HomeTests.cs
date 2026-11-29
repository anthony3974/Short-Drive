using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ShortDrive.Tests
{
    /// <summary>
    /// The house: starting inside it, its doors, and driving out of the garage. Places are given in the floor plan's
    /// metres, X from the front wall away from the road and Y from the garage end toward the bedroom end.
    /// </summary>
    public class HomeTests
    {
        WorldStreamer world;
        CarController car;
        CarParts parts;
        Walker walker;
        Home home;

        static string Shots => Environment.GetEnvironmentVariable("SHOTS_DIR");

        [TearDown]
        public void Restore() => Time.timeScale = 1f;

        IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            world = Object.FindFirstObjectByType<WorldStreamer>();
            car = world.car;
            walker = world.walker;
            parts = walker.parts;
            home = world.Home;
            walker.SetWalkingInput(Vector2.zero, false);
            yield return Seconds(1.5f);
        }

        static IEnumerator Seconds(float seconds)
        {
            float until = Time.fixedTime + seconds;
            while (Time.fixedTime < until) yield return new WaitForFixedUpdate();
        }

        Vector3 Feet => home.Plan(walker.transform.position);
        Vector3 CarAt => home.Plan(car.transform.position);

        // Walks straight at a place in the plan until there, or until it's clearly not getting there.
        IEnumerator Walk(float x, float y, float patience = 6f)
        {
            float until = Time.time + patience;
            while (Vector2.Distance(Feet, new Vector2(x, y)) > 0.12f && Time.time < until)
            {
                var to = home.Point(x, y) - walker.transform.position;
                walker.Face(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                walker.SetWalkingInput(Vector2.up * Mathf.Min(1f, Vector2.Distance(Feet, new Vector2(x, y)) * 3f),
                    false);
                yield return null;
            }
            walker.SetWalkingInput(Vector2.zero, false);
        }

        void AssertAt(float x, float y, string why) =>
            Assert.That(Vector2.Distance(Feet, new Vector2(x, y)), Is.LessThan(0.2f), $"{why} Stopped at {Feet}.");

        IEnumerator Put(float x, float y)
        {
            walker.Stand(home.Point(x, y, y > Home.GarageEnd ? Home.FloorHeight + 0.05f : 0.05f), 0f);
            yield return Seconds(0.2f);
        }

        static Vector3 Middle(Openable thing) => thing is HouseDoor door
            ? door.transform.TransformPoint(door.GetComponent<BoxCollider>().center)
            : thing.GetComponent<Renderer>().bounds.center;

        // Looks at something and opens or shuts it, as the E key would.
        IEnumerator Use(Openable thing, Vector3? at = null)
        {
            walker.LookToward(at ?? Middle(thing));
            yield return null;
            Assert.That(walker.AimedPart, Is.EqualTo(thing), $"Looking at {thing.name} from {Feet}.");
            Assert.That(walker.AimedPart.Toggle(), $"{thing.name} should move.");
            yield return Seconds(thing is HouseDoor door ? door.moveTime + 0.3f : 0.7f);
        }

        [UnityTest]
        public IEnumerator StartsInTheLivingRoom()
        {
            yield return Load();
            Assert.That(walker.OnFoot);
            Assert.That(Feet.x, Is.InRange(0.5f, 6.3f));
            Assert.That(Feet.y, Is.InRange(5f, 9.1f));
            Assert.That(Feet.z, Is.EqualTo(Home.FloorHeight).Within(0.08f), "Should stand on the floor.");
            Assert.That(car.Parked && car.Frozen, "The waiting car should be held still.");
            Assert.That(Vector2.Distance(CarAt, new Vector2(3.4f, 1.7f)), Is.LessThan(0.3f), "The car is in the garage.");
            Assert.That(car.transform.up.y, Is.GreaterThan(0.99f));
            Assert.That(Vector3.Angle(car.transform.forward, -home.transform.right), Is.LessThan(2f),
                "The car should face the road.");
            foreach (var door in home.Doors) Assert.That(door.IsShut, $"{door.name} starts shut.");
            Assert.That(Vector3.Distance(Camera.main.transform.position, walker.EyePosition), Is.LessThan(0.05f));
        }

        [UnityTest]
        public IEnumerator EveryRoomIsReachedThroughItsDoor()
        {
            yield return Load();
            var ways = new (HouseDoor door, Vector2 from, Vector2 to)[]
            {
                (home.frontDoor, new Vector2(1.5f, 8.45f), new Vector2(-1.5f, 8.35f)),
                (home.bathroomDoor, new Vector2(1.3f, 8.5f), new Vector2(1.3f, 10.6f)),
                (home.bedroomDoor, new Vector2(3.2f, 8.5f), new Vector2(3.2f, 10.6f)),
                (home.garageSideDoor, new Vector2(4.95f, 5.7f), new Vector2(4.95f, 3.8f)),
            };
            foreach (var (door, from, to) in ways)
            {
                yield return Put(from.x, from.y);
                yield return Walk(to.x, to.y, 2f);
                Assert.That(Vector2.Distance(Feet, to), Is.GreaterThan(0.6f), $"{door.name} is shut.");

                yield return Put(from.x, from.y);
                yield return Use(door);
                yield return Walk(to.x, to.y);
                AssertAt(to.x, to.y, $"Should get through the {door.name}.");
                // Back again, and shut it behind.
                yield return Walk(from.x, from.y);
                AssertAt(from.x, from.y, $"Should come back through the {door.name}.");
                door.Close();
                yield return Seconds(door.moveTime + 0.3f);
                Assert.That(door.IsShut);
                Assert.That(door.GetComponent<BoxCollider>().isTrigger, Is.False, "A shut door is solid.");
            }
        }

        [UnityTest]
        public IEnumerator ADoorDoesNotTrapWhoeverStandsInIt()
        {
            yield return Load();
            var door = home.frontDoor;
            door.Open();
            yield return Seconds(1f);
            yield return Put(0.2f, 8.3f);
            door.Close();
            yield return Seconds(1f);
            Assert.That(door.GetComponent<BoxCollider>().isTrigger, "Not solid while someone is in the way.");
            yield return Walk(1.5f, 8.4f);
            AssertAt(1.5f, 8.4f, "Should walk out of the doorway.");
            yield return Seconds(0.3f);
            Assert.That(door.GetComponent<BoxCollider>().isTrigger, Is.False);
        }

        [UnityTest]
        public IEnumerator WallsHideTheCar()
        {
            yield return Load();
            yield return Put(3.3f, 5.15f);
            walker.LookToward(Middle(parts.driverDoor));
            yield return null;
            Assert.That(walker.AimedPart, Is.Null, "The wall is in the way.");
        }

        [UnityTest]
        public IEnumerator WalksRoundTheCarToTheShelves()
        {
            yield return Load();
            home.garageSideDoor.Open();
            yield return Seconds(1f);
            yield return Put(4.95f, 5.7f);
            foreach (var (x, y) in new[] { (4.95f, 3.5f), (6.15f, 3.2f), (6.15f, -0.2f), (3.4f, -0.5f) })
            {
                yield return Walk(x, y);
                AssertAt(x, y, "Should get round the back of the car.");
            }
            yield return Walk(3.4f, -1.5f, 1.5f);
            Assert.That(Feet.y, Is.GreaterThan(-1.05f + Walker.BodyRadius - 0.1f), "The shelves are solid.");
        }

        [UnityTest]
        public IEnumerator GarageDoorStopsTheCarAndWaitsForIt()
        {
            yield return Load();
            walker.GetIn();
            car.SetDrivingInput(0.4f, 0f, false);
            yield return Seconds(4f);
            Assert.That(CarAt.x - 2.25f, Is.GreaterThan(-0.1f), "The shut door should stop the car.");

            home.garageDoor.Open();
            yield return Seconds(2.2f);
            car.Place(home.Point(0.3f, 1.7f, 0.1f), home.CarRotation);
            car.SetDrivingInput(0f, 0f, true);
            yield return Seconds(1f);
            Assert.That(home.garageDoor.Toggle(), Is.False, "It mustn't shut on the car.");
            Assert.That(home.garageDoor.IsOpen);

            car.Place(home.CarPosition, home.CarRotation);
            yield return Seconds(1f);
            Assert.That(home.garageDoor.Toggle());
            yield return Seconds(2.2f);
            Assert.That(home.garageDoor.IsShut);
        }

        [UnityTest]
        public IEnumerator GetsOutInsideTheGarage()
        {
            yield return Load();
            walker.GetIn();
            yield return Seconds(0.5f);
            Assert.That(walker.TryGetOut());
            Assert.That(Feet.y, Is.InRange(2.6f, 3.9f), "Out of the driver's side, still in the garage.");

            // Parked against the living room wall, the driver's side would be through it.
            walker.GetIn();
            car.Place(home.Point(3.4f, 3.65f, 0.1f), home.CarRotation);
            car.SetDrivingInput(0f, 0f, true);
            yield return Seconds(0.5f);
            Assert.That(walker.TryGetOut());
            Assert.That(Feet.y, Is.LessThan(Home.GarageEnd), "Mustn't step out through the wall.");
        }

        [UnityTest]
        public IEnumerator LeavesTheHouseAndDrivesAway()
        {
            yield return Load();
            Shot("home-start");
            yield return Walk(4.95f, 5.7f);
            yield return Use(home.garageSideDoor);
            Shot("home-to-garage");
            yield return Walk(4.95f, 3.5f);
            yield return Walk(2.4f, 3.6f);
            AssertAt(2.4f, 3.6f, "Should walk along the car.");
            yield return Use(home.garageDoor, home.Point(0.1f, 3.0f, 1.2f));
            yield return Walk(3.7f, 3.4f);
            yield return Use(parts.driverDoor);
            var spot = home.Plan(walker.exitPoint.position);
            yield return Walk(spot.x, spot.y);
            Assert.That(walker.CanGetIn, $"Should be able to get in from {Feet}.");
            walker.GetIn();
            parts.driverDoor.Close();
            yield return Seconds(1f);
            Shot("home-chase-garage");

            int shot = 0;
            float until = Time.time + 30f;
            while (CarAt.x > -6f && Time.time < until)
            {
                car.SetDrivingInput(car.SpeedKmh < 9f ? 0.3f : 0f, 0f, false);
                yield return new WaitForFixedUpdate();
                if (shot == 0 && CarAt.x < 0.5f)
                {
                    shot++;
                    Shot("home-chase-leaving");
                }
            }
            Assert.That(CarAt.x, Is.LessThanOrEqualTo(-6f), "Should drive straight out of the garage.");
            Assert.That(CarAt.y, Is.EqualTo(1.7f).Within(0.4f));
            yield return null;
            Assert.That(home.Contains(Camera.main.transform.position), Is.False,
                "The chase camera should follow the car out.");
            Shot("home-chase-driveway");

            // Right, into the near lane.
            var shape = world.Shape;
            until = Time.time + 30f;
            while (world.CarWorldZ < 45.0 && Time.time < until)
            {
                double ahead = world.CarWorldZ + 6.0;
                var aim = new Vector3((float)(shape.RoadX(ahead) - world.OriginX) + shape.HalfRoad * 0.5f,
                    car.transform.position.y, (float)(ahead - world.OriginZ));
                float angle = Vector3.SignedAngle(car.transform.forward, aim - car.transform.position, Vector3.up);
                car.SetDrivingInput(car.SpeedKmh < 18f ? 0.4f : 0f, Mathf.Clamp(angle / 20f, -1f, 1f), false);
                yield return new WaitForFixedUpdate();
                Assert.That(car.transform.up.y, Is.GreaterThan(0.95f));
            }
            Assert.That(world.CarWorldZ, Is.GreaterThanOrEqualTo(45.0), "Should get onto the road.");
            Assert.That(shape.RoadDistance(world.CarWorldX, world.CarWorldZ), Is.LessThan(shape.HalfRoad));
            Assert.That(Vector3.Angle(car.transform.forward, Vector3.forward), Is.LessThan(20f));
            Shot("home-chase-road");
        }

        // Changing a world setting while playing builds everything again.
        [UnityTest]
        public IEnumerator RebuildingTheWorldKeepsEveryoneAtHome()
        {
            yield return Load();
            var old = home;
            typeof(WorldSettings).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(world.settings, null);
            yield return Seconds(1.5f);
            home = world.Home;
            Assert.That(home, Is.Not.EqualTo(old));
            Assert.That(old == null, "The old house should be gone.");
            Assert.That(Object.FindObjectsByType<Home>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Vector2.Distance(CarAt, new Vector2(3.4f, 1.7f)), Is.LessThan(0.3f));
            Assert.That(car.Frozen);
            Assert.That(Feet.z, Is.EqualTo(Home.FloorHeight).Within(0.08f), "Still standing on the floor.");
        }

        // Pictures of the house, for looking over by eye.
        [UnityTest]
        public IEnumerator Pictures()
        {
            if (string.IsNullOrEmpty(Shots)) Assert.Ignore("Set SHOTS_DIR to save pictures.");
            yield return Load();
            var camera = Camera.main;
            // The first picture of a session comes out dark, before the sky's light is set up.
            Shot("view-start");
            yield return null;

            IEnumerator Eyes(string name, Vector2 from, Vector3 to)
            {
                yield return Put(from.x, from.y);
                walker.LookToward(home.Point(to.x, to.y, to.z));
                yield return null;
                yield return null;
                Shot(name);
            }

            // From anywhere, not through the player's eyes. The camera is moved just before the picture is taken.
            IEnumerator From(string name, Vector3 from, Vector3 to, float lens = 55f, Vector3? up = null)
            {
                yield return null;
                camera.fieldOfView = lens;
                camera.transform.position = home.Point(from.x, from.y, from.z);
                camera.transform.LookAt(home.Point(to.x, to.y, to.z), up ?? Vector3.up);
                Shot(name);
            }

            yield return Eyes("view-start", new Vector2(2.55f, 7.75f), new Vector3(4.95f, 4.6f, 1.2f));

            yield return From("outside-front", new Vector3(-13f, 12.5f, 3.2f), new Vector3(2f, 4.6f, 1.4f));
            yield return From("outside-road", new Vector3(-16f, -5f, 2.2f), new Vector3(2f, 4f, 1.6f));
            yield return From("outside-back", new Vector3(15f, 18f, 5f), new Vector3(3f, 5.5f, 1.2f));
            yield return From("outside-end", new Vector3(-3.5f, -13f, 2.6f), new Vector3(2.5f, 0f, 1.8f));
            yield return From("driveway", new Vector3(-19f, 11f, 11f), new Vector3(-3f, 3f, 0f), 50f);
            home.garageDoor.Open();
            home.frontDoor.Open();
            yield return Seconds(2.2f);
            yield return From("outside-open", new Vector3(-10f, -2.5f, 1.9f), new Vector3(2f, 2.5f, 1.2f));

            foreach (var door in home.Doors) door.Open();
            yield return Seconds(2.2f);
            var roof = home.GetComponentsInChildren<Renderer>().Where(r => r.name.StartsWith("Roof")).ToList();
            roof.ForEach(r => r.enabled = false);
            yield return From("plan", new Vector3(0.2f, 5f, 19f), new Vector3(0.2f, 5f, 0f), 48f,
                home.transform.right);
            yield return From("cutaway", new Vector3(-7.5f, 12f, 11f), new Vector3(3.4f, 5f, 0f), 50f);
            roof.ForEach(r => r.enabled = true);

            yield return Eyes("room-living", new Vector2(5.6f, 9f), new Vector3(1.2f, 5.6f, 0.6f));
            yield return Eyes("room-kitchen", new Vector2(1.6f, 8.6f), new Vector3(6.2f, 6f, 0.9f));
            yield return Eyes("room-bedroom", new Vector2(2.75f, 9.95f), new Vector3(5.8f, 11.9f, 0.5f));
            yield return Eyes("room-bathroom", new Vector2(1.85f, 10.2f), new Vector3(0.7f, 11.5f, 0.5f));
            yield return Eyes("room-garage", new Vector2(5.9f, 4.0f), new Vector3(1.5f, 0.6f, 0.7f));
            yield return Eyes("room-shelves", new Vector2(0.7f, 1.0f), new Vector3(4.5f, -1.4f, 0.9f));

            foreach (var door in home.Doors) door.Close();
            yield return Seconds(2.2f);
            yield return Eyes("room-doors-shut", new Vector2(4.4f, 7.9f), new Vector3(1.4f, 8.8f, 1.1f));
        }

        static void Shot(string name) => DriveTests.Shot(Shots, name);
    }
}
