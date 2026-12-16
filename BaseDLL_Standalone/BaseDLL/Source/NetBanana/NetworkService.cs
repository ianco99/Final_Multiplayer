using System;
using System.Collections.Generic;
using ianco99.ToolBox.DataFlow;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Scheduling;
using ianco99.ToolBox.Services;
using NetBanana.Authority;
using NetBanana.Chat;
using NetBanana.Connections;
using NetBanana.Connections.Events;
using NetBanana.Disconnects;
using NetBanana.Disconnects.Events;
using NetBanana.Factory;
using NetBanana.Handshake;
using NetBanana.Logs;
using NetBanana.Messages.ArchitecturalTypes;
using NetBanana.Messages.FundamentalTypes;
using NetBanana.Packets;
using NetBanana.Ping;
using NetBanana.Ping.Events;
using NetBanana.Relay;
using NetBanana.Replay;
using NetBanana.RPC;
using NetBanana.Security;
using NetBanana.Session;
using NetBanana.Sync;
using NetBanana.Transport;
using NetBanana.Vault;

namespace NetBanana
{
    public sealed class NetworkService : IService, IInitable, ITickable, IDisposable
    {
        private const int SERVER_CONNECTION_ID = 0;
        private const int DISCONNECT_NOTIFY_COPIES = 3;
        private const int REPLAY_VIEWER_CLIENT_ID = -3;
        private const float RESEND_ROUND_TRIPS = 2f;

        public bool IsPersistance => false;

        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();
        private TaskerScheduler TaskerScheduler => ServiceProvider.Instance.GetService<TaskerScheduler>();
        private TransportFactory TransportFactory => ServiceProvider.Instance.GetService<TransportFactory>();
        private PeerRegistry PeerRegistry => ServiceProvider.Instance.GetService<PeerRegistry>();
        private PacketSender PacketSender => ServiceProvider.Instance.GetService<PacketSender>();
        private PacketReceiver PacketReceiver => ServiceProvider.Instance.GetService<PacketReceiver>();
        private HandshakeProtocol HandshakeProtocol => ServiceProvider.Instance.GetService<HandshakeProtocol>();
        private PingMonitor PingMonitor => ServiceProvider.Instance.GetService<PingMonitor>();
        private NetworkRandomRegistry NetworkRandomRegistry => ServiceProvider.Instance.GetService<NetworkRandomRegistry>();
        private NetworkAuthorityRegistry NetworkAuthority => ServiceProvider.Instance.GetService<NetworkAuthorityRegistry>();
        private SnapshotTaker SnapshotTaker => ServiceProvider.Instance.GetService<SnapshotTaker>();
        private NetworkFactory NetworkFactory => ServiceProvider.Instance.GetService<NetworkFactory>();
        private RPCMapper RPCMapper => ServiceProvider.Instance.GetService<RPCMapper>();
        private ReplayPlayer ReplayPlayer => ServiceProvider.Instance.GetService<ReplayPlayer>();
        private SessionController SessionController => ServiceProvider.Instance.GetService<SessionController>();
        private ChatModerator ChatModerator => ServiceProvider.Instance.GetService<ChatModerator>();
        private ReplayRecorder ReplayRecorder => ServiceProvider.Instance.GetService<ReplayRecorder>();
        private ChatFileUploader ChatFileUploader => ServiceProvider.Instance.GetService<ChatFileUploader>();
        private CriticalVault CriticalVault => ServiceProvider.Instance.GetService<CriticalVault>();

        private readonly NetworkSettings settings;
        private readonly List<TransportEvent> transportEvents;
        private readonly List<Peer> peersBuffer;
        private readonly List<byte[]> resendBuffer;

        private ITransport transport;
        private NetworkStartSettings startSettings;
        private bool isServer;
        private bool isRunning;
        private bool isHandshakeCompleted;
        private float now;
        private float connectSeconds;
        private NetworkSession session;
        private NetworkChat chat;

        public NetworkSettings Settings => settings;
        public NetworkSession Session => session;
        public NetworkChat Chat => chat;
        internal ITransport Transport => transport;
        public bool IsServer => isServer;
        public bool IsRunning => isRunning;
        public bool IsHandshakeCompleted => isHandshakeCompleted;
        public float Now => now;
        public int LocalClientID => NetworkAuthority.LocalClientID;
        public NetworkStartSettings StartSettings => startSettings;

        private float ConnectTimeoutSeconds => startSettings.IsMatchmakerConnection ? settings.MatchmakerConnectSeconds : settings.ServerConnectRetrySeconds;

        public NetworkService(NetworkSettings settings)
        {
            this.settings = settings;
            transportEvents = new List<TransportEvent>();
            peersBuffer = new List<Peer>();
            resendBuffer = new List<byte[]>();
        }

        public void Init()
        {
            ServiceProvider.Instance.AddService<TransportFactory>(new TransportFactory());
            ServiceProvider.Instance.AddService<PrimitiveMessageRegistry>(new PrimitiveMessageRegistry());
            ServiceProvider.Instance.AddService<NetworkRandomRegistry>(new NetworkRandomRegistry());
            ServiceProvider.Instance.AddService<PeerRegistry>(new PeerRegistry());
            ServiceProvider.Instance.AddService<PacketSender>(new PacketSender());
            ServiceProvider.Instance.AddService<PacketReceiver>(new PacketReceiver());
            ServiceProvider.Instance.AddService<HandshakeProtocol>(new HandshakeProtocol());
            ServiceProvider.Instance.AddService<PingMonitor>(new PingMonitor());
            ServiceProvider.Instance.AddService<NetworkAuthorityRegistry>(new NetworkAuthorityRegistry());
            ServiceProvider.Instance.AddService<NetFieldsCache>(new NetFieldsCache());
            ServiceProvider.Instance.AddService<NetMethodsCache>(new NetMethodsCache());
            ServiceProvider.Instance.AddService<ReplicationInbox>(new ReplicationInbox());
            ServiceProvider.Instance.AddService<SnapshotTaker>(new SnapshotTaker());
            ServiceProvider.Instance.AddService<RPCMapper>(new RPCMapper());
            ServiceProvider.Instance.AddService<NetworkFactory>(new NetworkFactory());
            ServiceProvider.Instance.AddService<RelayForwarder>(new RelayForwarder());
            ServiceProvider.Instance.AddService<ReplayRecorder>(new ReplayRecorder());
            ServiceProvider.Instance.AddService<ReplayPlayer>(new ReplayPlayer());
            ServiceProvider.Instance.AddService<BanRegistry>(new BanRegistry());
            ServiceProvider.Instance.AddService<ChatModerator>(new ChatModerator());
            ServiceProvider.Instance.AddService<ChatFileStore>(new ChatFileStore());
            ServiceProvider.Instance.AddService<ChatFileUploader>(new ChatFileUploader());
            ServiceProvider.Instance.AddService<CriticalVault>(new CriticalVault());
            ServiceProvider.Instance.AddService<SessionController>(new SessionController());

            NetworkFactory.Init();
            CriticalVault.Init();
            session = new NetworkSession();
            NetworkFactory.RegisterStaticModel(session);
            chat = new NetworkChat();
            NetworkFactory.RegisterStaticModel(chat);
            SessionController.Bind(session);
            ChatModerator.Bind(chat);
        }

        public void LateInit()
        {
        }

        public void StartServer(NetworkStartSettings startSettings)
        {
            this.startSettings = startSettings;
            isServer = true;
            isHandshakeCompleted = true;
            now = 0f;
            NetworkAuthority.Configure(true, startSettings.Authority, Peer.SERVER_CLIENT_ID, PeerRole.Server);

            transport = TransportFactory.Create(startSettings.Transport);
            transport.StartServer(startSettings.Port);
            isRunning = true;
            ReplayRecorder.Begin(now);

            NetBananaConsole.Log($"Server started on port {startSettings.Port} ({startSettings.Transport}, {startSettings.Authority})");
        }

        public void StartClient(NetworkStartSettings startSettings)
        {
            this.startSettings = startSettings;
            isServer = false;
            isHandshakeCompleted = false;
            now = 0f;
            connectSeconds = 0f;
            NetworkAuthority.Configure(false, startSettings.Authority, Peer.UNASSIGNED_CLIENT_ID, PeerRole.Unknown);

            transport = TransportFactory.Create(startSettings.Transport);
            transport.Connect(startSettings.Address, startSettings.Port);
            isRunning = true;

            NetBananaConsole.Log($"Client connecting to {startSettings.Address}:{startSettings.Port} ({startSettings.Transport})");
        }

        public void StartReplay(ReplayFile replayFile)
        {
            isServer = false;
            isHandshakeCompleted = true;
            now = 0f;
            transport = null;
            NetworkAuthority.Configure(false, (NetworkAuthorityMode)replayFile.Authority, REPLAY_VIEWER_CLIENT_ID, PeerRole.ReplayViewer);
            ReplayPlayer.Start(replayFile);
            isRunning = true;
        }

        public void CompleteHandshake(int localClientID, PeerRole localRole)
        {
            isHandshakeCompleted = true;
            NetworkAuthority.Configure(false, startSettings.Authority, localClientID, localRole);
            ReplayRecorder.Begin(now);

            if (startSettings.Purpose == HandshakePurpose.Reconnect && startSettings.Authority == NetworkAuthorityMode.ClientAuthoritative)
                SessionController.ExpectRestore();

            if (PeerRegistry.TryGetByConnection(SERVER_CONNECTION_ID, out Peer serverPeer))
                serverPeer.ResetPingTimer();
        }

        public void Tick(float deltaTime)
        {
            PullNetwork();
            PushNetwork(deltaTime);
        }

        public void PullNetwork()
        {
            if (!isRunning)
                return;

            if (transport != null)
            {
                transportEvents.Clear();
                transport.Poll(transportEvents);

                for (int i = 0; i < transportEvents.Count; i++)
                {
                    HandleTransportEvent(transportEvents[i]);

                    if (!isRunning)
                        return;
                }
            }

            SnapshotTaker.Pull(now);
            NetworkFactory.Reconcile();
        }

        public void PushNetwork(float deltaTime)
        {
            now += deltaTime;
            TaskerScheduler.Tick(deltaTime);

            if (!isRunning)
                return;

            ReplayPlayer.Tick(deltaTime);
            TickConnectTimeout(deltaTime);

            if (!isRunning)
                return;

            PingMonitor.Tick(deltaTime);

            if (!isRunning)
                return;

            SessionController.Tick(deltaTime);
            ChatFileUploader.Tick();
            SnapshotTaker.Push(deltaTime);
            ResendPending();
        }

        public void Disconnect(DisconnectReason reason)
        {
            if (!isRunning)
                return;

            PeerRegistry.CollectAdmitted(peersBuffer);

            for (int i = 0; i < peersBuffer.Count; i++)
            {
                SendDisconnectNotify(peersBuffer[i], reason, string.Empty);
            }

            CloseLocally();
        }

        public void Kick(int clientID, DisconnectReason reason, string text)
        {
            if (!PeerRegistry.TryGetByClient(clientID, out Peer peer))
                return;

            SendDisconnectNotify(peer, reason, text);
            RemovePeer(peer.ConnectionID, reason);
        }

        public void DropConnection(int connectionID)
        {
            if (!PeerRegistry.TryGetByConnection(connectionID, out Peer peer))
                return;

            RemovePeer(peer.ConnectionID, DisconnectReason.Rejected);
        }

        public void OnDisconnectNotify(Peer peer, int reason, string text)
        {
            if (isServer)
            {
                NetBananaConsole.Log($"Client {peer.ClientID} left voluntarily ({(DisconnectReason)reason})");
                RemovePeer(peer.ConnectionID, (DisconnectReason)reason);
                return;
            }

            NetBananaConsole.Warning($"Disconnected by server ({(DisconnectReason)reason}): {text}");
            EventBus.Raise<DisconnectedByServerEvent>(reason, text);
            CloseLocally();
        }

        public void OnPeerTimedOut(Peer peer)
        {
            NetBananaConsole.Warning($"Client {peer.ClientID} timed out (no ping for {settings.ServerTimeout} s)");
            SendDisconnectNotify(peer, DisconnectReason.TimedOut, "No ping received");
            RemovePeer(peer.ConnectionID, DisconnectReason.TimedOut);
        }

        public void OnConnectionLost(string cause)
        {
            NetBananaConsole.Warning($"Connection lost: {cause}");
            EventBus.Raise<ConnectionLostEvent>();
            CloseLocally();
        }

        public bool IsAbrupt(DisconnectReason reason) => reason == DisconnectReason.TimedOut || reason == DisconnectReason.ConnectionLost;

        public void CloseLocally()
        {
            if (!isRunning)
                return;

            isRunning = false;
            isHandshakeCompleted = false;

            if (transport != null)
            {
                transport.Close();
                transport = null;
            }

            List<Peer> allPeers = new List<Peer>(PeerRegistry.Peers);

            for (int i = 0; i < allPeers.Count; i++)
            {
                EventBus.Raise<PeerDisconnectedEvent>(allPeers[i].ConnectionID, allPeers[i].ClientID, (int)DisconnectReason.TransportClosed, allPeers[i].IsAdmitted);
            }

            PeerRegistry.Clear();
            NetworkRandomRegistry.Clear();
        }

        public void Dispose()
        {
            Disconnect(isServer ? DisconnectReason.ServerShutdown : DisconnectReason.Quit);
            CriticalVault.Dispose();
            SessionController.Dispose();
        }

        private void HandleTransportEvent(TransportEvent transportEvent)
        {
            if (transportEvent.Kind == TransportEventKind.Connected)
            {
                Peer peer = PeerRegistry.CreatePeer(transportEvent.ConnectionID);
                EventBus.Raise<PeerConnectedEvent>(transportEvent.ConnectionID);

                if (!isServer && transportEvent.ConnectionID == SERVER_CONNECTION_ID)
                {
                    PeerRegistry.Admit(peer, Peer.SERVER_CLIENT_ID, "Server", PeerRole.Server);
                    HandshakeProtocol.SendClientHandshake(peer, startSettings);
                }

                return;
            }

            if (transportEvent.Kind == TransportEventKind.Disconnected)
            {
                if (!isServer)
                {
                    OnConnectionLost($"the transport closed the connection to {startSettings.Address}:{startSettings.Port}");
                    return;
                }

                RemovePeer(transportEvent.ConnectionID, DisconnectReason.ConnectionLost);
                return;
            }

            if (PeerRegistry.TryGetByConnection(transportEvent.ConnectionID, out Peer sourcePeer))
                PacketReceiver.Receive(sourcePeer, transportEvent.Data);
        }

        private void RemovePeer(int connectionID, DisconnectReason reason)
        {
            if (!PeerRegistry.Remove(connectionID, out Peer removedPeer))
                return;

            NetworkRandomRegistry.Remove(connectionID);

            if (transport != null)
                transport.Disconnect(connectionID);

            if (removedPeer.IsAdmitted)
                RPCMapper.ForgetClient(removedPeer.ClientID);

            EventBus.Raise<PeerDisconnectedEvent>(connectionID, removedPeer.ClientID, (int)reason, removedPeer.IsAdmitted);

            if (isServer && removedPeer.IsAdmitted && IsAbrupt(reason))
                AnnounceAbruptDisconnect(removedPeer.ClientID);
        }

        private void AnnounceAbruptDisconnect(int disconnectedClientID)
        {
            PeerRegistry.CollectAdmitted(peersBuffer);

            for (int i = 0; i < peersBuffer.Count; i++)
            {
                PacketSender.SendMessage(peersBuffer[i], new NetDisconnectTimeout(disconnectedClientID), PacketMetadata.Critical);
            }
        }

        private void TickConnectTimeout(float deltaTime)
        {
            if (isServer || isHandshakeCompleted)
                return;

            connectSeconds += deltaTime;

            if (connectSeconds > ConnectTimeoutSeconds)
                OnConnectionLost($"no answer from {startSettings.Address}:{startSettings.Port} after {ConnectTimeoutSeconds} s");
        }

        private float GiveUpSecondsOf(Peer peer)
        {
            if (!isHandshakeCompleted)
                return ConnectTimeoutSeconds;

            return peer.IsAdmitted ? settings.ImportantGiveUpSeconds : settings.ServerConnectRetrySeconds;
        }

        private void SendDisconnectNotify(Peer peer, DisconnectReason reason, string text)
        {
            NetDisconnectNotify notify = new NetDisconnectNotify((int)reason, text);
            PacketSender.SendMessage(peer, notify, PacketMetadata.Critical);

            for (int i = 1; i < DISCONNECT_NOTIFY_COPIES; i++)
            {
                PacketSender.SendMessage(peer, notify, PacketMetadata.Simple);
            }
        }

        private void ResendPending()
        {
            List<Peer> peers = new List<Peer>(PeerRegistry.Peers);

            for (int i = 0; i < peers.Count; i++)
            {
                Peer peer = peers[i];

                if (peer.DeliveryChannel.HasExpiredImportant(now, GiveUpSecondsOf(peer)))
                {
                    if (!isServer)
                    {
                        OnConnectionLost("the server stopped acknowledging important packets");
                        return;
                    }

                    NetBananaConsole.Warning($"Connection {peer.ConnectionID} stopped acknowledging important packets, closing it");
                    RemovePeer(peer.ConnectionID, DisconnectReason.ConnectionLost);
                    continue;
                }

                float resendInterval = Math.Max(peer.RoundTripSeconds * RESEND_ROUND_TRIPS, settings.MinimumResendSeconds);
                resendBuffer.Clear();
                peer.DeliveryChannel.CollectResends(now, resendInterval, resendBuffer);

                for (int j = 0; j < resendBuffer.Count; j++)
                {
                    PacketSender.SendRaw(peer, resendBuffer[j]);
                }
            }
        }
    }
}
