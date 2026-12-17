using System.Collections.Generic;
using ianco99.ToolBox.Services;
using NetBanana.Connections;

namespace NetBanana.Authority
{
    public sealed class NetworkAuthorityRegistry : IService
    {
        public const int NO_CLIENT_ID = int.MinValue;

        public bool IsPersistance => false;

        private readonly Dictionary<uint, int> ownerClientIDByRootID;
        private readonly HashSet<uint> ownerAuthorityRootIDs;
        private readonly Stack<int> invokingClientIDs;
        private bool isServer;
        private NetworkAuthorityMode mode;
        private int localClientID;
        private PeerRole localRole;
        private int restoringClientID;

        public bool IsServer => isServer;
        public NetworkAuthorityMode Mode => mode;
        public int LocalClientID => localClientID;
        public PeerRole LocalRole => localRole;
        public int RestoringClientID => restoringClientID;
        public int InvokingClientID => invokingClientIDs.Count > 0 ? invokingClientIDs.Peek() : localClientID;

        public NetworkAuthorityRegistry()
        {
            ownerClientIDByRootID = new Dictionary<uint, int>();
            ownerAuthorityRootIDs = new HashSet<uint>();
            invokingClientIDs = new Stack<int>();
            localClientID = Peer.UNASSIGNED_CLIENT_ID;
            localRole = PeerRole.Unknown;
            restoringClientID = NO_CLIENT_ID;
        }

        public void Configure(bool isServer, NetworkAuthorityMode mode, int localClientID, PeerRole localRole)
        {
            this.isServer = isServer;
            this.mode = mode;
            this.localClientID = localClientID;
            this.localRole = localRole;
        }

        public void SetOwner(uint rootID, int ownerClientID, bool isOwnerAuthority)
        {
            ownerClientIDByRootID[rootID] = ownerClientID;

            if (isOwnerAuthority)
                ownerAuthorityRootIDs.Add(rootID);
            else
                ownerAuthorityRootIDs.Remove(rootID);
        }

        public void RemoveOwner(uint rootID)
        {
            ownerClientIDByRootID.Remove(rootID);
            ownerAuthorityRootIDs.Remove(rootID);
        }

        public void SetRestoringClient(int clientID)
        {
            restoringClientID = clientID;
        }

        public void PushInvokingClient(int clientID)
        {
            invokingClientIDs.Push(clientID);
        }

        public void PopInvokingClient()
        {
            if (invokingClientIDs.Count > 0)
                invokingClientIDs.Pop();
        }

        public int OwnerOf(uint rootID)
        {
            return ownerClientIDByRootID.TryGetValue(rootID, out int ownerClientID) ? ownerClientID : Peer.SERVER_CLIENT_ID;
        }

        public bool IsKnownRoot(uint rootID) => ownerClientIDByRootID.ContainsKey(rootID);

        public int AuthorityClientOf(uint rootID)
        {
            int ownerClientID = OwnerOf(rootID);

            if (ownerAuthorityRootIDs.Contains(rootID))
                return ownerClientID;

            if (mode == NetworkAuthorityMode.ServerAuthoritative)
                return Peer.SERVER_CLIENT_ID;

            return ownerClientID;
        }

        public bool IsLocalAuthority(uint rootID)
        {
            //Spectador o replay
            if (localRole == PeerRole.Spectator || localRole == PeerRole.ReplayViewer)
                return false;

            //reconectando
            if (!isServer && restoringClientID != NO_CLIENT_ID && restoringClientID == localClientID)
                return false;

            int authorityClientID = AuthorityClientOf(rootID);
            return isServer ? authorityClientID == Peer.SERVER_CLIENT_ID : authorityClientID == localClientID;
        }

        public bool CanAcceptWrite(uint rootID, int authorClientID)
        {
            if (localRole == PeerRole.ReplayViewer)
                return true;

            if (!isServer && restoringClientID != NO_CLIENT_ID && restoringClientID == localClientID)
                return true;

            int authorityClientID = AuthorityClientOf(rootID);

            if (authorClientID == authorityClientID)
                return true;

            bool isRestoringOwnerRoot = isServer && restoringClientID != NO_CLIENT_ID && OwnerOf(rootID) == restoringClientID;
            return isRestoringOwnerRoot;
        }

        public void Clear()
        {
            ownerClientIDByRootID.Clear();
            ownerAuthorityRootIDs.Clear();
            invokingClientIDs.Clear();
            restoringClientID = NO_CLIENT_ID;
        }
    }
}
