using System.Collections.Generic;
using ianco99.ToolBox.Services;
using NetBanana.Authority;
using NetBanana.Connections;
using NetBanana.Logs;
using NetBanana.Packets;
using NetBanana.Relay;
using NetBanana.Replay;
using NetBanana.RPC;

namespace NetBanana.Sync
{
    internal sealed class SnapshotTaker : IService
    {
        public bool IsPersistance => false;

        private NetworkService NetworkService => ServiceProvider.Instance.GetService<NetworkService>();
        private NetworkAuthorityRegistry NetworkAuthority => ServiceProvider.Instance.GetService<NetworkAuthorityRegistry>();
        private PeerRegistry PeerRegistry => ServiceProvider.Instance.GetService<PeerRegistry>();
        private PacketSender PacketSender => ServiceProvider.Instance.GetService<PacketSender>();
        private ReplicationInbox ReplicationInbox => ServiceProvider.Instance.GetService<ReplicationInbox>();
        private RPCMapper RPCMapper => ServiceProvider.Instance.GetService<RPCMapper>();
        private RelayForwarder RelayForwarder => ServiceProvider.Instance.GetService<RelayForwarder>();
        private ReplayRecorder ReplayRecorder => ServiceProvider.Instance.GetService<ReplayRecorder>();

        private readonly Dictionary<uint, SyncRoot> rootByID;
        private readonly List<uint> rootIDs;
        private readonly Dictionary<uint, List<PendingMessage>> pendingByRootID;
        private readonly Dictionary<string, uint> lastAppliedSortableIDByPath;
        private readonly RootSnapshot rootSnapshot;
        private readonly ReplicationBinder replicationBinder;
        private readonly List<ReplicationMessage> outgoingMessagesBuffer;
        private readonly List<Peer> audienceBuffer;
        private readonly List<uint> expiredRootIDs;
        private uint nextStaticRootID;
        private float secondsSinceSync;

        public IReadOnlyList<uint> RootIDs => rootIDs;

        public SnapshotTaker()
        {
            rootByID = new Dictionary<uint, SyncRoot>();
            rootIDs = new List<uint>();
            pendingByRootID = new Dictionary<uint, List<PendingMessage>>();
            lastAppliedSortableIDByPath = new Dictionary<string, uint>();
            rootSnapshot = new RootSnapshot();
            replicationBinder = new ReplicationBinder();
            outgoingMessagesBuffer = new List<ReplicationMessage>();
            audienceBuffer = new List<Peer>();
            expiredRootIDs = new List<uint>();
            nextStaticRootID = 0;
        }

        public uint RegisterStaticRoot(object root)
        {
            uint rootID = nextStaticRootID;
            nextStaticRootID++;
            RegisterRoot(rootID, root, false);
            return rootID;
        }

        public void RegisterRoot(uint rootID, object root, bool isOwnerOnly)
        {
            if (rootByID.ContainsKey(rootID))
            {
                NetBananaConsole.Error($"Root {rootID} is already registered");
                return;
            }

            rootByID.Add(rootID, new SyncRoot(root, isOwnerOnly));
            InsertSorted(rootID);
            FlushPending(rootID);
        }

        public void UnregisterRoot(uint rootID)
        {
            if (!rootByID.Remove(rootID))
                return;

            rootIDs.Remove(rootID);
            pendingByRootID.Remove(rootID);
            replicationBinder.ForgetRoot(rootID);
        }

        public bool HasRoot(uint rootID) => rootByID.ContainsKey(rootID);

        public bool IsOwnerOnly(uint rootID) => rootByID.TryGetValue(rootID, out SyncRoot syncRoot) && syncRoot.isOwnerOnly;

        public bool TryGetRoot(uint rootID, out object root)
        {
            if (rootByID.TryGetValue(rootID, out SyncRoot syncRoot))
            {
                root = syncRoot.instance;
                return true;
            }

            root = null;
            return false;
        }

        public void ResetSenderState(uint rootID)
        {
            if (rootByID.TryGetValue(rootID, out SyncRoot syncRoot))
                syncRoot.senderNode = new Node();
        }

        public void ResetAllSenderStates()
        {
            for (int i = 0; i < rootIDs.Count; i++)
            {
                rootByID[rootIDs[i]].senderNode = new Node();
            }
        }

        public void Pull(float now)
        {
            while (ReplicationInbox.TryDequeue(out InboxEntry entry))
            {
                if (entry.IsCall)
                    RouteCall(entry.Call);
                else
                    Route(entry.Replication, now);
            }

            ExpirePending(now);
        }

        public void Push(float now, float deltaTime)
        {
            secondsSinceSync += deltaTime;
            float syncInterval = 1f / NetworkService.Settings.SyncTickRate;

            if (secondsSinceSync < syncInterval)
                return;

            secondsSinceSync = 0f;

            for (int i = 0; i < rootIDs.Count; i++)
            {
                uint rootID = rootIDs[i];

                if (!NetworkAuthority.IsLocalAuthority(rootID))
                    continue;

                SyncRoot syncRoot = rootByID[rootID];
                outgoingMessagesBuffer.Clear();
                rootSnapshot.Diff(rootID, syncRoot.instance, syncRoot.senderNode, now, NetworkService.Settings.SimpleRefreshSeconds, outgoingMessagesBuffer);
                SendMessages(rootID, syncRoot, outgoingMessagesBuffer, null);
            }
        }

        public void PushFullState(uint rootID, Peer target)
        {
            if (!rootByID.TryGetValue(rootID, out SyncRoot syncRoot))
                return;

            if (syncRoot.isOwnerOnly && NetworkAuthority.OwnerOf(rootID) != target.ClientID)
                return;

            outgoingMessagesBuffer.Clear();
            rootSnapshot.CollectFullState(rootID, syncRoot.instance, outgoingMessagesBuffer);
            SendMessages(rootID, syncRoot, outgoingMessagesBuffer, target);
        }

        public void PushFullStateOfAll(Peer target)
        {
            for (int i = 0; i < rootIDs.Count; i++)
            {
                if (NetworkAuthority.IsLocalAuthority(rootIDs[i]))
                    PushFullState(rootIDs[i], target);
            }
        }

        public void SendMessages(uint rootID, List<ReplicationMessage> messages, Peer onlyTarget)
        {
            if (!rootByID.TryGetValue(rootID, out SyncRoot syncRoot))
                return;

            SendMessages(rootID, syncRoot, messages, onlyTarget);
        }

        public void ApplyWrite(ReplicationMessage message, object root)
        {
            replicationBinder.Apply(root, message);
        }

        private void SendMessages(uint rootID, SyncRoot syncRoot, List<ReplicationMessage> messages, Peer onlyTarget)
        {
            audienceBuffer.Clear();

            if (onlyTarget != null)
                audienceBuffer.Add(onlyTarget);
            else
                CollectAudience(rootID, syncRoot, audienceBuffer);

            int authorClientID = NetworkAuthority.LocalClientID;

            for (int i = 0; i < messages.Count; i++)
            {
                for (int j = 0; j < audienceBuffer.Count; j++)
                {
                    PacketSender.SendReplication(audienceBuffer[j], messages[i], authorClientID);
                }

                ReplayRecorder.RecordSent(messages[i], authorClientID, NetworkService.Now);
            }
        }

        private void CollectAudience(uint rootID, SyncRoot syncRoot, List<Peer> peers)
        {
            PeerRegistry.CollectAdmitted(peers);

            if (!NetworkAuthority.IsServer || !syncRoot.isOwnerOnly)
                return;

            int ownerClientID = NetworkAuthority.OwnerOf(rootID);

            for (int i = peers.Count - 1; i >= 0; i--)
            {
                if (peers[i].ClientID != ownerClientID)
                    peers.RemoveAt(i);
            }
        }

        private void Route(ReplicationMessage message, float now)
        {
            if (RelayForwarder.TryForward(message))
                return;

            if (!rootByID.TryGetValue(message.RootID, out SyncRoot syncRoot))
            {
                AddPending(message, now);
                return;
            }

            ApplyIncomingWrite(message, syncRoot);
        }

        private void RouteCall(RPCCall call)
        {
            if (RelayForwarder.TryForward(call))
                return;

            RPCMapper.OnCallReceived(call);
        }

        private void ApplyIncomingWrite(ReplicationMessage message, SyncRoot syncRoot)
        {
            if (!NetworkAuthority.CanAcceptWrite(message.RootID, message.AuthorClientID))
            {
                NetBananaConsole.Warning($"Write to root {message.RootID} from client {message.AuthorClientID} rejected: not its authority");
                return;
            }

            if (NetworkPacket.ResolveTier(message.Metadata) == DeliveryTier.Sortable && !IsNewestForPath(message))
                return;

            replicationBinder.Apply(syncRoot.instance, message);
            ReplayRecorder.RecordExecuted(message, NetworkService.Now);
        }

        private bool IsNewestForPath(ReplicationMessage message)
        {
            string key = message.SourceConnectionID.ToString() + message.PathKey;

            if (lastAppliedSortableIDByPath.TryGetValue(key, out uint lastPacketID) && message.PacketID <= lastPacketID)
                return false;

            lastAppliedSortableIDByPath[key] = message.PacketID;
            return true;
        }

        private void AddPending(ReplicationMessage message, float now)
        {
            if (!pendingByRootID.TryGetValue(message.RootID, out List<PendingMessage> pendingMessages))
            {
                pendingMessages = new List<PendingMessage>();
                pendingByRootID.Add(message.RootID, pendingMessages);
            }

            pendingMessages.Add(new PendingMessage(message, now));
        }

        private void FlushPending(uint rootID)
        {
            if (!pendingByRootID.TryGetValue(rootID, out List<PendingMessage> pendingMessages))
                return;

            pendingByRootID.Remove(rootID);
            SyncRoot syncRoot = rootByID[rootID];

            for (int i = 0; i < pendingMessages.Count; i++)
            {
                ApplyIncomingWrite(pendingMessages[i].message, syncRoot);
            }
        }

        private void ExpirePending(float now)
        {
            expiredRootIDs.Clear();
            float pendingSeconds = NetworkService.Settings.PendingRootSeconds;

            foreach (KeyValuePair<uint, List<PendingMessage>> pending in pendingByRootID)
            {
                if (pending.Value.Count > 0 && now - pending.Value[0].receivedTime > pendingSeconds)
                    expiredRootIDs.Add(pending.Key);
            }

            for (int i = 0; i < expiredRootIDs.Count; i++)
            {
                NetBananaConsole.Warning($"Dropped {pendingByRootID[expiredRootIDs[i]].Count} messages for unknown root {expiredRootIDs[i]}");
                pendingByRootID.Remove(expiredRootIDs[i]);
            }
        }

        private void InsertSorted(uint rootID)
        {
            int index = rootIDs.Count;

            while (index > 0 && rootIDs[index - 1] > rootID)
            {
                index--;
            }

            rootIDs.Insert(index, rootID);
        }

        private sealed class SyncRoot
        {
            public readonly object instance;
            public readonly bool isOwnerOnly;
            public Node senderNode;

            public SyncRoot(object instance, bool isOwnerOnly)
            {
                this.instance = instance;
                this.isOwnerOnly = isOwnerOnly;
                senderNode = new Node();
            }
        }

        private readonly struct PendingMessage
        {
            public readonly ReplicationMessage message;
            public readonly float receivedTime;

            public PendingMessage(ReplicationMessage message, float receivedTime)
            {
                this.message = message;
                this.receivedTime = receivedTime;
            }
        }
    }
}
