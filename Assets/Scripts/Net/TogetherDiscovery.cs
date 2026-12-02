using System.Net;
using Mirror;
using Mirror.Discovery;

namespace ShortDrive
{
    /// <summary>What a host answers when a phone shouts "anyone playing?" on the network.</summary>
    public struct TogetherResponse : NetworkMessage
    {
        // Filled in by the phone that hears it; not sent.
        public IPEndPoint EndPoint { get; set; }

        public long serverId;
        public int protocol;
        public int players;
        public ushort port;
    }

    /// <summary>
    /// Finding games on the local network with Mirror's discovery: a host answers a UDP broadcast with its details. One of
    /// these listens (the host) and one asks (a phone looking for a game); <see cref="Together"/> owns both.
    /// </summary>
    public class TogetherDiscovery : NetworkDiscoveryBase<ServerRequest, TogetherResponse>
    {
        /// <summary>On the asking side: a game answered.</summary>
        public System.Action<TogetherResponse> Heard;
        /// <summary>On the listening side: what to say about this game.</summary>
        public System.Func<TogetherResponse> Describe;

        // Both phones have to agree on this one, and nothing else on the network should.
        public const long Handshake = 0x53445256_47414D45L;

        void Awake()
        {
            secretHandshake = Handshake;
        }

        // A phone with no graphics (a test run from a shell) would start answering by itself; this one waits to be asked.
        public override void Start()
        {
            try { base.Start(); }
            catch (System.Exception e) { UnityEngine.Debug.LogWarning("Discovery: " + e.Message); }
        }

        protected override TogetherResponse ProcessRequest(ServerRequest request, IPEndPoint endpoint)
        {
            var response = Describe();
            response.serverId = ServerId;
            return response;
        }

        protected override ServerRequest GetRequest() => new ServerRequest();

        protected override void ProcessResponse(TogetherResponse response, IPEndPoint endpoint)
        {
            response.EndPoint = endpoint;
            Heard?.Invoke(response);
        }
    }
}
