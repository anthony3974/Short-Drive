using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using kcp2k;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ShortDrive
{
    public enum TogetherState
    {
        /// <summary>Playing alone.</summary>
        Off,
        /// <summary>Running a game for another phone to join.</summary>
        Hosting,
        /// <summary>Listening for games on the network.</summary>
        Searching,
        /// <summary>Connecting to a game.</summary>
        Joining,
        /// <summary>In the host's world.</summary>
        Joined,
        /// <summary>Something went wrong; <see cref="Together.Message"/> says what.</summary>
        Failed,
    }

    /// <summary>
    /// Two phones in one world, over the local network. One phone hosts and the other joins, by finding the game or by typing
    /// its code. The host runs everything; a phone that joins is sent the world's seed and builds the same world.
    /// It lives for the whole run, across scene reloads, and is made the first time something asks for it.
    /// </summary>
    public class Together : MonoBehaviour
    {
        /// <summary>Goes up when two phones could no longer understand each other.</summary>
        public const int Protocol = 1;
        public const ushort Port = 7777;
        public const int MostPlayers = 2;
        const float GameFade = 8f;

        /// <summary>A world seed to build instead of the one in WorldSettings, set when joining and read as the scene loads.</summary>
        public static int? PendingSeed;

        static Together instance;

        public static bool Exists => instance != null;

        public static Together Instance
        {
            get
            {
                if (instance != null) return instance;
                var go = new GameObject("Together");
                DontDestroyOnLoad(go);
                return go.AddComponent<Together>();
            }
        }

        public class Game
        {
            public IPAddress Address;
            public ushort Port;
            public int Players;
            public long Id;
            public float Seen;
        }

        public TogetherState State { get; private set; }
        /// <summary>Why it failed, or a line about what's happening; null when there's nothing to say.</summary>
        public string Message { get; private set; }
        /// <summary>The games heard on the network while searching, newest answers first.</summary>
        public List<Game> Games { get; } = new();
        /// <summary>Who we're connected to (when joining or joined).</summary>
        public string HostAddress { get; private set; }
        /// <summary>The seed of the world the host sent.</summary>
        public int? HostSeed { get; private set; }

        public int Players
        {
            get
            {
                if (!NetworkServer.active) return 0;
                return NetworkServer.connections.Count - (NetworkServer.localConnection != null ? 1 : 0);
            }
        }

        public int CurrentSeed
        {
            get
            {
                var world = FindFirstObjectByType<WorldStreamer>();
                return world != null ? world.settings.seed : PendingSeed ?? 1;
            }
        }

        /// <summary>Seconds to wait for a game to answer before giving up.</summary>
        public float joinWait = 8f;
        /// <summary>The version of the game this phone speaks. Only a test changes it.</summary>
        public int protocol = Protocol;
        /// <summary>The most other phones connected at once while hosting.</summary>
        public int PeakPlayers { get; private set; }

        TogetherNetwork net;
        TogetherDiscovery advertiser, finder;
        float giveUpAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            PendingSeed = null;
        }

        void Awake()
        {
            instance = this;
            var kcp = gameObject.AddComponent<KcpTransport>();
            kcp.Port = Port;
            net = gameObject.AddComponent<TogetherNetwork>();
            net.owner = this;
            net.transport = kcp;
            net.autoCreatePlayer = false;
            net.maxConnections = MostPlayers;
            net.networkAddress = "127.0.0.1";

            advertiser = Child("Advertiser", kcp);
            advertiser.Describe = () => new TogetherResponse { protocol = Protocol, players = Players, port = Port };
            finder = Child("Finder", kcp);
            finder.Heard = OnHeard;
        }

        TogetherDiscovery Child(string name, Transport transport)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var discovery = go.AddComponent<TogetherDiscovery>();
            discovery.transport = transport;
            return discovery;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        // ------------------------------------------------------------------ what the player can do

        /// <summary>Starts a game for another phone to join, in the world as it is now.</summary>
        public void Host()
        {
            Leave();
            try
            {
                net.StartHost();
                advertiser.AdvertiseServer();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Together: couldn't host: " + e.Message);
                Leave();
                Fail("Couldn't start a game. Is another one already running?");
                return;
            }
            State = TogetherState.Hosting;
            Message = null;
        }

        /// <summary>Listens for games on the network.</summary>
        public void Search()
        {
            Leave();
            Games.Clear();
            try
            {
                var mine = JoinCode.LocalAddresses();
                // Straight to this network's own broadcast address: the all-networks one can go out the wrong way on a phone.
                finder.BroadcastAddress = mine.Count > 0 ? JoinCode.BroadcastFor(mine[0]).ToString() : "";
                finder.StartDiscovery();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Together: couldn't search: " + e.Message);
                Fail("Couldn't look for games on this network.");
                return;
            }
            State = TogetherState.Searching;
            Message = null;
        }

        /// <summary>Joins the game at an address (a host's, as found or typed).</summary>
        public void Join(IPAddress address, ushort port = Port)
        {
            Leave();
            HostAddress = address.ToString();
            ((KcpTransport)net.transport).Port = port;
            net.networkAddress = HostAddress;
            try { net.StartClient(); }
            catch (Exception e)
            {
                Debug.LogWarning("Together: couldn't join: " + e.Message);
                Fail("Couldn't connect to " + HostAddress);
                return;
            }
            State = TogetherState.Joining;
            Message = null;
            giveUpAt = Time.unscaledTime + joinWait;
        }

        /// <summary>Leaves the game (or stops hosting, or stops looking) and plays alone again.</summary>
        public void Leave()
        {
            finder.StopDiscovery();
            advertiser.StopDiscovery();
            if (NetworkServer.active && NetworkClient.isConnected) net.StopHost();
            else if (NetworkServer.active) net.StopServer();
            else if (NetworkClient.active) net.StopClient();
            ((KcpTransport)net.transport).Port = Port;
            Games.Clear();
            HostAddress = null;
            State = TogetherState.Off;
            Message = null;
        }

        void Fail(string message)
        {
            State = TogetherState.Failed;
            Message = message;
        }

        // ------------------------------------------------------------------ what the network tells us

        void OnHeard(TogetherResponse response)
        {
            if (State != TogetherState.Searching || response.EndPoint == null) return;
            // The phone's own game, or the same one heard again through another network connection.
            Game game = Games.Find(g => g.Id == response.serverId);
            if (game == null)
            {
                game = new Game { Id = response.serverId };
                Games.Add(game);
            }
            game.Address = response.EndPoint.Address;
            game.Port = response.port;
            game.Players = response.players;
            game.Seen = Time.unscaledTime;
            if (response.protocol != protocol) game.Players = int.MaxValue;
        }

        internal void OnWorldMessage(WorldMessage message)
        {
            if (message.protocol != protocol)
            {
                net.StopClient();
                Fail("The other phone has a different version of the game.");
                return;
            }
            State = TogetherState.Joined;
            Message = null;
            HostSeed = message.seed;
            if (message.seed == CurrentSeed) return;

            // Start over in the host's world: a new scene, built from their seed.
            PendingSeed = message.seed;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        internal void OnClientDisconnected()
        {
            if (State == TogetherState.Joining) Fail("Couldn't connect to " + HostAddress + ".");
            else if (State == TogetherState.Joined) Fail("Lost the other phone.");
        }

        internal void OnClientError(string reason)
        {
            Debug.LogWarning("Together: " + reason);
            if (State == TogetherState.Joining) Fail("Couldn't connect to " + HostAddress + ".");
        }

        void Update()
        {
            switch (State)
            {
                case TogetherState.Hosting:
                    if (!NetworkServer.active) Fail("The game stopped.");
                    PeakPlayers = Mathf.Max(PeakPlayers, Players);
                    break;
                case TogetherState.Searching:
                    Games.RemoveAll(g => Time.unscaledTime - g.Seen > GameFade);
                    break;
                case TogetherState.Joining:
                    if (Time.unscaledTime > giveUpAt)
                    {
                        string where = HostAddress;
                        Leave();
                        Fail("No game at " + where + ".");
                    }
                    break;
                case TogetherState.Joined:
                    if (!NetworkClient.isConnected) Fail("Lost the other phone.");
                    break;
            }
        }

        // ------------------------------------------------------------------ runs from a shell, for Tools/test-together.sh

        // Command line:  -together-host | -together-search | -together-join <address, or "find"> | -together-idle
        //                -together-seed <n>  -together-protocol <n>  -together-menu  -together-seconds <n>
        //                -together-report <file>  -together-shot <file.png>
        // The phone does its part, writes down what it sees (and takes a picture) when the time is up, and quits.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void FromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            string Value(string name)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
            }
            bool Flag(string name) => Array.IndexOf(args, name) >= 0;

            if (int.TryParse(Value("-together-seed"), out int number)) PendingSeed = number;
            bool host = Flag("-together-host"), search = Flag("-together-search"), idle = Flag("-together-idle");
            string join = Value("-together-join");
            if (!host && !search && !idle && join == null) return;

            var together = Instance;
            if (int.TryParse(Value("-together-protocol"), out int version)) together.protocol = version;
            together.StartCoroutine(together.Scripted(host, search, join, Flag("-together-menu"), Value("-together-report"),
                Value("-together-shot"), float.TryParse(Value("-together-seconds"), out float seconds) ? seconds : 15f));
        }

        IEnumerator Scripted(bool host, bool search, string join, bool menu, string report, string shot, float seconds)
        {
            yield return null;
            Application.runInBackground = true;
            float start = Time.realtimeSinceStartup, end = start + seconds;
            if (host) Host();
            else if (search || join == "find") Search();
            else if (join != null) Join(IPAddress.Parse(join));

            bool menuShown = false;
            while (Time.realtimeSinceStartup < end)
            {
                // Search until a game turns up, then go to it.
                if (join == "find" && State == TogetherState.Searching && Games.Count > 0)
                    Join(Games[0].Address, Games[0].Port);
                // The screen opens once the world is the one to keep.
                if (menu && !menuShown && Time.realtimeSinceStartup > start + seconds * 0.6f)
                {
                    var screen = FindFirstObjectByType<TogetherMenu>();
                    if (screen != null) screen.Show();
                    menuShown = true;
                }
                yield return null;
            }
            if (shot != null)
            {
                yield return new WaitForEndOfFrame();
                var picture = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(shot, picture.EncodeToPNG());
                Destroy(picture);
            }
            if (report != null) File.WriteAllText(report, Report());
            var last = State;
            Leave();
            Application.Quit(last == TogetherState.Failed ? 1 : 0);
        }

        /// <summary>What this phone sees, as lines of name=value: the same on both phones when the world matches.</summary>
        public string Report()
        {
            var world = FindFirstObjectByType<WorldStreamer>();
            var text = new StringBuilder();
            text.AppendLine("state=" + State);
            text.AppendLine("message=" + Message);
            text.AppendLine("players=" + Players);
            text.AppendLine("peakPlayers=" + PeakPlayers);
            text.AppendLine("games=" + Games.Count);
            text.AppendLine("host=" + HostAddress);
            text.AppendLine("hostSeed=" + HostSeed);
            if (world != null)
            {
                text.AppendLine("seed=" + world.settings.seed);
                text.AppendLine("world=" + WorldDigest.Of(world.Shape));
                text.AppendLine("built=" + WorldDigest.Built(world));
            }
            return text.ToString();
        }
    }
}
