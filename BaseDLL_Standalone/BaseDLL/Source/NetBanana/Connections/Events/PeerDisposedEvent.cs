using System.Collections.Generic;
using ianco99.ToolBox.Events;
using NetBanana.Packets;

namespace NetBanana.Connections.Events
{
    public struct PeerDisposedEvent : IEvent
    {
        public int connectionID;
        public int clientID;
        public string peerName;
        public List<CriticalPacketRecord> criticalPackets;

        public void Assign(params object[] parameters)
        {
            connectionID = (int)parameters[0];
            clientID = (int)parameters[1];
            peerName = parameters[2] as string;
            criticalPackets = parameters[3] as List<CriticalPacketRecord>;
        }

        public void Reset()
        {
            connectionID = default(int);
            clientID = default(int);
            peerName = default(string);
            criticalPackets = default(List<CriticalPacketRecord>);
        }
    }
}
