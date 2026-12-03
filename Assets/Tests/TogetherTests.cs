using System;
using System.Collections;
using System.Net;
using Mirror;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ShortDrive.Tests
{
    /// <summary>
    /// Playing together over the network: the codes, the world a joining phone builds, and the screen. Two phones talking to
    /// each other can't happen inside one test (Mirror is one host or one client per program), so that part is run from a
    /// shell by Tools/test-together.sh.
    /// </summary>
    public class TogetherTests
    {
        InputDevice device;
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
            if (device != null) InputSystem.RemoveDevice(device);
            device = null;
            Time.timeScale = 1f;
            Together.PendingSeed = null;
            if (Together.Exists) Object.DestroyImmediate(Together.Instance.gameObject);
        }

        static IPAddress Ip(string text) => IPAddress.Parse(text);

        // ------------------------------------------------------------------ codes

        [Test]
        public void ACodeIsTheEndOfTheHostsAddressOnThisNetwork()
        {
            Assert.That(JoinCode.TryParse("42", Ip("192.168.1.7"), out var address), Is.True);
            Assert.That(address.ToString(), Is.EqualTo("192.168.1.42"));
            Assert.That(JoinCode.CodeFor(Ip("192.168.43.1")), Is.EqualTo("1"));
        }

        [Test]
        public void AWholeAddressIsTakenAsItIs()
        {
            Assert.That(JoinCode.TryParse(" 10.0.3.9 ", Ip("192.168.1.7"), out var address), Is.True);
            Assert.That(address.ToString(), Is.EqualTo("10.0.3.9"));
            // Needs no address of our own.
            Assert.That(JoinCode.TryParse("10.0.3.9", null, out _), Is.True);
        }

        [TestCase("")]
        [TestCase("  ")]
        [TestCase("0")]
        [TestCase("255")]
        [TestCase("300")]
        [TestCase("abc")]
        [TestCase("1.2")]
        [TestCase("1.2.3")]
        [TestCase("1.2.3.4.5")]
        [TestCase("999.1.1.1")]
        [TestCase("-5")]
        public void NonsenseIsNotACode(string text)
        {
            Assert.That(JoinCode.TryParse(text, Ip("192.168.1.7"), out var address), Is.False, text);
            Assert.That(address, Is.Null);
        }

        [Test]
        public void ACodeNeedsOurOwnAddressToBeCompleted()
        {
            Assert.That(JoinCode.TryParse("42", null, out _), Is.False);
        }

        [Test]
        public void TheNetworkBroadcastAddressEndsInTheTopNumber()
        {
            Assert.That(JoinCode.BroadcastFor(Ip("192.168.43.17")).ToString(), Is.EqualTo("192.168.43.255"));
        }

        [Test]
        public void LocalAddressesAreRealOnesOrNone()
        {
            foreach (var address in JoinCode.LocalAddresses())
            {
                Assert.That(IPAddress.IsLoopback(address), Is.False, address.ToString());
                Assert.That(address.ToString(), Does.Not.StartWith("169.254"));
            }
        }

        // ------------------------------------------------------------------ the world

        [Test]
        public void TheSameSeedMakesTheSameWorldAndAnotherMakesAnother()
        {
            string Digest(int seed)
            {
                var settings = ScriptableObject.CreateInstance<WorldSettings>();
                settings.seed = seed;
                string digest = WorldDigest.Of(new WorldShape(settings));
                Object.DestroyImmediate(settings);
                return digest;
            }

            Assert.That(Digest(7), Is.EqualTo(Digest(7)));
            Assert.That(Digest(7), Is.Not.EqualTo(Digest(8)));
            Assert.That(Digest(7), Is.Not.EqualTo(Digest(1)));
        }

        [UnityTest]
        public IEnumerator AJoiningPhoneBuildsTheHostsWorldWithoutChangingItsOwnSettings()
        {
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            var own = Object.FindFirstObjectByType<WorldStreamer>();
            int ownSeed = own.settings.seed;
            string ownWorld = WorldDigest.Of(own.Shape);

            Together.PendingSeed = ownSeed + 4242;
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            var theirs = Object.FindFirstObjectByType<WorldStreamer>();
            Assert.That(theirs.settings.seed, Is.EqualTo(ownSeed + 4242));
            Assert.That(WorldDigest.Of(theirs.Shape), Is.Not.EqualTo(ownWorld));
            Assert.That(WorldDigest.Built(theirs), Does.Not.StartWith("0 meshes"));
            Assert.That(theirs.Home, Is.Not.Null);

#if UNITY_EDITOR
            // The saved settings keep their own seed.
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<WorldSettings>("Assets/World/WorldSettings.asset");
            Assert.That(asset.seed, Is.EqualTo(ownSeed));
#endif

            // And the same seed again gives the same land.
            Together.PendingSeed = ownSeed + 4242;
            string first = WorldDigest.Built(theirs);
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            Assert.That(WorldDigest.Built(Object.FindFirstObjectByType<WorldStreamer>()), Is.EqualTo(first));
        }

        // ------------------------------------------------------------------ hosting and joining

        [UnityTest]
        public IEnumerator HostingStartsAGameAndStoppingEndsIt()
        {
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            var together = Together.Instance;
            Assert.That(together.State, Is.EqualTo(TogetherState.Off));

            together.Host();
            yield return null;
            Assert.That(together.State, Is.EqualTo(TogetherState.Hosting));
            Assert.That(NetworkServer.active, Is.True);
            Assert.That(together.Players, Is.EqualTo(0), "The host's own phone doesn't count as another player.");

            together.Leave();
            yield return null;
            Assert.That(together.State, Is.EqualTo(TogetherState.Off));
            Assert.That(NetworkServer.active, Is.False);

            // And again: a game can be started more than once.
            together.Host();
            yield return null;
            Assert.That(together.State, Is.EqualTo(TogetherState.Hosting));
            together.Leave();
        }

        [UnityTest]
        public IEnumerator JoiningNobodyGivesUpAndSaysSo()
        {
            var together = Together.Instance;
            together.joinWait = 1.5f;
            together.Join(IPAddress.Parse("127.0.0.1"));
            Assert.That(together.State, Is.EqualTo(TogetherState.Joining));
            float until = Time.realtimeSinceStartup + 20f;
            while (together.State == TogetherState.Joining && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(together.State, Is.EqualTo(TogetherState.Failed));
            Assert.That(together.Message, Does.Contain("127.0.0.1"));
            Assert.That(NetworkClient.active, Is.False, "It stopped trying.");

            // Back to playing alone, and free to try again.
            together.Leave();
            Assert.That(together.State, Is.EqualTo(TogetherState.Off));
        }

        [UnityTest]
        public IEnumerator SearchingListensAndLeavingStops()
        {
            var together = Together.Instance;
            together.Search();
            yield return null;
            Assert.That(together.State, Is.EqualTo(TogetherState.Searching));
            Assert.That(together.Games, Is.Empty, "Nobody is hosting.");
            together.Leave();
            Assert.That(together.State, Is.EqualTo(TogetherState.Off));
        }

        // ------------------------------------------------------------------ the screen

        IEnumerator Load(Action<TogetherMenu, DriveInput> loaded)
        {
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            loaded(Object.FindFirstObjectByType<TogetherMenu>(), Object.FindFirstObjectByType<DriveInput>());
        }

        [UnityTest]
        public IEnumerator TheButtonOpensTheScreenAndWalkingStopsWhileItIsOpen()
        {
            TogetherMenu menu = null;
            DriveInput input = null;
            yield return Load((m, i) => { menu = m; input = i; });
            Assert.That(menu, Is.Not.Null, "The scene has the menu.");
            Assert.That(input.together, Is.SameAs(menu));
            yield return null;
            Assert.That(menu.Open, Is.False);

            var mouse = InputSystem.AddDevice<Mouse>();
            device = mouse;
            var button = menu.OpenButton;
            var at = new Vector2(button.center.x, Screen.height - button.center.y);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = at }.WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            Assert.That(menu.Open, Is.True, "Tapping the button opens the screen.");

            // With the screen open, keys do nothing to the player.
            var keys = InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W));
            yield return null;
            yield return null;
            Assert.That(input.Move, Is.EqualTo(Vector2.zero));
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return null;
            InputSystem.RemoveDevice(keys);

            Assert.That(menu.Click("CLOSE"), Is.True);
            Assert.That(menu.Open, Is.False);
        }

        [UnityTest]
        public IEnumerator TheScreenHostsSearchesAndTakesACode()
        {
            TogetherMenu menu = null;
            yield return Load((m, i) => menu = m);
            menu.Show();
            yield return null;
            Assert.That(menu.Words(), Does.Contain("HOST A GAME").And.Contain("JOIN A GAME"));

            Assert.That(menu.Click("HOST A GAME"), Is.True);
            yield return null;
            Assert.That(Together.Instance.State, Is.EqualTo(TogetherState.Hosting));
            Assert.That(menu.Words(), Does.Contain("STOP HOSTING").And.Contain("Waiting for the other phone"));
            Assert.That(menu.Click("STOP HOSTING"), Is.True);
            yield return null;
            Assert.That(Together.Instance.State, Is.EqualTo(TogetherState.Off));

            Assert.That(menu.Click("JOIN A GAME"), Is.True);
            yield return null;
            yield return null;
            Assert.That(Together.Instance.State, Is.EqualTo(TogetherState.Searching));
            Assert.That(menu.Words(), Does.Contain("Looking").And.Contain("BACK"));

            foreach (var key in new[] { "1", "9", "2", ".", "1", "DEL", "4" }) Assert.That(menu.Click(key), Is.True, key);
            Assert.That(menu.Typed, Is.EqualTo("192.4"));

            // Closing the screen stops looking.
            Assert.That(menu.Click("CLOSE"), Is.True);
            Assert.That(Together.Instance.State, Is.EqualTo(TogetherState.Off));
        }

        [UnityTest]
        public IEnumerator TheScreenTellsWhyAGameFailed()
        {
            TogetherMenu menu = null;
            yield return Load((m, i) => menu = m);
            var together = Together.Instance;
            together.joinWait = 0.5f;
            together.Join(IPAddress.Parse("127.0.0.1"));
            menu.Show();
            float until = Time.realtimeSinceStartup + 20f;
            while (together.State != TogetherState.Failed && Time.realtimeSinceStartup < until) yield return null;
            yield return null;
            Assert.That(menu.Words(), Does.Contain("127.0.0.1").And.Contain("HOST A GAME"));
            // The game it couldn't reach is one to go back to.
            Assert.That(menu.Words(), Does.Contain("GO BACK TO THE GAME AT 127.0.0.1"));
            Assert.That(menu.Click("GO BACK TO THE GAME AT 127.0.0.1"), Is.True);
            Assert.That(together.State, Is.EqualTo(TogetherState.Joining));
        }
    }
}
