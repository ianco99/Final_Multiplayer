using System.Collections.Generic;

namespace NetBanana.Packets.Delivery
{
    internal sealed class DeliveryChannel
    {
        private readonly ImportantSortableChannel importantSortableChannel;
        private readonly Dictionary<DeliveryStream, IStreamChannel> channelByStream;

        public IReadOnlyList<NetworkPacket> SavedCriticals => importantSortableChannel.SavedCriticals;
        public int PendingImportantCount => CountPendingAcknowledges();
        public int HeldImportantSortableCount => importantSortableChannel.WaitingCount;

        public DeliveryChannel()
        {
            importantSortableChannel = new ImportantSortableChannel();
            channelByStream = new Dictionary<DeliveryStream, IStreamChannel>
            {
                { DeliveryStream.Simple, new SimpleChannel() },
                { DeliveryStream.Important, new ImportantChannel() },
                { DeliveryStream.ImportantSortable, importantSortableChannel },
            };
        }

        public uint TakeNextPacketID(DeliveryStream stream)
        {
            return channelByStream[stream].TakeNextPacketID();
        }

        public void RegisterSent(NetworkPacket packet, byte[] serializedPacket, float now)
        {
            ChannelOf(packet).RegisterSent(packet, serializedPacket, now);
        }

        public void Acknowledge(DeliveryStream stream, uint packetID)
        {
            channelByStream[stream].Acknowledge(packetID);
        }

        public uint FirstMissingPacketID(DeliveryStream stream)
        {
            return channelByStream[stream].FirstMissingPacketID;
        }

        public void CollectResends(float now, float resendInterval, List<byte[]> resends)
        {
            foreach (IStreamChannel channel in channelByStream.Values)
            {
                channel.CollectResends(now, resendInterval, resends);
            }
        }

        public bool HasExpiredImportant(float now, float giveUpSeconds)
        {
            foreach (IStreamChannel channel in channelByStream.Values)
            {
                if (channel.HasExpired(now, giveUpSeconds))
                    return true;
            }

            return false;
        }

        public bool Receive(NetworkPacket packet, List<NetworkPacket> readyToExecute)
        {
            return ChannelOf(packet).Receive(packet, readyToExecute);
        }

        private IStreamChannel ChannelOf(NetworkPacket packet)
        {
            return channelByStream[NetworkPacket.StreamOf(packet.Tier)];
        }

        private int CountPendingAcknowledges()
        {
            int pendingCount = 0;

            foreach (IStreamChannel channel in channelByStream.Values)
            {
                pendingCount += channel.PendingAcknowledgeCount;
            }

            return pendingCount;
        }
    }
}
