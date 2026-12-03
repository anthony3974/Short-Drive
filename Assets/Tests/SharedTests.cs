using System;
using System.Collections;
using System.Collections.Generic;
using Mirror;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ShortDrive.Tests
{
    /// <summary>
    /// Two phones in one car: seeing the other player, the car moving smoothly on the other phone, and the seats. One test
    /// can't be both phones, so each plays one side and is told what the other would say by hand. Tools/test-together.sh
    /// plays real copies of the game against each other.
    /// </summary>
    public class SharedTests
    {
        WorldStreamer world;
        CarController car;
        CarParts parts;
        Walker walker;
        DriveCamera view;
        Companion companion;
        InputSettings.BackgroundBehavior background;
        InputSettings.EditorInputBehaviorInPlayMode editorInput;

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
        public void CleanUp()
        {
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            Time.timeScale = 1f;
            Together.Pretend = null;
            Together.PendingSeed = null;
            if (Together.Exists) Object.DestroyImmediate(Together.Instance.gameObject);
        }

        static double Now => Time.realtimeSinceStartupAsDouble;

        // ------------------------------------------------------------------ playing back what was heard

        // What a phone hears: twenty reports a second, each arriving between 20 and 70 ms late, and some after later ones.
        static List<(double arrives, double sent, double z)> Sent(int seed, double speed, double seconds)
        {
            var random = new System.Random(seed);
            var all = new List<(double, double, double)>();
            for (int k = 0; k * 0.05 < seconds; k++)
            {
                double sent = k * 0.05;
                all.Add((sent + 0.02 + random.NextDouble() * 0.05, sent, speed * sent));
            }
            all.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            return all;
        }

        [Test]
        public void ACarOnLateReportsIsStillShownMovingSteadily()
        {
            const double speed = 25.0;
            var line = new Timeline();
            var heard = Sent(7, speed, 6.0);
            int next = 0;
            double before = double.NaN;
            int frames = 0;
            for (double now = 0.0; now < 6.5; now += 1.0 / 60.0)
            {
                while (next < heard.Count && heard[next].arrives <= now)
                {
                    var (arrives, sent, z) = heard[next++];
                    line.Add(sent, arrives, new Motion { z = z, velocity = new Vector3(0f, 0f, (float)speed), rotation = Quaternion.identity });
                }
                if (!line.TryGet(now, out var shown)) continue;
                if (now > 1.5 && now < 5.5)
                {
                    frames++;
                    // Never backwards, and each frame about as far as the car goes in a frame.
                    double step = shown.z - before;
                    Assert.That(step, Is.EqualTo(speed / 60.0).Within(speed / 60.0 * 0.2), $"at {now:0.000}");
                    // And where it would be, a moment late (no later than the delay and the quickest report).
                    Assert.That(shown.z, Is.EqualTo(speed * (now - 0.02 - line.delay)).Within(1.5), $"at {now:0.000}");
                }
                before = shown.z;
            }
            Assert.That(frames, Is.GreaterThan(200));
        }

        [Test]
        public void ACarWhoseReportsStopIsCarriedOnABitAndThenHeld()
        {
            var line = new Timeline();
            for (int k = 0; k <= 20; k++)
                line.Add(k * 0.05, k * 0.05 + 0.03, new Motion { z = 20.0 * k * 0.05, velocity = new Vector3(0f, 0f, 20f), rotation = Quaternion.identity });
            double before = double.MinValue, last = 0;
            for (double now = 1.0; now < 4.0; now += 1.0 / 60.0)
            {
                line.TryGet(now, out var shown);
                Assert.That(shown.z, Is.GreaterThanOrEqualTo(before), "never goes back");
                before = last = shown.z;
            }
            // Where it was last heard, plus a quarter second at its speed, and no more.
            Assert.That(last, Is.EqualTo(20.0 * 1.0 + 20.0 * line.carryOn).Within(0.01));
        }

        [Test]
        public void OldAndRepeatedReportsAreIgnored()
        {
            var line = new Timeline();
            Motion At(double z) => new() { z = z, rotation = Quaternion.identity };
            line.Add(1.00, 1.02, At(10));
            line.Add(1.05, 1.07, At(11));
            line.Add(1.05, 1.08, At(99));    // the same report again
            line.Add(1.02, 1.09, At(77));    // one that was overtaken
            Assert.That(line.Count, Is.EqualTo(2));
            Assert.That(line.Latest.z, Is.EqualTo(11).Within(0.001));
        }

        [Test]
        public void ReportsKeepTheirNumbersThroughTheNetworkWriter()
        {
            var player = new PlayerMessage
            {
                sent = 12.5, x = 12345678.123, z = -87654321.5, y = 3.25f, yaw = 91f, pitch = -20f,
                velocity = new Vector3(1f, 0f, 2f), seat = 2,
            };
            var car = new CarMessage
            {
                sent = 99.0, x = 4e6, z = -3e6, y = 1.5f, rotation = Quaternion.Euler(1f, 120f, 2f),
                velocity = new Vector3(0f, 0f, 30f), steer = 12f, throttle = -1f, fuel = 31.5f, odometer = 8123.5f,
                parked = true, open = 0b100101, food = 0.6f, water = 0.4f, toilet = 0.2f, doors = 0b10101,
                drawers = new long[] { 12345678901L, -5L }, stored = new byte[] { 0, 1, 1 },
            };
            using var writer = NetworkWriterPool.Get();
            writer.Write(player);
            writer.Write(car);
            writer.Write(new PartMessage { part = 5, open = true });
            using var reader = NetworkReaderPool.Get(writer.ToArraySegment());
            var p = reader.Read<PlayerMessage>();
            var c = reader.Read<CarMessage>();
            var part = reader.Read<PartMessage>();
            Assert.That(p.x, Is.EqualTo(player.x));
            Assert.That(p.z, Is.EqualTo(player.z));
            Assert.That(p, Is.EqualTo(player));
            Assert.That(c.x, Is.EqualTo(car.x));
            Assert.That(c.rotation, Is.EqualTo(car.rotation));
            Assert.That(c.velocity, Is.EqualTo(car.velocity));
            Assert.That((c.steer, c.throttle, c.fuel, c.odometer, c.parked, c.open),
                Is.EqualTo((car.steer, car.throttle, car.fuel, car.odometer, car.parked, car.open)));
            Assert.That((c.food, c.water, c.toilet, c.doors), Is.EqualTo((car.food, car.water, car.toilet, car.doors)));
            Assert.That(c.drawers, Is.EqualTo(car.drawers));
            Assert.That(c.stored, Is.EqualTo(car.stored));
            Assert.That(part.part, Is.EqualTo(5));
            Assert.That(part.open, Is.True);

            using var more = NetworkWriterPool.Get();
            more.Write(new AskMessage { id = 7, act = (byte)Act.TakeItem, a = 123456789012L, b = 4, kind = 1 });
            more.Write(new AnswerMessage { id = 7, act = 3, ok = true, kind = 1, amount = 12.5f });
            more.Write(new TakenMessage { all = true, buildings = new long[] { 0, 5, -3 }, spots = new[] { 1, 2, 3 } });
            using var back = NetworkReaderPool.Get(more.ToArraySegment());
            var ask = back.Read<AskMessage>();
            var answer = back.Read<AnswerMessage>();
            var taken = back.Read<TakenMessage>();
            Assert.That((ask.id, ask.act, ask.a, ask.b, ask.kind), Is.EqualTo((7, (byte)Act.TakeItem, 123456789012L, 4, (byte)1)));
            Assert.That((answer.id, answer.ok, answer.kind, answer.amount), Is.EqualTo((7, true, (byte)1, 12.5f)));
            Assert.That(taken.all);
            Assert.That(taken.buildings, Is.EqualTo(new long[] { 0, 5, -3 }));
            Assert.That(taken.spots, Is.EqualTo(new[] { 1, 2, 3 }));
        }

        // ------------------------------------------------------------------ in the scene

        IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            world = Object.FindFirstObjectByType<WorldStreamer>();
            car = world.car;
            walker = world.walker;
            parts = walker.parts;
            view = Object.FindFirstObjectByType<DriveCamera>();
            companion = Object.FindFirstObjectByType<Companion>();
            Assert.That(companion, Is.Not.Null, "The scene has the companion.");

            // Out of the house: the car on the road, and the player a short walk from it.
            car.PlaceOnRoad(world, 0.0);
            var home = world.Shape.BuildingAt(0);
            var feet = new Vector3((float)home.X - 6f, 0.05f, (float)home.Z);
            walker.Stand(feet, Mathf.Atan2(car.transform.position.x - feet.x, car.transform.position.z - feet.z) * Mathf.Rad2Deg);
            yield return Seconds(1.5f);
        }

        static IEnumerator Seconds(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        // The other phone's report, twenty times a second for a while: what it says is worked out from how long it has been.
        IEnumerator Hear(float seconds, Func<float, PlayerMessage> person, Func<float, CarMessage> theCar = null)
        {
            double start = Now, next = start;
            while (Now < start + seconds)
            {
                if (Now >= next)
                {
                    float t = (float)(Now - start);
                    var p = person(t);
                    p.sent = Now;
                    Companion.Heard(p);
                    if (theCar != null)
                    {
                        var c = theCar(t);
                        c.sent = Now;
                        Companion.Heard(c);
                    }
                    next += 0.05;
                }
                yield return null;
            }
        }

        double CarX => world.OriginX + car.transform.position.x;
        double CarZ => world.OriginZ + car.transform.position.z;

        CarMessage CarAt(double x, double z, float speed = 0f, ushort open = 0, bool parked = true) => new()
        {
            x = x, z = z, y = car.transform.position.y, rotation = Quaternion.identity, velocity = new Vector3(0f, 0f, speed),
            fuel = 30f, odometer = 500f, parked = parked, open = open, food = 1f, water = 1f,
        };

        PlayerMessage Standing(double x, double z, float yaw = 0f, Vector3 velocity = default) => new()
        {
            x = x, z = z, y = world.Shape.Height(x, z) + 0.05f, yaw = yaw, velocity = velocity, seat = (byte)Seat.None,
        };

        [UnityTest]
        public IEnumerator APhoneThatJoinsArrivesBesideTheHostAndSeesThemWalk()
        {
            yield return Load();
            // The host is far from home, so the land round them has to be built, and the scene's middle moved.
            double hx = 2500, hz = 1800;
            Together.Pretend = Role.Guest;
            yield return Hear(1.5f, t => Standing(hx, hz + 3.0 * t, 0f, new Vector3(0f, 0f, 3f)),
                t => CarAt(CarX, CarZ));

            Assert.That(companion.Arrivals, Is.EqualTo(1), "Arrived once.");
            Assert.That(world.HasLand(hx, hz), "The land where the host is has been built.");
            double mx = world.OriginX + walker.transform.position.x, mz = world.OriginZ + walker.transform.position.z;
            Assert.That(Math.Abs(mx - hx), Is.LessThan(3.0), "Beside the host.");
            Assert.That(Math.Abs(mz - hz), Is.LessThan(8.0), "Beside the host.");
            Assert.That(walker.OnFoot);
            Assert.That(world.OriginX, Is.Not.EqualTo(0.0), "The scene's middle moved to be near them.");

            Assert.That(companion.PeerHere);
            var body = companion.PeerBody;
            Assert.That(body.gameObject.activeSelf);
            // They walk on: the body is where they were a tenth of a second ago, near enough.
            double bz = world.OriginZ + body.transform.position.z, bx = world.OriginX + body.transform.position.x;
            Assert.That(bx, Is.EqualTo(hx).Within(0.2));
            Assert.That(bz, Is.EqualTo(hz + 3.0 * (1.5 - 0.12)).Within(0.8));
        }

        [UnityTest]
        public IEnumerator APhoneThatJoinsAHostInTheCarArrivesBesideTheCar()
        {
            yield return Load();
            Together.Pretend = Role.Guest;
            double cx = -3200, cz = 2600;
            float y = world.Shape.Height(cx, cz) + 0.3f;
            var driving = new PlayerMessage { x = cx, z = cz, y = y, seat = (byte)Seat.Driver };
            var message = CarAt(cx, cz, 0f, 0, false);
            message.y = y;
            yield return Hear(0.6f, t => driving, t => message);

            Assert.That(companion.Arrivals, Is.EqualTo(1));
            Assert.That(walker.OnFoot);
            Assert.That(Vector3.Distance(walker.transform.position, car.transform.TransformPoint(walker.PassengerSpot)),
                Is.LessThan(1.5f), "Out on the passenger's side.");
            Assert.That(world.HasLand(cx, cz), "Land is built round the car.");
            Assert.That(CarX, Is.EqualTo(cx).Within(0.2), "The car is where the host's is.");
            Assert.That(companion.PeerBody.transform.parent, Is.SameAs(car.transform), "The host is at the wheel.");
        }

        [UnityTest]
        public IEnumerator TheCarIsShownMovingSteadilyOnTheOtherPhone()
        {
            yield return Load();
            Together.Pretend = Role.Guest;
            double x0 = CarX, z0 = CarZ;
            float food = walker.Needs.Food;
            // The host's car has been driven a long way already.
            yield return Hear(0.5f, t => Standing(x0 - 6, z0), t => CarAt(x0, z0));
            Assert.That(car.Remote, "The car is only shown.");

            int count = 0;
            double sum = 0, worst = 0, windowZ = CarZ;
            float windowStart = Time.realtimeSinceStartup, spun = 0f;
            var wheel = car.wheelMeshes[0].rotation;
            double start = Now, next = start;
            while (Now < start + 3.0)
            {
                if (Now >= next)
                {
                    float t = (float)(Now - start);
                    var person = Standing(x0 - 6, z0);
                    person.sent = Now;
                    Companion.Heard(person);
                    var message = CarAt(x0, z0 + 25.0 * t, 25f, 0, false);
                    message.sent = Now;
                    message.steer = 10f;
                    message.throttle = 1f;
                    message.odometer = 500f + 25f * t;
                    message.food = message.water = 1f;
                    Companion.Heard(message);
                    next += 0.05;
                }
                yield return null;
                float span = Time.realtimeSinceStartup - windowStart;
                if (span >= 0.05f && Now > start + 1.0)
                {
                    double shown = (CarZ - windowZ) / span;
                    double error = Math.Abs(shown - 25.0) / 25.0;
                    sum += error;
                    worst = Math.Max(worst, error);
                    count++;
                }
                if (span >= 0.05f)
                {
                    windowStart = Time.realtimeSinceStartup;
                    windowZ = CarZ;
                }
                spun = Math.Max(spun, Quaternion.Angle(wheel, car.wheelMeshes[2].rotation));
            }
            Assert.That(count, Is.GreaterThan(20));
            Assert.That(sum / count, Is.LessThan(0.08), "Moves at the speed it was told, on average.");
            Assert.That(worst, Is.LessThan(0.3), "And never in jumps.");
            Assert.That(car.SpeedKmh, Is.EqualTo(90f).Within(2f));
            Assert.That(car.SteerAngle, Is.EqualTo(10f).Within(0.01f), "The steering is shown.");
            Assert.That(car.wheelMeshes[0].rotation, Is.Not.EqualTo(car.wheelMeshes[2].rotation), "The front wheels are turned.");
            Assert.That(spun, Is.GreaterThan(1f), "The wheels roll.");
            Assert.That(car.Frozen, Is.False);
            Assert.That(car.Fuel, Is.EqualTo(30f).Within(0.01f), "The fuel is the host's.");
            Assert.That(car.GetComponent<CarSound>().EngineVolume, Is.GreaterThan(0.05f), "The engine is heard.");
            Assert.That(walker.Needs.Food, Is.EqualTo(food).Within(0.02f), "Joining a long drive doesn't use up the meters.");
        }

        [UnityTest]
        public IEnumerator APassengerGetsInBesideTheHostAndOutAgain()
        {
            yield return Load();
            Together.Pretend = Role.Guest;
            double x0 = CarX, z0 = CarZ;
            var spot = car.transform.TransformPoint(walker.PassengerSpot);
            walker.Stand(spot, 90f);
            // The host is driving the car (stopped for now), and nothing is open.
            PlayerMessage Host() => new() { x = x0, z = z0, y = car.transform.position.y, seat = (byte)Seat.Driver };
            yield return Hear(0.5f, t => Host(), t => CarAt(x0, z0, 0f, 0, false));
            Assert.That(companion.PeerSeat, Is.EqualTo(Seat.Driver));
            Assert.That(walker.CanGetIn, Is.False, "The door is shut.");

            // Opening the door is asked of the host; nothing moves here until it says so.
            walker.Operate(parts.passengerDoor, true);
            yield return null;
            Assert.That(parts.passengerDoor.IsOpen, Is.False);
            yield return Hear(0.3f, t => Host(), t => CarAt(x0, z0, 0f, 1 << 1, false));
            Assert.That(parts.passengerDoor.IsOpen, "The host opened it.");
            Assert.That(walker.CanGetIn);

            walker.GetIn();
            Assert.That(walker.Seat, Is.EqualTo(Seat.Passenger));
            Assert.That(car.Parked, Is.False, "Getting in doesn't take the wheel.");
            var mine = companion.Mine();
            Assert.That(mine.seat, Is.EqualTo((byte)Seat.Passenger));
            Assert.That(mine.x, Is.EqualTo(CarX).Within(0.01));
            Assert.That(mine.z, Is.EqualTo(CarZ).Within(0.01));

            // Seen from the seat, which mirrors the driver's.
            view.DriverView = true;
            yield return null;
            yield return null;
            var eyes = car.transform.InverseTransformPoint(view.driverEyes.position);
            eyes.x = -eyes.x;
            Assert.That(Vector3.Distance(view.transform.position, car.transform.TransformPoint(eyes)), Is.LessThan(0.01f));

            // The host in the other seat, at the wheel.
            var host = companion.PeerBody;
            Assert.That(host.transform.parent, Is.SameAs(car.transform));
            Assert.That(Vector3.Distance(host.transform.localPosition, companion.EyesInCar(Seat.Driver)), Is.LessThan(0.01f));

            // Not while it moves.
            yield return Hear(0.3f, t => Host(), t => CarAt(x0, z0, 10f, 1 << 1, false));
            Assert.That(walker.CanGetOut, Is.False);
            Assert.That(walker.TryGetOut(), Is.False);
            Assert.That(walker.Seat, Is.EqualTo(Seat.Passenger));

            yield return Hear(0.3f, t => Host(), t => CarAt(x0, z0, 0f, 1 << 1, false));
            Assert.That(walker.TryGetOut(), Is.True);
            Assert.That(walker.OnFoot);
            Assert.That(car.Parked, Is.False, "A passenger getting out doesn't stop the driver.");
            Assert.That(Vector3.Distance(walker.transform.position, car.transform.TransformPoint(walker.PassengerSpot)),
                Is.LessThan(1.5f), "On their own side.");
            Assert.That(companion.Mine().seat, Is.EqualTo((byte)Seat.None));
        }

        [UnityTest]
        public IEnumerator TheHostSeesTheOtherPlayerOnFootAndInTheSeat()
        {
            yield return Load();
            Together.Pretend = Role.Host;
            double x0 = CarX, z0 = CarZ;
            yield return Hear(0.8f, t => Standing(x0 - 10, z0 + 3, 90f));
            Assert.That(companion.PeerHere);
            Assert.That(car.Remote, Is.False, "The host's car is the host's own.");
            var body = companion.PeerBody;
            Assert.That(body.gameObject.activeSelf);
            Assert.That(world.OriginX + body.transform.position.x, Is.EqualTo(x0 - 10).Within(0.1));
            Assert.That(world.OriginZ + body.transform.position.z, Is.EqualTo(z0 + 3).Within(0.1));
            Assert.That(body.transform.eulerAngles.y, Is.EqualTo(90f).Within(1f), "Facing where they face.");

            // They get in the passenger's seat.
            var inSeat = new PlayerMessage { x = x0, z = z0, y = car.transform.position.y, seat = (byte)Seat.Passenger, yaw = 40f };
            yield return Hear(0.5f, t => inSeat);
            Assert.That(companion.PeerSeat, Is.EqualTo(Seat.Passenger));
            Assert.That(body.transform.parent, Is.SameAs(car.transform));
            Assert.That(Vector3.Distance(body.transform.localPosition, companion.EyesInCar(Seat.Passenger)), Is.LessThan(0.01f));
            Assert.That(companion.EyesInCar(Seat.Passenger).x, Is.EqualTo(-companion.EyesInCar(Seat.Driver).x).Within(0.001f));

            // They ask for their door, and it opens; they ask again at speed, and it doesn't.
            Companion.Heard(new PartMessage { part = 1, open = true });
            Assert.That(parts.passengerDoor.IsOpen);
            Companion.Heard(new PartMessage { part = 1, open = false });
            Assert.That(parts.passengerDoor.IsOpen, Is.False);
            // (The car was parked, and held still; let go of it, and push it along.)
            car.TakeWheel();
            yield return null;
            car.Body.linearVelocity = new Vector3(0f, 0f, 10f);
            Companion.Heard(new PartMessage { part = 0, open = true });
            Assert.That(parts.driverDoor.IsOpen, Is.False, "Nothing opens on a moving car.");
            Companion.Heard(new PartMessage { part = 99, open = true });

            // What the host tells them about the car.
            parts.trunk.Open();
            var told = companion.CarNow();
            Assert.That(told.open, Is.EqualTo((ushort)(1 << 5)));
            Assert.That(told.x, Is.EqualTo(CarX).Within(0.01));
            Assert.That(told.velocity.z, Is.EqualTo(10f).Within(0.5f));
        }

        [UnityTest]
        public IEnumerator WhenTheHostIsLostAPassengerTakesTheWheel()
        {
            yield return Load();
            Together.Pretend = Role.Guest;
            double x0 = CarX, z0 = CarZ;
            yield return Hear(0.5f, t => Standing(x0 - 6, z0), t => CarAt(x0, z0, 5f, 0, true));
            Assert.That(car.Remote);
            walker.Sit(Seat.Passenger);
            Assert.That(walker.Seat, Is.EqualTo(Seat.Passenger));

            Together.Pretend = null;
            yield return null;
            yield return null;
            Assert.That(car.Remote, Is.False, "The car is this phone's own again.");
            Assert.That(walker.Seat, Is.EqualTo(Seat.Driver), "Moved over to the wheel.");
            Assert.That(car.Parked, Is.False);
            Assert.That(car.Body.isKinematic, Is.False, "With physics, and carrying on at the speed it had.");
            Assert.That(companion.PeerHere, Is.False);
        }
    }
}
