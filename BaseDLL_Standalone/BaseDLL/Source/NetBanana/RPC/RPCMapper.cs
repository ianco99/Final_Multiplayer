using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ianco99.ToolBox.Services;
using NetBanana.Authority;
using NetBanana.Chat;
using NetBanana.Connections;
using NetBanana.Factory;
using NetBanana.Logs;
using NetBanana.Packets;
using NetBanana.Replay;
using NetBanana.Sync;

namespace NetBanana.RPC
{
    internal sealed class RPCMapper : IService
    {
        private const string HARMONY_ID = "NetBanana.RPC";

        public bool IsPersistance => false;

        private NetworkService NetworkService => ServiceProvider.Instance.GetService<NetworkService>();
        private NetworkAuthorityRegistry NetworkAuthority => ServiceProvider.Instance.GetService<NetworkAuthorityRegistry>();
        private NetworkFactory NetworkFactory => ServiceProvider.Instance.GetService<NetworkFactory>();
        private SnapshotTaker SnapshotTaker => ServiceProvider.Instance.GetService<SnapshotTaker>();
        private PeerRegistry PeerRegistry => ServiceProvider.Instance.GetService<PeerRegistry>();
        private PacketSender PacketSender => ServiceProvider.Instance.GetService<PacketSender>();
        private NetMethodsCache NetMethodsCache => ServiceProvider.Instance.GetService<NetMethodsCache>();
        private ReplayRecorder ReplayRecorder => ServiceProvider.Instance.GetService<ReplayRecorder>();

        private static Harmony harmony;

        private readonly Dictionary<(int callerClientID, uint rootID, uint rpcID), uint> lastSortableCallIDByKey;
        private readonly List<(int callerClientID, uint rootID, uint rpcID)> forgottenKeysBuffer;
        private readonly List<Peer> audienceBuffer;
        private uint nextCallID;
        private InvocationToken pendingToken;
        private bool hasPendingToken;

        public RPCMapper()
        {
            lastSortableCallIDByKey = new Dictionary<(int callerClientID, uint rootID, uint rpcID), uint>();
            forgottenKeysBuffer = new List<(int callerClientID, uint rootID, uint rpcID)>();
            audienceBuffer = new List<Peer>();
            nextCallID = 0;

            if (harmony == null)
                harmony = new Harmony(HARMONY_ID);
        }

        public void PatchRPCs(Type rootType)
        {
            IReadOnlyList<RPCData> rpcs = NetMethodsCache.GetRPCs(rootType);

            for (int i = 0; i < rpcs.Count; i++)
            {
                if (IsPatched(rpcs[i].Method))
                    continue;

                HarmonyMethod prefix = new HarmonyMethod(typeof(RPCHarmonyPatch).GetMethod(nameof(RPCHarmonyPatch.Prefix)));
                harmony.Patch(rpcs[i].Method, prefix: prefix);
            }
        }

        public bool OnLocalInvocation(object instance, MethodBase method, object[] arguments)
        {
            //Invocacion pendiente
            if (hasPendingToken && ReferenceEquals(pendingToken.instance, instance) && pendingToken.method == method)
            {
                InvocationToken token = pendingToken;
                hasPendingToken = false;

                if (token.shouldMirror)
                    SendCall(token.rootID, token.rpc, arguments, RPCCallKind.Mirror);

                return true;
            }

            //No conectado
            if (!NetworkService.IsRunning || !NetworkFactory.TryGetNetworkID(instance, out uint rootID))
                return true;

            //No tiene FieldInfo mappeado
            if (!NetMethodsCache.TryGetRPC(instance.GetType(), method, out RPCData rpc))
                return true;

            PeerRole localRole = NetworkAuthority.LocalRole;

            //soy replay
            if (localRole == PeerRole.ReplayViewer)
                return false;

            //Soy autoridad
            if (NetworkAuthority.IsLocalAuthority(rootID))
            {
                if (rpc.Target == RPCTarget.Everyone)
                    SendCall(rootID, rpc, arguments, RPCCallKind.Mirror);

                return true;
            }

            if (localRole == PeerRole.Spectator && rpc.Method.DeclaringType != typeof(NetworkChat))
                return false;

            SendCall(rootID, rpc, arguments, RPCCallKind.Request);
            return false;
        }

        public void OnCallReceived(RPCCall call)
        {
            Dispatch(call);
        }

        public void ForgetClient(int clientID)
        {
            forgottenKeysBuffer.Clear();

            foreach ((int callerClientID, uint rootID, uint rpcID) key in lastSortableCallIDByKey.Keys)
            {
                if (key.callerClientID == clientID)
                    forgottenKeysBuffer.Add(key);
            }

            for (int i = 0; i < forgottenKeysBuffer.Count; i++)
            {
                lastSortableCallIDByKey.Remove(forgottenKeysBuffer[i]);
            }
        }

        private static bool IsPatched(MethodBase method)
        {
            Patches patches = Harmony.GetPatchInfo(method);

            if (patches == null)
                return false;

            foreach (string owner in patches.Owners)
            {
                if (owner == HARMONY_ID)
                    return true;
            }

            return false;
        }

        private void SendCall(uint rootID, RPCData rpc, object[] arguments, RPCCallKind kind)
        {
            uint callID = nextCallID;
            nextCallID++;

            bool isEncrypted = (rpc.Metadata & PacketMetadata.Encrypted) != 0;
            PacketMetadata callMetadata = NetworkPacket.MetadataOf(rpc.Tier, isEncrypted);
            RPCCall call = new RPCCall(rootID, rpc.ID, callID, NetworkAuthority.LocalClientID, kind, arguments, rpc.ParameterTypes, callMetadata);

            CollectCallAudience(rootID, kind, audienceBuffer);

            for (int i = 0; i < audienceBuffer.Count; i++)
            {
                PacketSender.SendRPC(audienceBuffer[i], call);
            }

            if (kind == RPCCallKind.Mirror)
                ReplayRecorder.RecordCall(call, NetworkService.Now);
        }

        private void CollectCallAudience(uint rootID, RPCCallKind kind, List<Peer> peers)
        {
            PeerRegistry.CollectAdmitted(peers);

            if (!NetworkAuthority.IsServer)
                return;

            if (kind == RPCCallKind.Mirror)
            {
                if (SnapshotTaker.IsOwnerOnly(rootID))
                    KeepOnly(peers, NetworkAuthority.OwnerOf(rootID));

                return;
            }

            KeepOnly(peers, NetworkAuthority.AuthorityClientOf(rootID));
        }

        private static void KeepOnly(List<Peer> peers, int clientID)
        {

            for (int i = peers.Count - 1; i >= 0; i--)
            {
                if (peers[i].ClientID != clientID)
                    peers.RemoveAt(i);
            }
        }

        private void Dispatch(RPCCall call)
        {
            //el modelo existe
            if (!NetworkFactory.TryGetModel(call.RootID, out object instance))
            {
                NetBananaConsole.Warning($"RPC {call.RPCID} for unknown root {call.RootID} dropped");
                return;
            }

            //Existe el rpc
            if (!NetMethodsCache.TryGetRPC(instance.GetType(), call.RPCID, out RPCData rpc))
            {
                NetBananaConsole.Warning($"{instance.GetType().Name} has no RPC {call.RPCID}");
                return;
            }

            if (!CanRun(call, rpc, out bool shouldMirror))
                return;

            if (rpc.Tier == DeliveryTier.Sortable && !IsNewestSortableCall(call))
                return;

            if (!call.HasArgumentsOf(rpc.ParameterTypes))
            {
                NetBananaConsole.Warning($"RPC {rpc.Method.Name} on root {call.RootID} from client {call.CallerClientID} brought arguments that do not match its parameters");
                return;
            }

            if (call.Kind == RPCCallKind.Mirror)
                ReplayRecorder.RecordCall(call, NetworkService.Now);

            pendingToken = new InvocationToken(instance, rpc.Method, call.RootID, rpc, shouldMirror);
            hasPendingToken = true;
            NetworkAuthority.PushInvokingClient(call.CallerClientID);

            try
            {
                rpc.Method.Invoke(instance, call.Arguments);
            }
            finally
            {
                NetworkAuthority.PopInvokingClient();
                hasPendingToken = false;
            }
        }

        private bool CanRun(RPCCall call, RPCData rpc, out bool shouldMirror)
        {
            shouldMirror = false;
            int authorityClientID = NetworkAuthority.AuthorityClientOf(call.RootID);
            bool isLocalAuthority = NetworkAuthority.IsLocalAuthority(call.RootID);

            if (call.Kind == RPCCallKind.Mirror)
            {
                if (call.CallerClientID == authorityClientID && !isLocalAuthority)
                    return true;

                NetBananaConsole.Warning($"Mirror of {rpc.Method.Name} from client {call.CallerClientID} dropped: authority is {authorityClientID}");
                return false;
            }

            if (NetworkAuthority.LocalRole == PeerRole.ReplayViewer)
                return false;

            if (!isLocalAuthority)
            {
                NetBananaConsole.Warning($"Request {rpc.Method.Name} from client {call.CallerClientID} dropped: authority is {authorityClientID}");
                return false;
            }

            if (IsSpectator(call.CallerClientID) && rpc.Method.DeclaringType != typeof(NetworkChat))
            {
                NetBananaConsole.Warning($"Spectator {call.CallerClientID} cannot call {rpc.Method.Name}");
                return false;
            }

            shouldMirror = rpc.Target == RPCTarget.Everyone;
            return true;
        }

        private bool IsNewestSortableCall(RPCCall call)
        {
            (int callerClientID, uint rootID, uint rpcID) key = (call.CallerClientID, call.RootID, call.RPCID);

            if (lastSortableCallIDByKey.TryGetValue(key, out uint lastCallID) && call.CallID <= lastCallID)
                return false;

            lastSortableCallIDByKey[key] = call.CallID;
            return true;
        }

        private bool IsSpectator(int clientID)
        {
            return PeerRegistry.TryGetByClient(clientID, out Peer peer) && peer.Role == PeerRole.Spectator;
        }

        private readonly struct InvocationToken
        {
            public readonly object instance;
            public readonly MethodBase method;
            public readonly uint rootID;
            public readonly RPCData rpc;
            public readonly bool shouldMirror;

            public InvocationToken(object instance, MethodBase method, uint rootID, RPCData rpc, bool shouldMirror)
            {
                this.instance = instance;
                this.method = method;
                this.rootID = rootID;
                this.rpc = rpc;
                this.shouldMirror = shouldMirror;
            }
        }
    }
}
