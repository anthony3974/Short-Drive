using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ShortDrive.Tests
{
    /// <summary>
    /// The things both players share, which the host decides: taking an item, the trunk, eating, the pump, the toilet, the
    /// doors of the house and the tills. One side is played at a time: as the guest, whose requests are caught and answered by
    /// hand, and as the host, who is asked by hand and whose answers are caught.
    /// </summary>
    public class SharedWorldTests
    {
        WorldStreamer world;
        CarController car;
        CarParts parts;
        Walker walker;
        Companion companion;
        InputSettings.BackgroundBehavior background;
        InputSettings.EditorInputBehaviorInPlayMode editorInput;
        readonly List<AskMessage> asked = new();
        readonly List<AnswerMessage> answered = new();

        [SetUp]
        public void ListenWithoutFocus()
        {
            background = InputSystem.settings.backgroundBehavior;
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            asked.Clear();
            answered.Clear();
            Shared.Forget();
            Shared.Sender = ask => asked.Add(ask);
            Shared.Replier = answer => answered.Add(answer);
        }

        [TearDown]
        public void CleanUp()
        {
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            Together.Pretend = null;
            Together.PendingSeed = null;
            Shared.Sender = null;
            Shared.Replier = null;
            Shared.Forget();
            Register.Out.Clear();
            if (Together.Exists) Object.DestroyImmediate(Together.Instance.gameObject);
        }

        IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            world = Object.FindFirstObjectByType<WorldStreamer>();
            car = world.car;
            walker = world.walker;
            parts = walker.parts;
            companion = Object.FindFirstObjectByType<Companion>();
            car.PlaceOnRoad(world, 0.0);
            var home = world.Shape.BuildingAt(0);
            walker.Stand(new Vector3((float)home.X - 6f, 0.05f, (float)home.Z), 90f);
            yield return null;
            yield return null;
        }

        Pickup Item(ItemKind kind, long building, int spot) =>
            Pickup.Make(car.transform, Vector3.up * 5f, kind, building, spot, world.materials);

        // The host's answer, as the guest would hear it.
        static void Answer(AskMessage ask, bool ok, byte kind = 0, float amount = 0f) =>
            Shared.Heard(new AnswerMessage { id = ask.id, act = ask.act, ok = ok, kind = kind, amount = amount });

        [UnityTest]
        public IEnumerator TheOtherPlayerAsksTheHostForAnItemAndGetsItWhenTheHostSaysSo()
        {
            yield return Load();
            Together.Pretend = Role.Guest;
            var item = Item(ItemKind.Water, 9001, 1);
            walker.Use(item);
            yield return null;

            Assert.That(asked, Has.Count.EqualTo(1));
            Assert.That(((Act)asked[0].act, asked[0].a, asked[0].b, (ItemKind)asked[0].kind),
                Is.EqualTo((Act.TakeItem, 9001L, 1, ItemKind.Water)));
            Assert.That(walker.Held, Is.Null, "Nothing in the hands until the host says so.");
            Assert.That(item != null, "And it's still on the shelf.");

            Answer(asked[0], true);
            yield return null;
            Assert.That(walker.Held, Is.EqualTo(ItemKind.Water));
            Assert.That(item == null, "Gone from the shelf.");
            Assert.That(Pickup.IsTaken(9001, 1));
        }

        [UnityTest]
        public IEnumerator IfTheHostSaysSomeoneGotItFirstTheHandsStayEmpty()
        {
            yield return Load();
            Together.Pretend = Role.Guest;
            var item = Item(ItemKind.Food, 9001, 2);
            walker.Use(item);
            yield return null;
            Answer(asked[0], false);
            yield return null;
            Assert.That(walker.Held, Is.Null);
            Assert.That(item == null, "It isn't on the shelf here either.");
        }

        [UnityTest]
        public IEnumerator FullHandsDontAskAndOneRequestWaitsForItsAnswer()
        {
            yield return Load();
            Together.Pretend = Role.Guest;
            var first = Item(ItemKind.Food, 9001, 3);
            var second = Item(ItemKind.Water, 9001, 4);
            walker.Use(first);
            yield return null;
            walker.Use(second);
            yield return null;
            Assert.That(asked, Has.Count.EqualTo(1), "Only one at a time.");
            Answer(asked[0], true);
            Assert.That(walker.Held, Is.EqualTo(ItemKind.Food));
            asked.Clear();
            walker.Use(second);
            yield return null;
            Assert.That(asked, Is.Empty, "Hands are full: nothing to ask.");
        }

        [UnityTest]
        public IEnumerator TheHostGivesAnItemToOnlyOneOfTwoWhoAsk()
        {
            yield return Load();
            Together.Pretend = Role.Host;
            var item = Item(ItemKind.Food, 9002, 1);
            var ask = new AskMessage { id = 1, act = (byte)Act.TakeItem, a = 9002, b = 1, kind = (byte)ItemKind.Food };
            Shared.Heard(null, ask);
            ask.id = 2;
            Shared.Heard(null, ask);
            yield return null;
            Assert.That(answered, Has.Count.EqualTo(2));
            Assert.That(answered[0].ok, Is.True);
            Assert.That(answered[1].ok, Is.False, "The second is too late.");
            Assert.That(answered[1].id, Is.EqualTo(2));
            Assert.That(item == null, "Gone from the host's shelf too.");
            Assert.That(walker.Held, Is.Null, "The host's own hands are the host's.");
        }

        [UnityTest]
        public IEnumerator TheHostTakingAnItemAlsoTellsTheOtherPhone()
        {
            yield return Load();
            var item = Item(ItemKind.Water, 9003, 1);
            // The host's own hands: at once.
            walker.Use(item);
            yield return null;
            Assert.That(walker.Held, Is.EqualTo(ItemKind.Water));
            Assert.That(item == null);

            // And what the other phone does with the news.
            var other = Item(ItemKind.Food, 9003, 2);
            Pickup.Heard(new TakenMessage { buildings = new long[] { 9003 }, spots = new[] { 2 } });
            yield return null;
            Assert.That(other == null, "Taken by the host, so gone here.");
            var all = Pickup.AllTaken();
            Assert.That(all.all);
            Assert.That(all.buildings.Length, Is.GreaterThanOrEqualTo(2));
            // A new phone is told everything, and what it thought is forgotten.
            Pickup.Heard(new TakenMessage { all = true, buildings = new long[] { 1 }, spots = new[] { 1 } });
            Assert.That(Pickup.IsTaken(1, 1));
            Assert.That(Pickup.IsTaken(9003, 1), Is.False);
        }

        [UnityTest]
        public IEnumerator TheTrunkIsTheHostsAndBothPlayersUseItThroughHim()
        {
            yield return Load();
            Together.Pretend = Role.Guest;
            parts.trunk.Open();
            walker.TakeInHand(ItemKind.Food);
            walker.Stow(parts.trunk);
            Assert.That(asked, Has.Count.EqualTo(1));
            Assert.That((Act)asked[0].act, Is.EqualTo(Act.PutInTrunk));
            Assert.That(walker.Held, Is.EqualTo(ItemKind.Food), "Still held until the host agrees.");
            Answer(asked[0], true);
            Assert.That(walker.Held, Is.Null);

            // What's in the trunk arrives from the host with the car.
            parts.Stored.Add(ItemKind.Water);
            asked.Clear();
            walker.Stow(parts.trunk);
            Assert.That((Act)asked[0].act, Is.EqualTo(Act.TakeFromTrunk));
            Answer(asked[0], true, (byte)ItemKind.Water);
            Assert.That(walker.Held, Is.EqualTo(ItemKind.Water));

            // On the host's side it is the host's trunk that changes.
            Together.Pretend = Role.Host;
            yield return null;
            parts.Stored.Clear();
            Shared.Heard(null, new AskMessage { id = 5, act = (byte)Act.PutInTrunk, kind = (byte)ItemKind.Food });
            Shared.Heard(null, new AskMessage { id = 6, act = (byte)Act.PutInTrunk, kind = (byte)ItemKind.Water });
            Assert.That(parts.Stored, Is.EqualTo(new[] { ItemKind.Food, ItemKind.Water }));
            parts.trunkCapacity = 2;
            Shared.Heard(null, new AskMessage { id = 7, act = (byte)Act.PutInTrunk, kind = (byte)ItemKind.Water });
            Assert.That(answered[^1].ok, Is.False, "Full.");
            Shared.Heard(null, new AskMessage { id = 8, act = (byte)Act.TakeFromTrunk });
            Assert.That(answered[^1].ok);
            Assert.That((ItemKind)answered[^1].kind, Is.EqualTo(ItemKind.Water), "The last put in comes out first.");
            Assert.That(parts.Stored, Is.EqualTo(new[] { ItemKind.Food }));
        }

        [UnityTest]
        public IEnumerator TheMetersAreTheHostsAndEatingGoesThroughHim()
        {
            yield return Load();
            Together.Pretend = Role.Guest;
            double x0 = world.OriginX + car.transform.position.x, z0 = world.OriginZ + car.transform.position.z;

            // The host says the meters are low; the guest's own driving counts for nothing.
            var message = new CarMessage
            {
                sent = Time.realtimeSinceStartupAsDouble, x = x0, z = z0, y = car.transform.position.y,
                rotation = Quaternion.identity, fuel = 20f, odometer = 100f, parked = true,
                food = 0.15f, water = 0.5f, toilet = 0.9f,
            };
            Companion.Heard(message);
            Assert.That(walker.Needs.Food, Is.EqualTo(0.15f).Within(0.001f));
            Assert.That(walker.Needs.Toilet, Is.EqualTo(0.9f).Within(0.001f));
            message.odometer = 5100f;
            Companion.Heard(message);
            yield return null;
            Assert.That(walker.Needs.Food, Is.EqualTo(0.15f).Within(0.001f), "The host's driving, not ours, uses them up.");

            walker.TakeInHand(ItemKind.Food);
            walker.Consume();
            Assert.That((Act)asked[0].act, Is.EqualTo(Act.Eat));
            Assert.That(walker.Held, Is.EqualTo(ItemKind.Food));
            Answer(asked[0], true);
            Assert.That(walker.Held, Is.Null);

            asked.Clear();
            walker.TakeInHand(ItemKind.Water);
            walker.Consume();
            Answer(asked[0], false);
            Assert.That(walker.Held, Is.EqualTo(ItemKind.Water), "Not thirsty: still held.");

            // On the host's phone: the host's meters change, and are told to the other.
            Together.Pretend = Role.Host;
            yield return null;
            walker.Needs.Drive(25000f);
            float food = walker.Needs.Food;
            Shared.Heard(null, new AskMessage { id = 9, act = (byte)Act.Eat, kind = (byte)ItemKind.Food });
            Assert.That(answered[^1].ok);
            Assert.That(walker.Needs.Food, Is.GreaterThan(food));
            Assert.That(companion.CarNow().food, Is.EqualTo(walker.Needs.Food));
            Shared.Heard(null, new AskMessage { id = 10, act = (byte)Act.Toilet });
            Assert.That(answered[^1].ok, Is.True, "A long way, so it was needed.");
            Assert.That(walker.Needs.Toilet, Is.EqualTo(0f));
            Shared.Heard(null, new AskMessage { id = 11, act = (byte)Act.Toilet });
            Assert.That(answered[^1].ok, Is.False);
        }

        [UnityTest]
        public IEnumerator TheTankIsTheHostsAndThePumpFillsItThroughHim()
        {
            yield return Load();
            Together.Pretend = Role.Host;
            yield return null;
            car.SetFuel(10f);
            Shared.Heard(null, new AskMessage { id = 1, act = (byte)Act.Refuel });
            Assert.That(answered[^1].ok);
            Assert.That(answered[^1].amount, Is.EqualTo(car.tankLitres - 10f).Within(0.01f));
            Assert.That(car.Fuel, Is.EqualTo(car.tankLitres).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator TheHousesDoorsAreOpenedThroughTheHostAndShownOnBothPhones()
        {
            yield return Load();
            var door = world.Home.frontDoor;
            Together.Pretend = Role.Guest;
            double x0 = world.OriginX + car.transform.position.x, z0 = world.OriginZ + car.transform.position.z;
            walker.Use(door);
            Assert.That(asked, Has.Count.EqualTo(1));
            Assert.That(((Act)asked[0].act, asked[0].a), Is.EqualTo((Act.Door, 0L)), "The front door is the first.");
            Assert.That(door.IsOpen, Is.False, "It opens when the host says.");

            // The host has opened it; its next report says so.
            var message = new CarMessage
            {
                sent = Time.realtimeSinceStartup, x = x0, z = z0, y = car.transform.position.y, rotation = Quaternion.identity,
                fuel = 30f, parked = true, food = 1f, water = 1f, doors = 0b00001,
            };
            Companion.Heard(message);
            Assert.That(door.IsOpen);
            Assert.That(world.Home.garageSideDoor.IsOpen, Is.False);
            message.sent += 0.05;
            message.doors = 0;
            Companion.Heard(message);
            Assert.That(door.IsOpen, Is.False, "And shut again when it says that.");

            // On the host: asked to, it opens, and says so in its report.
            Together.Pretend = Role.Host;
            yield return null;
            Shared.Heard(null, new AskMessage { id = 3, act = (byte)Act.Door, a = 3 });
            Assert.That(world.Home.bedroomDoor.IsOpen);
            Assert.That(companion.CarNow().doors, Is.EqualTo((byte)0b01000));
            Shared.Heard(null, new AskMessage { id = 4, act = (byte)Act.Door, a = 77 });
            Assert.That(answered[^1].ok, Is.False, "There is no such door.");
        }

        [UnityTest]
        public IEnumerator ATillStaysAsItWasLeftAndIsOpenedThroughTheHost()
        {
            yield return Load();
            var drawer = new GameObject("Drawer").transform;
            var till = Register.Make(car.transform, Vector3.up * 5f, Vector3.one * 0.3f, drawer, 4242);
            yield return null;
            Together.Pretend = Role.Guest;
            walker.Use(till);
            yield return null;
            Assert.That(((Act)asked[0].act, asked[0].a), Is.EqualTo((Act.Drawer, 4242L)));
            Assert.That(till.DrawerOut, Is.False);

            double x0 = world.OriginX + car.transform.position.x, z0 = world.OriginZ + car.transform.position.z;
            Companion.Heard(new CarMessage
            {
                sent = Time.realtimeSinceStartup, x = x0, z = z0, y = car.transform.position.y, rotation = Quaternion.identity,
                fuel = 30f, food = 1f, water = 1f, drawers = new long[] { 4242 },
            });
            Assert.That(till.DrawerOut, Is.True);
            Assert.That(Register.Out, Is.EqualTo(new long[] { 4242 }));

            // The host: the till toggles, and the answer says which way.
            Together.Pretend = Role.Host;
            yield return null;
            Register.Out.Clear();
            Shared.Heard(null, new AskMessage { id = 1, act = (byte)Act.Drawer, a = 4242 });
            Assert.That(answered[^1].amount, Is.EqualTo(1f));
            Assert.That(companion.CarNow().drawers, Is.EqualTo(new long[] { 4242 }));
            Shared.Heard(null, new AskMessage { id = 2, act = (byte)Act.Drawer, a = 4242 });
            Assert.That(answered[^1].amount, Is.EqualTo(0f));
            Assert.That(Register.Out, Is.Empty);
            Object.Destroy(drawer.gameObject);
        }

        [UnityTest]
        public IEnumerator AskingAHostThatIsntThereSaysSoAndNoAnswerMeansGivingUp()
        {
            yield return Load();
            Together.Pretend = Role.Guest;
            Shared.Sender = null;      // the real network, which isn't connected
            var item = Item(ItemKind.Food, 9004, 1);
            walker.Use(item);
            yield return null;
            Assert.That(walker.Held, Is.Null);
            Assert.That(item != null, "Nothing happened.");

            // With a way to send but no answer, the wait ends.
            Shared.Sender = ask => asked.Add(ask);
            walker.Use(item);
            yield return null;
            Assert.That(Shared.Busy);
            float until = Time.unscaledTime + 4f;
            while (Shared.Busy && Time.unscaledTime < until) yield return null;
            Assert.That(Shared.Busy, Is.False, "Gave up waiting.");
        }
    }
}
