using System;
using Mirror;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>Which side of a game this phone is on.</summary>
    public enum Role
    {
        /// <summary>Playing alone.</summary>
        Alone,
        /// <summary>Running the game: the car is driven here.</summary>
        Host,
        /// <summary>In someone else's game: the car is only shown here.</summary>
        Guest,
    }

    /// <summary>
    /// Keeps the other player, and the car, in step between the two phones. Both worlds are built the same, so only a few
    /// things need saying: where each person is and whether they are in a seat, and, from the host, where the car is and
    /// what's open on it. A phone sends these about twenty times a second and shows what it hears a moment late, worked out
    /// between the last reports (see <see cref="Timeline"/>), so it moves smoothly.
    /// The host does all the driving. On the other phone the car is only a picture that follows the host's.
    /// </summary>
    public class Companion : MonoBehaviour
    {
        public WorldStreamer world;
        public Walker walker;
        public CarController car;
        public DriveCamera view;

        const float SendEvery = 0.05f;
        // Without a word from the other phone for this long, its player is taken to be gone.
        const float Silent = 3f;

        public static Companion Current { get; private set; }

        /// <summary>What the other player does, as heard: where they were a moment ago, and what they're in.</summary>
        public Timeline Peer { get; } = new();
        /// <summary>Where the host's car was, as heard (only on the other phone).</summary>
        public Timeline CarLine { get; } = new();

        public Seat PeerSeat { get; private set; }
        /// <summary>The last thing heard about the other player, kept after they've gone.</summary>
        public Motion LastHeard { get; private set; }
        /// <summary>The other player is here and can be seen.</summary>
        public bool PeerHere { get; private set; }
        /// <summary>The other player's body, if it has been made.</summary>
        public PersonBody PeerBody => body;
        /// <summary>Reports sent and heard, for tests.</summary>
        public int Sent { get; private set; }
        public int HeardPlayers { get; private set; }
        public int HeardCars { get; private set; }
        public int Arrivals { get; private set; }

        PersonBody body;
        Role last;
        float nextSend;
        double heardAt;
        bool arrived;
        int lastReconnects;
        float carFuel, carOdometer;
        bool carParked;

        public Role Role => Together.IsHost ? Role.Host : Together.IsGuest ? Role.Guest : Role.Alone;

        void OnEnable() => Current = this;

        void OnDisable()
        {
            if (Current == this) Current = null;
        }

        // ------------------------------------------------------------------ what comes in (public so a test can be the other phone)

        public static void Heard(PlayerMessage message) => Current?.OnPlayer(message);
        public static void Heard(CarMessage message) => Current?.OnCar(message);
        public static void Heard(PartMessage message) => Current?.OnPart(message);

        static double Now => Time.realtimeSinceStartupAsDouble;

        void OnPlayer(PlayerMessage m)
        {
            HeardPlayers++;
            if (Together.Exists) Together.Instance.Link.Heard(Now);
            PeerSeat = (Seat)m.seat;
            heardAt = Now;
            var motion = new Motion
            {
                x = m.x, z = m.z, y = m.y, rotation = Quaternion.Euler(0f, m.yaw, 0f), velocity = m.velocity, pitch = m.pitch,
            };
            LastHeard = motion;
            Peer.Add(m.sent, Now, motion);
        }

        void OnCar(CarMessage m)
        {
            if (Role != Role.Guest) return;
            HeardCars++;
            CarLine.Add(m.sent, Now, new Motion
            {
                x = m.x, z = m.z, y = m.y, rotation = m.rotation, velocity = m.velocity, steer = m.steer, throttle = m.throttle,
            });
            carFuel = m.fuel;
            carOdometer = m.odometer;
            carParked = m.parked;
            // What the host owns: the meters, what's in the trunk, the tills and the doors of the house.
            walker.Needs.Set(m.food, m.water, m.toilet);
            var stored = world.car.GetComponent<CarParts>().Stored;
            stored.Clear();
            if (m.stored != null) foreach (var kind in m.stored) stored.Add((ItemKind)kind);
            Register.Replace(m.drawers);
            var doors = world.Home != null ? world.Home.Doors : null;
            for (int i = 0; doors != null && i < doors.Count; i++)
            {
                bool shut = (m.doors >> i & 1) == 0;
                if (doors[i].IsOpen == shut)
                {
                    if (shut) doors[i].Close();
                    else doors[i].Open();
                }
            }
            // Whatever is open there is open here.
            var all = world.car.GetComponent<CarParts>().All;
            for (int i = 0; i < all.Length; i++)
            {
                bool open = (m.open >> i & 1) == 1;
                if (all[i].IsOpen == open) continue;
                if (open) all[i].Open();
                else all[i].Close();
            }
        }

        // The other phone asks for a door or the trunk. The host decides, and what's open goes out with the car.
        void OnPart(PartMessage m)
        {
            if (Role != Role.Host) return;
            var parts = car.GetComponent<CarParts>();
            var all = parts.All;
            if (m.part >= all.Length) return;
            // Nothing opens on a car at speed.
            if (m.open && car.Velocity.magnitude * 3.6f > parts.shutAboveKmh) return;
            if (m.open) all[m.part].Open();
            else all[m.part].Close();
        }

        /// <summary>Asks the host to open or shut part of the car. Only a guest has to ask.</summary>
        public static void Ask(CarPart part, bool open)
        {
            if (Current == null || !NetworkClient.isConnected) return;
            int index = Array.IndexOf(Current.car.GetComponent<CarParts>().All, part);
            if (index < 0) return;
            NetworkClient.Send(new PartMessage { part = (byte)index, open = open });
        }

        // ------------------------------------------------------------------ each frame

        void Update()
        {
            var role = Role;
            if (role != last) Switched(last, role);
            last = role;
            if (role == Role.Alone) return;

            Shared.Expire();
            // Back after losing the host: what was heard before is out of date.
            int reconnects = Together.Exists ? Together.Instance.Reconnects : 0;
            if (reconnects != lastReconnects)
            {
                lastReconnects = reconnects;
                Peer.Clear();
                CarLine.Clear();
                if (Together.Exists) Together.Instance.Link.Resume();
            }
            // How well the reports are getting through says how far behind to draw them.
            if (Together.Exists)
            {
                var link = Together.Instance.Link;
                link.Update(Now, Time.unscaledDeltaTime);
                Peer.delay = CarLine.delay = link.Delay;
            }
            if (role == Role.Host && !Linked) Forget();
            Send(role);
            if (role == Role.Guest)
            {
                Arrive();
                ApplyCar();
            }
            ShowPeer();
        }

        void Switched(Role from, Role to)
        {
            Forget();
            if (to == Role.Guest)
            {
                car.BecomeRemote();
                arrived = false;
            }
            else if (from == Role.Guest)
            {
                // The host is gone: the car is this phone's own again, and a passenger takes the wheel.
                car.BecomeLocal();
                walker.TakeOver();
            }
        }

        // Nothing is known about the other player any more.
        void Forget()
        {
            if (Together.Exists) Together.Instance.Link.Resume();
            Peer.Clear();
            CarLine.Clear();
            PeerHere = false;
            PeerSeat = Seat.None;
            if (body != null) body.gameObject.SetActive(false);
        }

        // Someone is on the other end (a test that's playing the other phone by hand counts).
        bool Linked => Together.Pretend != null || Role != Role.Host || RemoteConnection() != null;

        internal static NetworkConnectionToClient RemoteConnection()
        {
            if (!NetworkServer.active) return null;
            foreach (var connection in NetworkServer.connections.Values)
                if (connection is not LocalConnectionToClient) return connection;
            return null;
        }

        void Send(Role role)
        {
            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + SendEvery;
            if (role == Role.Host)
            {
                var to = RemoteConnection();
                if (to == null) return;
                var player = Mine();
                var carState = CarNow();
                Out(() => to.Send(player, Channels.Unreliable));
                Out(() => to.Send(carState, Channels.Unreliable));
            }
            else if (NetworkClient.isConnected)
            {
                var player = Mine();
                Out(() =>
                {
                    if (NetworkClient.isConnected) NetworkClient.Send(player, Channels.Unreliable);
                });
            }
            else return;
            Sent++;
        }

        // Sends, unless a test has made the connection bad on purpose: then some is lost and the rest held back a while.
        void Out(Action send)
        {
            var bad = Together.Exists ? Together.Instance.Bad : null;
            if (bad == null)
            {
                send();
                return;
            }
            var hold = bad.Hold();
            if (hold != null) StartCoroutine(Later(hold.Value, send));
        }

        System.Collections.IEnumerator Later(float seconds, Action send)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (NetworkServer.active || NetworkClient.isConnected) send();
        }

        public PlayerMessage Mine()
        {
            var message = new PlayerMessage { sent = Now, seat = (byte)walker.Seat };
            // On foot, where they stand; in a seat, where the car is.
            var at = walker.OnFoot ? walker.transform.position : car.transform.position;
            message.x = world.OriginX + at.x;
            message.z = world.OriginZ + at.z;
            message.y = at.y;
            if (walker.OnFoot)
            {
                message.yaw = walker.Yaw;
                message.pitch = walker.Pitch;
                message.velocity = walker.Velocity;
            }
            else if (walker.Seat == Seat.Passenger)
            {
                message.yaw = walker.SeatYaw;
                message.pitch = walker.SeatPitch;
            }
            return message;
        }

        public CarMessage CarNow()
        {
            var at = car.transform.position;
            var carParts = car.GetComponent<CarParts>();
            var parts = carParts.All;
            ushort open = 0;
            for (int i = 0; i < parts.Length; i++)
                if (parts[i].IsOpen) open |= (ushort)(1 << i);
            byte doors = 0;
            var house = world.Home != null ? world.Home.Doors : null;
            for (int i = 0; house != null && i < house.Count; i++)
                if (house[i].IsOpen) doors |= (byte)(1 << i);
            var stored = new byte[carParts.Stored.Count];
            for (int i = 0; i < stored.Length; i++) stored[i] = (byte)carParts.Stored[i];
            var drawers = new long[Register.Out.Count];
            Register.Out.CopyTo(drawers);
            return new CarMessage
            {
                sent = Now, x = world.OriginX + at.x, z = world.OriginZ + at.z, y = at.y,
                rotation = car.transform.rotation, velocity = car.Velocity, steer = car.SteerAngle,
                throttle = car.PedalForSound, fuel = car.Fuel, odometer = car.Odometer, parked = car.Parked, open = open,
                food = walker.Needs.Food, water = walker.Needs.Water, toilet = walker.Needs.Toilet,
                doors = doors, drawers = drawers, stored = stored,
            };
        }

        // A phone that has just joined starts where the other player is, not at home.
        void Arrive()
        {
            if (arrived || Peer.Count == 0 || CarLine.Count == 0) return;
            arrived = true;
            Arrivals++;
            var them = Peer.Latest;
            if (PeerSeat == Seat.None)
            {
                // Beside them, a step to their right.
                float yaw = them.rotation.eulerAngles.y;
                var side = Quaternion.Euler(0f, yaw, 0f) * Vector3.right * 1.2f;
                world.Arrive(them.x + side.x, them.z + side.z, them.y + 0.05f, yaw);
                return;
            }
            // They're in the car: out on the passenger's side of it.
            var c = CarLine.Latest;
            var spot = c.rotation * walker.PassengerSpot;
            world.Arrive(c.x + spot.x, c.z + spot.z, c.y + spot.y + 0.3f, c.rotation.eulerAngles.y);
        }

        void ApplyCar()
        {
            if (!car.Remote || !CarLine.TryGet(Now, out var m)) return;
            car.ApplyRemote(m.Position(world.OriginX, world.OriginZ), m.rotation, m.velocity, m.steer, m.throttle, carFuel,
                carOdometer, carParked);
        }

        // The other player: standing in the world, or sitting where they are in the car.
        void ShowPeer()
        {
            PeerHere = Peer.Count > 0 && Now - heardAt < Silent && Linked;
            if (!PeerHere)
            {
                if (body != null) body.gameObject.SetActive(false);
                return;
            }
            Peer.TryGet(Now, out var m);
            if (body == null)
                body = PersonBody.Make(world.materials.fabric, new Color(0.30f, 0.55f, 0.85f));
            body.gameObject.SetActive(true);

            float yaw = m.rotation.eulerAngles.y;
            if (PeerSeat == Seat.None)
            {
                body.Stand(m.Position(world.OriginX, world.OriginZ), yaw, m.pitch);
                return;
            }
            bool passenger = PeerSeat == Seat.Passenger;
            body.SitIn(car.transform, EyesInCar(PeerSeat), passenger ? yaw : 0f, passenger ? m.pitch : 0f);
        }

        /// <summary>Where the head is in a seat, in the car's space. The seats are mirrors of each other.</summary>
        public Vector3 EyesInCar(Seat seat)
        {
            var eyes = car.transform.InverseTransformPoint(view.driverEyes.position);
            if (seat == Seat.Passenger) eyes.x = -eyes.x;
            return eyes;
        }
    }
}
