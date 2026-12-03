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
        /// <summary>
        /// What the whole game shares and the host owns: the meters, the house's doors (one bit each), the tills that are open
        /// (by the number of their building) and what is in the trunk, the last put in at the end.
        /// </summary>
        public float food, water, toilet;
        public byte doors;
        public long[] drawers;
        public byte[] stored;
    }

    /// <summary>What a player can do that is the host's to decide.</summary>
    public enum Act : byte
    {
        /// <summary>Take an item from a shelf: <c>a</c> is its building, <c>b</c> its place there.</summary>
        TakeItem,
        PutInTrunk,
        TakeFromTrunk,
        Eat,
        Toilet,
        Refuel,
        /// <summary>Open or shut a door of the house: <c>a</c> is which.</summary>
        Door,
        /// <summary>Open or shut a till: <c>a</c> is its building.</summary>
        Drawer,
    }

    /// <summary>The other phone asking the host to do something to the world. It does nothing until the host answers.</summary>
    public struct AskMessage : NetworkMessage
    {
        public int id;
        public byte act;
        public long a;
        public int b;
        /// <summary>The item this is about, as an <see cref="ItemKind"/>.</summary>
        public byte kind;
    }

    /// <summary>The host's answer to an <see cref="AskMessage"/>: whether it was done, and what came of it.</summary>
    public struct AnswerMessage : NetworkMessage
    {
        public int id;
        public byte act;
        public bool ok;
        /// <summary>The item that came out of the trunk.</summary>
        public byte kind;
        /// <summary>Litres put in the tank; or for a till, 1 if it's now open.</summary>
        public float amount;
    }

    /// <summary>Items that have been taken from the world and are gone for good: all of them, or the newest.</summary>
    public struct TakenMessage : NetworkMessage
    {
        public bool all;
        public long[] buildings;
        public int[] spots;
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
            NetworkServer.RegisterHandler<AskMessage>(Shared.Heard, false);
        }

        public override void OnStartClient()
        {
            NetworkClient.RegisterHandler<WorldMessage>(owner.OnWorldMessage, false);
            // The host's own phone is also a client, and hears nothing it didn't send itself.
            NetworkClient.RegisterHandler<PlayerMessage>(message => { if (!NetworkServer.active) Companion.Heard(message); }, false);
            NetworkClient.RegisterHandler<CarMessage>(message => { if (!NetworkServer.active) Companion.Heard(message); }, false);
            NetworkClient.RegisterHandler<AnswerMessage>(message => { if (!NetworkServer.active) Shared.Heard(message); }, false);
            NetworkClient.RegisterHandler<TakenMessage>(message => { if (!NetworkServer.active) Pickup.Heard(message); }, false);
        }

        public override void OnServerConnect(NetworkConnectionToClient conn)
        {
            // The host's own phone is also a "client", and already has the world.
            if (conn is LocalConnectionToClient) return;

            // Another phone already here? One that has gone quiet has dropped (its wifi, most likely), and the newcomer is
            // it coming back, so it takes the place. One still talking means the game is full.
            foreach (var other in new System.Collections.Generic.List<NetworkConnectionToClient>(NetworkServer.connections.Values))
            {
                if (other == conn || other is LocalConnectionToClient) continue;
                if (NetworkTime.localTime - other.lastMessageTime > Together.QuietAfter) other.Disconnect();
                else
                {
                    conn.Disconnect();
                    return;
                }
            }
            conn.Send(new WorldMessage { protocol = Together.Protocol, seed = owner.CurrentSeed });
            conn.Send(Pickup.AllTaken());
        }

        public override void OnClientDisconnect() => owner.OnClientDisconnected();

        public override void OnClientError(TransportError error, string reason) => owner.OnClientError(reason);
    }
}
