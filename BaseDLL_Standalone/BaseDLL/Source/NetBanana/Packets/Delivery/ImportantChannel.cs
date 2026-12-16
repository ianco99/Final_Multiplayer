using System.Collections.Generic;

namespace NetBanana.Packets.Delivery
{
    internal sealed class ImportantChannel : ComplexChannel
    {
        private readonly ReceiveWindow receiveWindow;

        public override uint FirstMissingPacketID => receiveWindow.NextExpectedID;

        public ImportantChannel()
        {
            receiveWindow = new ReceiveWindow();
        }

        public override bool Receive(NetworkPacket packet, List<NetworkPacket> readyToExecute)
        {
            if (receiveWindow.TryAccept(packet.PacketID))
                readyToExecute.Add(packet);

            return true;
        }
    }
}
