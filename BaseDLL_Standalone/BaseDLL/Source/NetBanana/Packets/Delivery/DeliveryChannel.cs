using System.Collections.Generic;

namespace NetBanana.Packets.Delivery
{
    internal sealed class DeliveryChannel
    {
        private const int STREAM_COUNT = 3;
        private const float CRITICAL_RESEND_FACTOR = 0.5f;

        private readonly uint[] nextOutgoingIDByStream;
        private readonly Dictionary<(DeliveryStream stream, uint packetID), PendingPacket> pendingByKey;
        private readonly List<(DeliveryStream stream, uint packetID)> pendingKeysBuffer;
        private readonly List<NetworkPacket> savedCriticals;
        private readonly ReceiveWindow importantWindow;
        private readonly SortedDictionary<uint, NetworkPacket> heldImportantSortable;
        private readonly Dictionary<int, uint> lastSortableIDByPacketType;
        private uint nextImportantSortableID;

        public IReadOnlyList<NetworkPacket> SavedCriticals => savedCriticals;
        public int PendingImportantCount => pendingByKey.Count;
        public int HeldImportantSortableCount => heldImportantSortable.Count;

        public DeliveryChannel()
        {
            nextOutgoingIDByStream = new uint[STREAM_COUNT];
            pendingByKey = new Dictionary<(DeliveryStream stream, uint packetID), PendingPacket>();
            pendingKeysBuffer = new List<(DeliveryStream stream, uint packetID)>();
            savedCriticals = new List<NetworkPacket>();
            importantWindow = new ReceiveWindow();
            heldImportantSortable = new SortedDictionary<uint, NetworkPacket>();
            lastSortableIDByPacketType = new Dictionary<int, uint>();
            nextImportantSortableID = 0;
        }

        public uint TakeNextPacketID(DeliveryStream stream)
        {
            uint packetID = nextOutgoingIDByStream[(int)stream];
            nextOutgoingIDByStream[(int)stream] = packetID + 1;
            return packetID;
        }

        public void RegisterSent(NetworkPacket packet, byte[] serializedPacket, float now)
        {
            DeliveryTier tier = packet.Tier;

            if (tier == DeliveryTier.Critical)
                savedCriticals.Add(packet);

            DeliveryStream stream = NetworkPacket.StreamOf(tier);

            if (stream == DeliveryStream.Simple)
                return;

            pendingByKey[(stream, packet.PacketID)] = new PendingPacket(serializedPacket, now, tier == DeliveryTier.Critical);
        }

        public void Acknowledge(DeliveryStream stream, uint packetID)
        {
            pendingByKey.Remove((stream, packetID));
        }

        public uint FirstMissingPacketID(DeliveryStream stream)
        {
            if (stream == DeliveryStream.Important)
                return importantWindow.NextExpectedID;

            if (stream == DeliveryStream.ImportantSortable)
                return nextImportantSortableID;

            return 0;
        }

        public void CollectResends(float now, float resendInterval, List<byte[]> resends)
        {
            pendingKeysBuffer.Clear();

            foreach (KeyValuePair<(DeliveryStream stream, uint packetID), PendingPacket> pending in pendingByKey)
            {
                float interval = pending.Value.isCritical ? resendInterval * CRITICAL_RESEND_FACTOR : resendInterval;

                if (now - pending.Value.lastSentTime >= interval)
                    pendingKeysBuffer.Add(pending.Key);
            }

            for (int i = 0; i < pendingKeysBuffer.Count; i++)
            {
                PendingPacket pending = pendingByKey[pendingKeysBuffer[i]];
                resends.Add(pending.serializedPacket);
                pendingByKey[pendingKeysBuffer[i]] = pending.WithLastSentTime(now);
            }
        }

        public bool HasExpiredImportant(float now, float giveUpSeconds)
        {
            foreach (KeyValuePair<(DeliveryStream stream, uint packetID), PendingPacket> pending in pendingByKey)
            {
                if (now - pending.Value.firstSentTime > giveUpSeconds)
                    return true;
            }

            return false;
        }

        public bool Receive(NetworkPacket packet, List<NetworkPacket> readyToExecute)
        {
            DeliveryTier tier = packet.Tier;
            DeliveryStream stream = NetworkPacket.StreamOf(tier);

            if (stream == DeliveryStream.Simple)
            {
                if (tier == DeliveryTier.Sortable && !packet.PacketType.IsSyncMessage && !IsNewestSortable(packet))
                    return false;

                readyToExecute.Add(packet);
                return false;
            }

            if (stream == DeliveryStream.Important)
            {
                if (importantWindow.TryAccept(packet.PacketID))
                    readyToExecute.Add(packet);

                return true;
            }

            ReceiveImportantSortable(packet, readyToExecute);
            return true;
        }

        private void ReceiveImportantSortable(NetworkPacket packet, List<NetworkPacket> readyToExecute)
        {
            if (packet.PacketID < nextImportantSortableID)
                return;

            if (packet.PacketID > nextImportantSortableID)
            {
                if (!heldImportantSortable.ContainsKey(packet.PacketID))
                    heldImportantSortable.Add(packet.PacketID, packet);

                return;
            }

            readyToExecute.Add(packet);
            nextImportantSortableID++;

            while (heldImportantSortable.TryGetValue(nextImportantSortableID, out NetworkPacket heldPacket))
            {
                heldImportantSortable.Remove(nextImportantSortableID);
                readyToExecute.Add(heldPacket);
                nextImportantSortableID++;
            }
        }

        private bool IsNewestSortable(NetworkPacket packet)
        {
            int typeValue = packet.PacketType.Value;

            if (lastSortableIDByPacketType.TryGetValue(typeValue, out uint lastPacketID) && packet.PacketID <= lastPacketID)
                return false;

            lastSortableIDByPacketType[typeValue] = packet.PacketID;
            return true;
        }

        private readonly struct PendingPacket
        {
            public readonly byte[] serializedPacket;
            public readonly float firstSentTime;
            public readonly float lastSentTime;
            public readonly bool isCritical;

            public PendingPacket(byte[] serializedPacket, float now, bool isCritical)
            {
                this.serializedPacket = serializedPacket;
                firstSentTime = now;
                lastSentTime = now;
                this.isCritical = isCritical;
            }

            private PendingPacket(byte[] serializedPacket, float firstSentTime, float lastSentTime, bool isCritical)
            {
                this.serializedPacket = serializedPacket;
                this.firstSentTime = firstSentTime;
                this.lastSentTime = lastSentTime;
                this.isCritical = isCritical;
            }

            public PendingPacket WithLastSentTime(float now)
            {
                return new PendingPacket(serializedPacket, firstSentTime, now, isCritical);
            }
        }
    }
}
