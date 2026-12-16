using System.Collections.Generic;

namespace NetBanana.Packets.Delivery
{
    internal interface IStreamChannel
    {
        uint FirstMissingPacketID { get; }
        int PendingAcknowledgeCount { get; }

        uint TakeNextPacketID();
        void RegisterSent(NetworkPacket packet, byte[] serializedPacket, float now);
        void Acknowledge(uint packetID);
        void CollectResends(float now, float resendInterval, List<byte[]> resends);
        bool HasExpired(float now, float giveUpSeconds);
        bool Receive(NetworkPacket packet, List<NetworkPacket> readyToExecute);
    }
}
