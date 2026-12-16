using System;
using System.Collections.Generic;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Services;
using NetBanana.Connections.Events;
using NetBanana.Packets;
using NetBanana.Packets.Delivery;

namespace NetBanana.Connections
{
    public sealed class Peer : IDisposable
    {
        public const int SERVER_CLIENT_ID = -1;
        public const int UNASSIGNED_CLIENT_ID = -2;

        private const float INITIAL_ROUND_TRIP_SECONDS = 0.1f;

        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();

        //Local connection map
        private readonly int connectionID;
        
        private readonly DeliveryChannel deliveryChannel;
        //Shared-agreed ID
        private int clientID;
        private string name;
        private PeerRole role;
        private bool isAdmitted;
        private float secondsSincePing;
        private float roundTripSeconds;

        public int ConnectionID => connectionID;
        internal DeliveryChannel DeliveryChannel => deliveryChannel;
        public int ClientID => clientID;
        public string Name => name;
        public PeerRole Role => role;
        public bool IsAdmitted => isAdmitted;
        public float SecondsSincePing => secondsSincePing;
        public float RoundTripSeconds => roundTripSeconds;

        public Peer(int connectionID)
        {
            this.connectionID = connectionID;
            deliveryChannel = new DeliveryChannel();
            clientID = UNASSIGNED_CLIENT_ID;
            name = string.Empty;
            role = PeerRole.Unknown;
            isAdmitted = false;
            secondsSincePing = 0f;
            roundTripSeconds = INITIAL_ROUND_TRIP_SECONDS;
        }

        public void Admit(int clientID, string name, PeerRole role)
        {
            this.clientID = clientID;
            this.name = name;
            this.role = role;
            isAdmitted = true;
            secondsSincePing = 0f;
        }

        public void AddPingTime(float deltaTime)
        {
            secondsSincePing += deltaTime;
        }

        public void ResetPingTimer()
        {
            secondsSincePing = 0f;
        }

        public void SetRoundTrip(float seconds)
        {
            roundTripSeconds = seconds;
        }

        public void Dispose()
        {
            if (!ServiceProvider.Instance.ContainsService<EventBus>())
                return;

            IReadOnlyList<NetworkPacket> savedCriticals = deliveryChannel.SavedCriticals;
            List<CriticalPacketRecord> criticalPackets = new List<CriticalPacketRecord>(savedCriticals.Count);

            for (int i = 0; i < savedCriticals.Count; i++)
            {
                NetworkPacket savedCritical = savedCriticals[i];
                criticalPackets.Add(new CriticalPacketRecord(savedCritical.PacketID, savedCritical.PacketType.Value, savedCritical.ClientID, savedCritical.Payload));
            }

            EventBus.Raise<PeerDisposedEvent>(connectionID, clientID, name, criticalPackets);
        }
    }
}
