using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ShortDrive.Tests
{
    /// <summary>The other player's body, the cartoon figure: that it is made, stands where it should, and moves as they do.</summary>
    public class PersonBodyTests
    {
        PersonBody body;

        static string Shots => Environment.GetEnvironmentVariable("SHOTS_DIR");

        [TearDown]
        public void CleanUp()
        {
            if (body != null) Object.Destroy(body.gameObject);
        }

        PersonBody Make() => PersonBody.Make(null, new Color(0.30f, 0.55f, 0.85f));

        static Transform Bone(PersonBody body, string name) =>
            body.GetComponentsInChildren<Transform>(true).First(t => t.name == name);

        /// <summary>Moves a body along for some seconds, one report a frame, the way the companion does.</summary>
        IEnumerator Go(Vector3 from, Vector3 velocity, float seconds, float yaw = 0f)
        {
            float t = 0f;
            while (t < seconds)
            {
                body.Stand(from + velocity * t, yaw, 0f);
                yield return null;
                t += Time.deltaTime;
            }
        }

        [UnityTest]
        public IEnumerator TheBodyIsTheFigureStandingOnTheGround()
        {
            body = Make();
            var feet = new Vector3(10f, 4f, -3f);
            body.Stand(feet, 90f, 0f);
            yield return null;

            var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
            Assert.That(skin, Is.Not.Null, "The figure is there.");
            Assert.That(skin.sharedMaterials.Length, Is.EqualTo(2), "A body and eyes.");
            Assert.That(body.GetComponentsInChildren<Collider>().Length, Is.Zero, "Nothing solid.");
            Assert.That(body.transform.position, Is.EqualTo(feet + Vector3.up * PersonBody.HeadHeight));
            Assert.That(body.transform.eulerAngles.y, Is.EqualTo(90f).Within(0.01f));
            // The soles are on the ground, and the figure is as tall as a person's head height says.
            Assert.That(skin.bounds.min.y, Is.EqualTo(feet.y).Within(0.15f), "Feet on the ground.");
            Assert.That(skin.bounds.max.y, Is.EqualTo(feet.y + 1.9f).Within(0.2f), "Tall enough.");
            Assert.That(body.Doing, Is.EqualTo("Idle"));
            // The body takes the colour, and the eyes are left alone.
            Assert.That(skin.sharedMaterials[0].color.b, Is.EqualTo(0.85f).Within(0.01f));
            Assert.That(skin.sharedMaterials[1].color.r, Is.GreaterThan(0.9f));
        }

        [UnityTest]
        public IEnumerator ItWalksAndRunsAsFastAsTheyMove()
        {
            body = Make();
            var start = new Vector3(0f, 1f, 0f);
            yield return Go(start, Vector3.zero, 0.4f);
            Assert.That(body.Doing, Is.EqualTo("Idle"), "Standing still.");

            yield return Go(start, Vector3.forward * 3f, 0.8f);
            Assert.That(body.Doing, Is.EqualTo("Walk"), "At walking speed, 3 m/s.");

            yield return Go(start, Vector3.forward * 6f, 0.8f);
            Assert.That(body.Doing, Is.EqualTo("Run"), "At running speed, 6 m/s.");

            yield return Go(start, Vector3.zero, 0.8f);
            Assert.That(body.Doing, Is.EqualTo("Idle"), "Stopped again.");
        }

        [UnityTest]
        public IEnumerator AJumpInPlaceIsNotARun()
        {
            // The scene's middle moving shifts every position at once: that is not them running.
            body = Make();
            yield return Go(Vector3.zero, Vector3.zero, 0.3f);
            body.Stand(new Vector3(900f, 0f, 0f), 0f, 0f);
            yield return null;
            body.Stand(new Vector3(900f, 0f, 0f), 0f, 0f);
            yield return null;
            Assert.That(body.Doing, Is.EqualTo("Idle"));
        }

        [UnityTest]
        public IEnumerator InTheSeatsTheyLowerTheirHandsOrHoldTheWheel()
        {
            body = Make();
            var car = new GameObject("Car").transform;
            car.position = new Vector3(5f, 0f, 5f);
            car.rotation = Quaternion.Euler(0f, 30f, 0f);
            try
            {
                var wheel = new Vector3(-0.38f, 1.12f, -0.08f);
                body.SitIn(car, wheel, 0f, 0f);
                yield return Seconds(0.6f);
                Assert.That(body.transform.parent, Is.SameAs(car));
                Assert.That(body.transform.localPosition, Is.EqualTo(wheel));
                Assert.That(body.Doing, Is.EqualTo("SitDrive"), "Driver's side, hands on the wheel.");

                body.SitIn(car, new Vector3(0.38f, 1.12f, -0.08f), 20f, 5f);
                yield return Seconds(0.6f);
                Assert.That(body.Doing, Is.EqualTo("Sit"), "The other seat, hands in the lap.");

                // Getting out: back to standing in the world, with no car above it.
                body.Stand(new Vector3(2f, 0f, 2f), 0f, 0f);
                yield return Seconds(0.6f);
                Assert.That(body.transform.parent, Is.Null);
                Assert.That(body.Doing, Is.EqualTo("Idle"));
            }
            finally
            {
                Object.Destroy(car.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator TheHeadTurnsToWhereTheyLook()
        {
            body = Make();
            var head = Bone(body, "Head");
            body.Stand(Vector3.zero, 0f, 0f);
            yield return null;
            var level = head.rotation;
            body.Stand(Vector3.zero, 0f, 40f);
            yield return null;
            Assert.That(Quaternion.Angle(level, head.rotation), Is.EqualTo(40f).Within(6f), "Looking down 40 degrees.");
            Assert.That(Quaternion.Angle(Bone(body, "Spine").rotation, level), Is.LessThan(10f), "The body stays upright.");
        }

        static IEnumerator Seconds(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        // Pictures of the figure, for looking over by eye: standing, walking, running, and in both seats of the car.
        [UnityTest]
        public IEnumerator Pictures()
        {
            if (string.IsNullOrEmpty(Shots)) Assert.Ignore("Set SHOTS_DIR to save pictures.");
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            var world = Object.FindFirstObjectByType<WorldStreamer>();
            var car = world.car;
            var companion = Object.FindFirstObjectByType<Companion>();
            car.PlaceOnRoad(world, 0.0);
            var home = world.Shape.BuildingAt(0);
            world.walker.Stand(new Vector3((float)home.X - 30f, 0.05f, (float)home.Z), 0f);
            yield return Seconds(1.5f);
            var camera = Camera.main;

            Vector3 Ground(Vector3 p)
            {
                if (Physics.Raycast(p + Vector3.up * 20f, Vector3.down, out var hit, 60f)) p.y = hit.point.y;
                else p.y = car.transform.position.y - 0.4f;
                return p;
            }

            void Look(Vector3 from, Vector3 at, float lens = 40f)
            {
                camera.fieldOfView = lens;
                camera.transform.position = from;
                camera.transform.LookAt(at);
            }

            body = Make();
            var c = car.transform;
            // Standing in the open beside the car, facing a camera that is 4 m in front.
            var spot = Ground(c.TransformPoint(-6f, 0f, 6f));
            body.Stand(spot, 0f, 0f);
            yield return Seconds(0.5f);
            yield return null;
            Look(spot + Vector3.forward * 4.5f + Vector3.up * 1.2f, spot + Vector3.up * 0.8f);
            DriveTests.Shot(Shots, "person-stand-front");
            yield return null;
            Look(spot + Vector3.right * 4.5f + Vector3.up * 1.2f, spot + Vector3.up * 0.8f);
            DriveTests.Shot(Shots, "person-stand-side");

            // Walking, and running, across the camera's view.
            foreach (var (name, speed) in new[] { ("person-walk", 3f), ("person-run", 6f) })
            {
                var from = Ground(c.TransformPoint(-6f, 0f, 6f));
                float t = 0f;
                while (t < 1.0f)
                {
                    body.Stand(from + Vector3.right * (speed * t), 90f, 0f);
                    yield return null;
                    t += Time.deltaTime;
                }
                var now = from + Vector3.right * (speed * t);
                body.Stand(now, 90f, 0f);
                Look(now + Vector3.back * 4.5f + Vector3.up * 1.2f, now + Vector3.up * 0.8f);
                DriveTests.Shot(Shots, name);
                yield return null;
            }

            // In the car: the driver, and the one in the other seat.
            var driver = body;
            driver.SitIn(c, companion.EyesInCar(Seat.Driver), 0f, 0f);
            body = PersonBody.Make(null, new Color(0.9f, 0.45f, 0.3f));
            body.SitIn(c, companion.EyesInCar(Seat.Passenger), 25f, 0f);
            yield return Seconds(0.6f);
            yield return null;
            Look(c.TransformPoint(-3.4f, 1.5f, 0.3f), c.TransformPoint(0f, 0.95f, 0f), 42f);
            DriveTests.Shot(Shots, "person-car-left");
            yield return null;
            Look(c.TransformPoint(0f, 1.6f, 4.2f), c.TransformPoint(0f, 0.95f, 0f), 42f);
            DriveTests.Shot(Shots, "person-car-front");
            yield return null;
            Look(c.TransformPoint(3.4f, 1.5f, 0.3f), c.TransformPoint(0f, 0.95f, 0f), 42f);
            DriveTests.Shot(Shots, "person-car-right");
            Object.Destroy(driver.gameObject);
        }
    }
}
