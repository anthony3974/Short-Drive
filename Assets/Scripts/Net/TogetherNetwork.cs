using Mirror;

namespace ShortDrive
{
    /// <summary>The first thing a host tells a phone that joins: which version of the game this is, and the world to build.</summary>
    public struct WorldMessage : NetworkMessage
    {
        public int protocol;
        public int seed;
    }

    /// <summary>
    /// Mirror's network manager, set up for two phones (the host and one more). It makes no player objects of its own: what the
    /// players do is added step by step, and this only carries the host's messages to <see cref="Together"/>.
    /// </summary>
    public class TogetherNetwork : NetworkManager
    {
        public Together owner;

        public override void OnStartClient() => NetworkClient.RegisterHandler<WorldMessage>(owner.OnWorldMessage, false);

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
