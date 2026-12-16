using System.Collections.Generic;
using ianco99.ToolBox.Services;

namespace NetBanana.Connections
{
    public sealed class PeerRegistry : IService
    {
        public bool IsPersistance => false;

        private readonly Dictionary<int, Peer> peerByConnectionID;
        private readonly Dictionary<int, Peer> peerByClientID;
        private readonly List<Peer> peers;

        public IReadOnlyList<Peer> Peers => peers;

        public PeerRegistry()
        {
            peerByConnectionID = new Dictionary<int, Peer>();
            peerByClientID = new Dictionary<int, Peer>();
            peers = new List<Peer>();
        }

        public Peer CreatePeer(int connectionID)
        {
            if (peerByConnectionID.TryGetValue(connectionID, out Peer existingPeer))
                return existingPeer;

            Peer peer = new Peer(connectionID);
            peerByConnectionID.Add(connectionID, peer);
            peers.Add(peer);
            return peer;
        }

        public void Admit(Peer peer, int clientID, string name, PeerRole role)
        {
            peer.Admit(clientID, name, role);
            peerByClientID[clientID] = peer;
        }

        public bool TryGetByConnection(int connectionID, out Peer peer) => peerByConnectionID.TryGetValue(connectionID, out peer);
        public bool TryGetByClient(int clientID, out Peer peer) => peerByClientID.TryGetValue(clientID, out peer);

        public bool Remove(int connectionID, out Peer removedPeer)
        {
            if (!peerByConnectionID.TryGetValue(connectionID, out removedPeer))
                return false;

            peerByConnectionID.Remove(connectionID);
            peers.Remove(removedPeer);

            if (removedPeer.IsAdmitted && peerByClientID.TryGetValue(removedPeer.ClientID, out Peer clientPeer) && clientPeer == removedPeer)
                peerByClientID.Remove(removedPeer.ClientID);

            removedPeer.Dispose();
            return true;
        }

        public void CollectAdmitted(List<Peer> admittedPeers)
        {
            admittedPeers.Clear();

            for (int i = 0; i < peers.Count; i++)
            {
                if (peers[i].IsAdmitted)
                    admittedPeers.Add(peers[i]);
            }
        }

        public void Clear()
        {
            for (int i = 0; i < peers.Count; i++)
            {
                peers[i].Dispose();
            }

            peerByConnectionID.Clear();
            peerByClientID.Clear();
            peers.Clear();
        }
    }
}
