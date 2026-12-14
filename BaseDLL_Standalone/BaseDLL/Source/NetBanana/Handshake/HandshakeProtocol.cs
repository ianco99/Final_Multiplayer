using ianco99.ToolBox.Events;
using ianco99.ToolBox.Scheduling;
using ianco99.ToolBox.Services;
using NetBanana.Connections;
using NetBanana.Connections.Events;
using NetBanana.Handshake.Events;
using NetBanana.Logs;
using NetBanana.Messages.ArchitecturalTypes;
using NetBanana.Packets;
using NetBanana.Security;

namespace NetBanana.Handshake
{
    public sealed class HandshakeProtocol : IService
    {
        private const float REJECTED_PEER_REMOVAL_SECONDS = 1f;
        private const int REJECTION_COPIES = 3;

        public bool IsPersistance => false;

        private NetworkService NetworkService => ServiceProvider.Instance.GetService<NetworkService>();
        private PeerRegistry PeerRegistry => ServiceProvider.Instance.GetService<PeerRegistry>();
        private PacketSender PacketSender => ServiceProvider.Instance.GetService<PacketSender>();
        private NetworkRandomRegistry NetworkRandomRegistry => ServiceProvider.Instance.GetService<NetworkRandomRegistry>();
        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();
        private TaskerScheduler TaskerScheduler => ServiceProvider.Instance.GetService<TaskerScheduler>();

        private IHandshakePolicy policy;
        private int nextClientID;

        public HandshakeProtocol()
        {
            policy = new AcceptPlayersHandshakePolicy();
            nextClientID = 0;
        }

        public void SetPolicy(IHandshakePolicy policy)
        {
            this.policy = policy;
        }

        public void SendClientHandshake(Peer serverPeer, NetworkStartSettings settings)
        {
            NetHandShake handShake = new NetHandShake(settings.PlayerName, (int)settings.RequestedGameAuthority,
                (int)settings.RequestedGameTransport, (int)settings.Purpose, settings.MatchID);
            PacketSender.SendMessage(serverPeer, handShake, PacketMetadata.Critical);
        }

        internal void OnClientHandshake(Peer peer, NetHandShake handShake)
        {
            if (!NetworkService.IsServer || peer.IsAdmitted)
                return;

            if (handShake.ProtocolVersion != NetHandShake.PROTOCOL_VERSION)
            {
                Reject(peer, HandshakeDecision.Reject(HandshakeRejectReason.VersionMismatch, "Protocol version mismatch"));
                return;
            }

            HandshakeRequest request = new HandshakeRequest(peer.ConnectionID, handShake.ClientName,
                (NetworkAuthorityMode)handShake.Authority, handShake.Transport, (HandshakePurpose)handShake.Purpose, handShake.MatchID);
            HandshakeDecision decision = policy.Evaluate(request);

            if (!decision.IsAccepted)
            {
                Reject(peer, decision);
                return;
            }

            int clientID = decision.ClientID == HandshakeDecision.AUTOMATIC_CLIENT_ID ? TakeNextClientID() : decision.ClientID;
            long connectionSeed = NetworkRandomRegistry.CreateConnectionSeed();

            PeerRegistry.Admit(peer, clientID, handShake.ClientName, decision.Role);
            PacketSender.SendMessage(peer, new NetHandshakeAcknowledge(true, (int)HandshakeRejectReason.None, clientID,
                (int)decision.Role, connectionSeed, string.Empty), PacketMetadata.Critical);
            NetworkRandomRegistry.Configure(peer.ConnectionID, connectionSeed, NetworkService.IsServer);

            NetBananaConsole.Log($"Admitted {handShake.ClientName} as client {clientID} ({decision.Role}, purpose {request.Purpose})");
            EventBus.Raise<PeerAdmittedEvent>(peer.ConnectionID, clientID, handShake.ClientName, (int)decision.Role, handShake.Purpose, handShake.MatchID);
        }

        internal void OnServerHandshake(Peer peer, NetHandshakeAcknowledge acknowledge)
        {
            if (NetworkService.IsServer || NetworkService.IsHandshakeCompleted)
                return;

            if (!acknowledge.IsAccepted)
            {
                NetBananaConsole.Warning($"Handshake rejected ({(HandshakeRejectReason)acknowledge.RejectReason}): {acknowledge.Text}");
                EventBus.Raise<HandshakeRejectedEvent>(acknowledge.RejectReason, acknowledge.Text);
                NetworkService.CloseLocally();
                return;
            }

            NetworkRandomRegistry.Configure(peer.ConnectionID, acknowledge.ConnectionSeed, NetworkService.IsServer);
            NetworkService.CompleteHandshake(acknowledge.ClientID, (PeerRole)acknowledge.Role);
            NetBananaConsole.Log($"Handshake accepted, local client id {acknowledge.ClientID}");
            EventBus.Raise<HandshakeAcceptedEvent>(acknowledge.ClientID, acknowledge.Role);
        }

        public void ReserveClientID(int clientID)
        {
            if (clientID >= nextClientID)
                nextClientID = clientID + 1;
        }

        private int TakeNextClientID()
        {
            int clientID = nextClientID;
            nextClientID++;
            return clientID;
        }

        private void Reject(Peer peer, HandshakeDecision decision)
        {
            NetBananaConsole.Warning($"Rejected handshake from connection {peer.ConnectionID}: {decision.RejectReason} {decision.Text}");
            NetHandshakeAcknowledge rejection = new NetHandshakeAcknowledge(false, (int)decision.RejectReason, Peer.UNASSIGNED_CLIENT_ID, 0, 0, decision.Text);

            for (int i = 0; i < REJECTION_COPIES; i++)
            {
                PacketSender.SendMessage(peer, rejection, PacketMetadata.Simple);
            }

            int connectionID = peer.ConnectionID;
            TaskerScheduler.Schedule(() => NetworkService.DropConnection(connectionID), REJECTED_PEER_REMOVAL_SECONDS);
        }
    }
}
