using System.Collections.Generic;
using ianco99.ToolBox.Services;
using NetBanana.Connections;
using NetBanana.Logs;
using NetBanana.Messages.FundamentalTypes;
using NetBanana.Messages.Handlers;
using NetBanana.Security;
using NetBanana.Sync;
using NetBanana.Transport;

namespace NetBanana.Packets
{
    internal sealed class PacketReceiver : IService
    {
        public bool IsPersistance => false;

        private NetworkService NetworkService => ServiceProvider.Instance.GetService<NetworkService>();
        private PacketSender PacketSender => ServiceProvider.Instance.GetService<PacketSender>();
        private NetworkRandomRegistry NetworkRandomRegistry => ServiceProvider.Instance.GetService<NetworkRandomRegistry>();
        private PrimitiveMessageRegistry PrimitiveMessageRegistry => ServiceProvider.Instance.GetService<PrimitiveMessageRegistry>();
        private ReplicationInbox ReplicationInbox => ServiceProvider.Instance.GetService<ReplicationInbox>();

        private readonly Dictionary<int, IMessageHandler> handlerByPacketType;
        private readonly List<NetworkPacket> readyPackets;
        private int corruptedPacketCount;

        public int CorruptedPacketCount => corruptedPacketCount;

        public PacketReceiver()
        {
            readyPackets = new List<NetworkPacket>();
            handlerByPacketType = new Dictionary<int, IMessageHandler>
            {
                { PacketType.HandshakeClient.Value, new HandShakeHandler() },
                { PacketType.HandshakeServer.Value, new HandShakeAcknowledgeHandler() },
                { PacketType.Ping.Value, new PingHandler() },
                { PacketType.Pong.Value, new PongHandler() },
                { PacketType.DisconnectNotify.Value, new DisconnectNotifyHandler() },
                { PacketType.DisconnectTimeout.Value, new DisconnectTimeoutHandler() },
                { PacketType.RPC.Value, new RPCHandler() },
            };
        }

        public void Receive(Peer peer, byte[] data)
        {
            ITransport transport = NetworkService.Transport;

            if (transport == null)
                return;

            if (!NetworkPacket.TryDeserialize(data, transport.RequiresIntegrityCheck, out NetworkPacket packet))
            {
                corruptedPacketCount++;
                NetBananaConsole.Warning($"Corrupted packet received and declined (connection {peer.ConnectionID})");
                return;
            }

            if (packet.IsAcknowledge)
            {
                peer.DeliveryChannel.Acknowledge(packet.Stream, packet.PacketID);
                return;
            }

            if (!peer.IsAdmitted && !IsHandshake(packet.PacketType))
                return;

            if (NetworkService.IsServer)
                packet = packet.WithClientID(peer.ClientID);

            if (packet.IsEncrypted)
            {
                if (NetworkRandomRegistry.HasDiscardedIV(peer.ConnectionID, packet))
                {
                    if (packet.Stream != DeliveryStream.Simple)
                        PacketSender.SendAcknowledge(peer, packet);

                    return;
                }

                uint firstMissingPacketID = peer.DeliveryChannel.FirstMissingPacketID(packet.Stream);

                if (!NetworkRandomRegistry.TryDecrypt(peer.ConnectionID, packet, firstMissingPacketID, out byte[] plainPayload))
                {
                    NetBananaConsole.Warning($"Encrypted packet {packet.PacketType} from connection {peer.ConnectionID} could not be decrypted");
                    return;
                }

                packet = packet.WithPayload(false, plainPayload);
            }

            readyPackets.Clear();

            if (peer.DeliveryChannel.Receive(packet, readyPackets))
                PacketSender.SendAcknowledge(peer, packet);

            NetworkRandomRegistry.ForgetReceivedIVsBefore(peer.ConnectionID, packet.Stream, peer.DeliveryChannel.FirstMissingPacketID(packet.Stream));

            for (int i = 0; i < readyPackets.Count; i++)
            {
                Execute(peer, readyPackets[i]);
            }
        }

        private void Execute(Peer peer, NetworkPacket packet)
        {
            if (packet.PacketType.IsPrimitive)
            {
                if (!PrimitiveMessageRegistry.TryDecode(packet.PacketType, packet.Payload, out uint[] path, out object value) || path.Length == 0)
                {
                    NetBananaConsole.Warning($"Primitive message {packet.PacketType} from connection {peer.ConnectionID} has no valid path");
                    return;
                }

                ReplicationInbox.Enqueue(new ReplicationMessage(path, value, packet.Metadata, packet.ClientID, packet.PacketID, peer.ConnectionID));
                return;
            }

            if (handlerByPacketType.TryGetValue(packet.PacketType.Value, out IMessageHandler handler))
                handler.Handle(peer, packet);
        }

        private static bool IsHandshake(PacketType packetType)
        {
            return packetType == PacketType.HandshakeClient || packetType == PacketType.HandshakeServer;
        }
    }
}
