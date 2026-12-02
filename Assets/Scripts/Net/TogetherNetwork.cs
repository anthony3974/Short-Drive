using Mirror;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>The first thing a host tells a phone that joins: which version of the game this is, and the world to build.</summary>
    public struct WorldMessage : NetworkMessage
    {
        public int protocol;
        public int seed;
    }

    /// <summary>
    /// Where a person is and what they're doing, sent by each phone about twenty times a second. Positions are the world's own
    /// numbers (the scene's middle moves about, differently on each phone). Standing, <c>yaw</c> and <c>pitch</c> are where
    /// they look in the world; in a seat they are relative to the car, which also says where they are.
    /// </summary>
    public struct PlayerMessage : NetworkMessage
    {
        public double sent;
        public double x, z;
        public float y;
        public float yaw, pitch;
        public Vector3 velocity;
        public byte seat;
    }

    /// <summary>The car, from the host, as often as the people. Only the host drives, so only it sends this.</summary>
    public struct CarMessage : NetworkMessage
    {
        public double sent;
        public double x, z;
        public float y;
        public Quaternion rotation;
        public Vector3 velocity;
        public float steer, throttle, fuel, odometer;
        public bool parked;
        /// <summary>One bit for each thing that opens, in the order of <see cref="CarParts.All"/>.</summary>
        public ushort open;
    }

    /// <summary>A request from the other phone to open or shut part of the car. The host decides, and tells both phones.</summary>
    public struct PartMessage : NetworkMessage
    {
        public byte part;
        public bool open;
    }

    /// <summary>
    /// Mirror's network manager, set up for two phones (the host and one more). It makes no player objects of its own: the
    /// people and the car are plain scene objects that <see cref="Companion"/> keeps in step by sending messages, because the
    /// whole world is built the same on both phones and only these few things differ. This carries the messages to it.
    /// </summary>
    public class TogetherNetwork : NetworkManager
    {
        public Together owner;

        public override void OnStartServer()
        {
            NetworkServer.RegisterHandler<PlayerMessage>((_, message) => Companion.Heard(message), false);
            NetworkServer.RegisterHandler<PartMessage>((_, message) => Companion.Heard(message), false);
        }

        public override void OnStartClient()
        {
            NetworkClient.RegisterHandler<WorldMessage>(owner.OnWorldMessage, false);
            // The host's own phone is also a client, and hears nothing it didn't send itself.
            NetworkClient.RegisterHandler<PlayerMessage>(message => { if (!NetworkServer.active) Companion.Heard(message); }, false);
            NetworkClient.RegisterHandler<CarMessage>(message => { if (!NetworkServer.active) Companion.Heard(message); }, false);
        }

        public override void OnServerConnect(NetworkConnectionToClient conn)
        {
            // The host's own phone is also a "client", and already has the world.
            if (conn is LocalConnectionToClient) return;
            conn.Send(new WorldMessage { protocol = Together.Protocol, seed = owner.CurrentSeed });
        }

        public override void OnClientDisconnect() => owner.OnClientDisconnected();

        public override void OnClientError(TransportError error, string reason) => owner.OnClientError(reason);
    }
}
