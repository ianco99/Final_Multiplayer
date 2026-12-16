using System.Collections.Generic;

namespace NetBanana.Packets.Delivery
{
    internal abstract class ComplexChannel : IStreamChannel
    {
        private const float CRITICAL_RESEND_FACTOR = 0.5f;

        private readonly Dictionary<uint, PendingPacket> pendingAckPackets;
        private readonly List<uint> pendingKeysBuffer;
        private uint nextOutgoingID;

        public abstract uint FirstMissingPacketID { get; }
        public int PendingAcknowledgeCount => pendingAckPackets.Count;

        protected ComplexChannel()
        {
            pendingAckPackets = new Dictionary<uint, PendingPacket>();
            pendingKeysBuffer = new List<uint>();
            nextOutgoingID = 0;
        }

        public uint TakeNextPacketID()
        {
            uint packetID = nextOutgoingID;
            nextOutgoingID = packetID + 1;
            return packetID;
        }

        public virtual void RegisterSent(NetworkPacket packet, byte[] serializedPacket, float now)
        {
            pendingAckPackets[packet.PacketID] = new PendingPacket(serializedPacket, now, packet.Tier == DeliveryTier.Critical);
        }

        public void Acknowledge(uint packetID)
        {
            pendingAckPackets.Remove(packetID);
        }

        public void CollectResends(float now, float resendInterval, List<byte[]> resends)
        {
            pendingKeysBuffer.Clear();

            foreach (KeyValuePair<uint, PendingPacket> pending in pendingAckPackets)
            {
                float interval = pending.Value.isCritical ? resendInterval * CRITICAL_RESEND_FACTOR : resendInterval;

                if (now - pending.Value.lastSentTime >= interval)
                    pendingKeysBuffer.Add(pending.Key);
            }

            for (int i = 0; i < pendingKeysBuffer.Count; i++)
            {
                PendingPacket pending = pendingAckPackets[pendingKeysBuffer[i]];
                resends.Add(pending.serializedPacket);
                pendingAckPackets[pendingKeysBuffer[i]] = pending.WithLastSentTime(now);
            }
        }

        public bool HasExpired(float now, float giveUpSeconds)
        {
            foreach (KeyValuePair<uint, PendingPacket> pending in pendingAckPackets)
            {
                if (now - pending.Value.firstSentTime > giveUpSeconds)
                    return true;
            }

            return false;
        }

        public abstract bool Receive(NetworkPacket packet, List<NetworkPacket> readyToExecute);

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
