using System.Collections.Generic;

namespace NetBanana.Packets.Delivery
{
    internal sealed class SimpleChannel : IStreamChannel
    {
        private readonly Dictionary<int, uint> lastSortableIDByPacketType;
        private uint nextOutgoingID;

        public uint FirstMissingPacketID => 0;
        public int PendingAcknowledgeCount => 0;

        public SimpleChannel()
        {
            lastSortableIDByPacketType = new Dictionary<int, uint>();
            nextOutgoingID = 0;
        }

        public uint TakeNextPacketID()
        {
            uint packetID = nextOutgoingID;
            nextOutgoingID = packetID + 1;
            return packetID;
        }

        public void RegisterSent(NetworkPacket packet, byte[] serializedPacket, float now)
        {
        }

        public void Acknowledge(uint packetID)
        {
        }

        public void CollectResends(float now, float resendInterval, List<byte[]> resends)
        {
        }

        public bool HasExpired(float now, float giveUpSeconds)
        {
            return false;
        }

        public bool Receive(NetworkPacket packet, List<NetworkPacket> readyToExecute)
        {
            if (packet.Tier == DeliveryTier.Sortable && !packet.PacketType.IsSyncMessage && !IsNewestSortable(packet))
                return false;

            readyToExecute.Add(packet);
            return false;
        }

        private bool IsNewestSortable(NetworkPacket packet)
        {
            int typeValue = packet.PacketType.Value;

            if (lastSortableIDByPacketType.TryGetValue(typeValue, out uint lastPacketID) && packet.PacketID <= lastPacketID)
                return false;

            lastSortableIDByPacketType[typeValue] = packet.PacketID;
            return true;
        }
    }
}
