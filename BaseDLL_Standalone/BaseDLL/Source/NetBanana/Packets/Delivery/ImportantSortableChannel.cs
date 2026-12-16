using System.Collections.Generic;

namespace NetBanana.Packets.Delivery
{
    internal sealed class ImportantSortableChannel : ComplexChannel
    {
        private readonly List<NetworkPacket> savedCriticalPackets;
        private readonly SortedDictionary<uint, NetworkPacket> waitingImportantSortables;
        private uint nextImportantSortableID;

        public IReadOnlyList<NetworkPacket> SavedCriticals => savedCriticalPackets;
        public int WaitingCount => waitingImportantSortables.Count;
        public override uint FirstMissingPacketID => nextImportantSortableID;

        public ImportantSortableChannel()
        {
            savedCriticalPackets = new List<NetworkPacket>();
            waitingImportantSortables = new SortedDictionary<uint, NetworkPacket>();
            nextImportantSortableID = 0;
        }

        public override void RegisterSent(NetworkPacket packet, byte[] serializedPacket, float now)
        {
            if (packet.Tier == DeliveryTier.Critical)
                savedCriticalPackets.Add(packet);

            base.RegisterSent(packet, serializedPacket, now);
        }

        public override bool Receive(NetworkPacket packet, List<NetworkPacket> readyToExecute)
        {
            if (packet.PacketID < nextImportantSortableID)
                return true;

            if (packet.PacketID > nextImportantSortableID)
            {
                if (!waitingImportantSortables.ContainsKey(packet.PacketID))
                    waitingImportantSortables.Add(packet.PacketID, packet);

                return true;
            }

            readyToExecute.Add(packet);
            nextImportantSortableID++;

            while (waitingImportantSortables.TryGetValue(nextImportantSortableID, out NetworkPacket heldPacket))
            {
                waitingImportantSortables.Remove(nextImportantSortableID);
                readyToExecute.Add(heldPacket);
                nextImportantSortableID++;
            }

            return true;
        }
    }
}
