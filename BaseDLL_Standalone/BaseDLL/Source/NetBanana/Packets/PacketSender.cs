using ianco99.ToolBox.Services;
using NetBanana.Connections;
using NetBanana.Messages;
using NetBanana.Messages.ArchitecturalTypes;
using NetBanana.Messages.FundamentalTypes;
using NetBanana.RPC;
using NetBanana.Security;
using NetBanana.Sync;
using NetBanana.Transport;

namespace NetBanana.Packets
{
    internal sealed class PacketSender : IService
    {
        public bool IsPersistance => false;

        private NetworkService NetworkService => ServiceProvider.Instance.GetService<NetworkService>();
        private NetworkRandomRegistry NetworkRandomRegistry => ServiceProvider.Instance.GetService<NetworkRandomRegistry>();
        private PrimitiveMessageRegistry PrimitiveMessageRegistry => ServiceProvider.Instance.GetService<PrimitiveMessageRegistry>();

        public void SendMessage(Peer peer, NetMessage message, PacketMetadata metadata)
        {
            Send(peer, message.PacketType, metadata, NetworkService.LocalClientID, message.Serialize());
        }

        public void SendReplication(Peer peer, ReplicationMessage message, int authorClientID)
        {
            byte[] payload = PrimitiveMessageRegistry.Encode(message.Path, message.Value, message.ValueType, out PacketType packetType);
            Send(peer, packetType, message.Metadata, authorClientID, payload);
        }

        public void SendRPC(Peer peer, RPCCall call)
        {
            Send(peer, PacketType.RPC, call.Metadata, call.CallerClientID, new NetRPC(call).Serialize());
        }

        private void Send(Peer peer, PacketType packetType, PacketMetadata metadata, int authorClientID, byte[] payload)
        {
            ITransport transport = NetworkService.Transport;

            if (transport == null)
                return;

            DeliveryTier tier = NetworkPacket.ResolveTier(metadata);
            DeliveryStream stream = NetworkPacket.StreamOf(tier);
            bool isEncrypted = (metadata & PacketMetadata.Encrypted) != 0 && payload.Length > 0 && packetType.IsSyncMessage &&NetworkRandomRegistry.IsConfigured(peer.ConnectionID);
            uint packetID = peer.DeliveryChannel.TakeNextPacketID(stream);
            byte[] wirePayload = isEncrypted
                ? NetworkRandomRegistry.Encrypt(peer.ConnectionID, packetType, stream, packetID, payload)
                : payload;

            NetworkPacket packet = new NetworkPacket(isEncrypted, packetType, NetworkPacket.MetadataOf(tier, isEncrypted), packetID, authorClientID, wirePayload);
            byte[] serializedPacket = packet.Serialize(transport.RequiresIntegrityCheck);

            transport.Send(peer.ConnectionID, serializedPacket);
            peer.DeliveryChannel.RegisterSent(packet, serializedPacket, NetworkService.Now);
        }

        public void SendAcknowledge(Peer peer, NetworkPacket receivedPacket)
        {
            ITransport transport = NetworkService.Transport;

            if (transport == null)
                return;

            PacketMetadata acknowledgeMetadata = NetworkPacket.MetadataOf(receivedPacket.Tier, false) | PacketMetadata.Acknowledge;
            NetworkPacket acknowledge = new NetworkPacket(false, receivedPacket.PacketType, acknowledgeMetadata, receivedPacket.PacketID, NetworkService.LocalClientID, null);
            transport.Send(peer.ConnectionID, acknowledge.Serialize(transport.RequiresIntegrityCheck));
        }

        public void SendRaw(Peer peer, byte[] serializedPacket)
        {
            ITransport transport = NetworkService.Transport;

            if (transport != null)
                transport.Send(peer.ConnectionID, serializedPacket);
        }
    }
}
