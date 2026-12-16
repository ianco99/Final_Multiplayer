using System;
using System.IO;
using ianco99.ToolBox.Blueprints;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Scheduling;
using ianco99.ToolBox.Services;
using NetBanana;
using NetBanana.Chat;
using NetBanana.Connections;
using NetBanana.Factory;
using NetBanana.Handshake;
using NetBanana.Logs;
using NetBanana.Matchmaking;
using NetBanana.Replay;
using NetBanana.Session;
using NetBanana.Vault;
using Shooter.Architecture.Controllers;
using Shooter.Architecture.Data;

namespace Shooter.Architecture.Gameplay
{
    public sealed class ShooterGameplay : IDisposable
    {
        private const int DEFAULT_EXPECTED_PLAYERS = 2;

        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();
        private NetworkService NetworkService => ServiceProvider.Instance.GetService<NetworkService>();
        private NetworkFactory NetworkFactory => ServiceProvider.Instance.GetService<NetworkFactory>();
        private HandshakeProtocol HandshakeProtocol => ServiceProvider.Instance.GetService<HandshakeProtocol>();
        private ChatModerator ChatModerator => ServiceProvider.Instance.GetService<ChatModerator>();
        private SessionController SessionController => ServiceProvider.Instance.GetService<SessionController>();
        private ReplayRecorder ReplayRecorder => ServiceProvider.Instance.GetService<ReplayRecorder>();
        private CriticalVault CriticalVault => ServiceProvider.Instance.GetService<CriticalVault>();
        private GameTables GameTables => ServiceProvider.Instance.GetService<GameTables>();
        private PlayerRoster PlayerRoster => ServiceProvider.Instance.GetService<PlayerRoster>();

        private MatchControllerArchitecture matchController;
        private WeaponControllerArchitecture weaponController;
        private DamageControllerArchitecture damageController;
        private PowerUpControllerArchitecture powerUpController;
        private BuffControllerArchitecture buffController;
        private string mapID;
        private NetworkAuthorityMode authority;
        private int transport;

        public string MapID => mapID;

        public ShooterGameplay(string blueprintsFolder)
        {
            mapID = string.Empty;

            ServiceProvider.Instance.AddService<EventBus>(new EventBus());
            ServiceProvider.Instance.AddService<TaskerScheduler>(new TaskerScheduler());
            ServiceProvider.Instance.AddService<BlueprintFieldsCache>(new BlueprintFieldsCache());
            ServiceProvider.Instance.AddService<BlueprintRegistry>(new BlueprintRegistry(blueprintsFolder));
            ServiceProvider.Instance.AddService<BlueprintBinder>(new BlueprintBinder());
            ServiceProvider.Instance.AddService<GameTables>(new GameTables());
            ServiceProvider.Instance.AddService<NetworkService>(new NetworkService(new NetworkSettings()));
            ServiceProvider.Instance.AddService<PlayerRoster>(new PlayerRoster());
        }

        public void Init()
        {
            NetworkService.Settings.LoadFromTable();
            NetworkService.Init();
            NetworkFactory.RegisterAssembly(typeof(ShooterGameplay).Assembly);
            GameTables.Init();
            PlayerRoster.Init();

            matchController = new MatchControllerArchitecture();
            weaponController = new WeaponControllerArchitecture();
            damageController = new DamageControllerArchitecture();
            powerUpController = new PowerUpControllerArchitecture();
            buffController = new BuffControllerArchitecture();
        }

        public void LateInit()
        {
            NetworkService.LateInit();
        }

        public void StartServer(ServerLaunchArguments arguments)
        {
            SetMatch(arguments.MapID, NetworkAuthorityMode.ServerAuthoritative, (int)arguments.Transport);
            int expectedPlayers = arguments.PlayerNames.Count > 0 ? arguments.PlayerNames.Count : DEFAULT_EXPECTED_PLAYERS;

            HandshakeProtocol.SetPolicy(new SessionHandshakePolicy(NetworkAuthorityMode.ServerAuthoritative));
            ChatModerator.UseStorage(arguments);
            CriticalVault.SetFolder(arguments.CriticalVaultFolder);
            SessionController.Configure(expectedPlayers, arguments.PlayerNames, arguments.ReconnectWindowSeconds, arguments.MatchEndGraceSeconds, mapID);
            NetworkService.StartServer(NetworkStartSettings.ForServer(arguments.Transport, arguments.Port, NetworkAuthorityMode.ServerAuthoritative));
            NetBananaConsole.Log($"Authoritative server for match {arguments.MatchID} on port {arguments.Port} over {arguments.Transport}, map {mapID}");
        }

        public void StartClient(NetworkStartSettings startSettings, string mapID, string criticalVaultFolder)
        {
            SetMatch(mapID, startSettings.Authority, (int)startSettings.Transport);
            CriticalVault.SetFolder(criticalVaultFolder);
            NetworkService.StartClient(startSettings);
        }

        public void StartReplay(ReplayFile replayFile)
        {
            SetMatch(replayFile.MapID, (NetworkAuthorityMode)replayFile.Authority, replayFile.Transport);
            NetworkService.StartReplay(replayFile);
        }

        public void PullNetwork()
        {
            NetworkService.PullNetwork();
        }

        public void TickLogic(float deltaTime)
        {
            EventBus.Tick(deltaTime);
            matchController.Tick();
            weaponController.Tick(deltaTime);
            powerUpController.Tick(deltaTime);
            buffController.Tick(deltaTime);
        }

        public void PushNetwork(float deltaTime)
        {
            NetworkService.PushNetwork(deltaTime);
        }

        public string SaveReplay(string folder)
        {
            string playerNames = CollectPlayerNames();
            ReplayFile replayFile = ReplayRecorder.CreateFile((int)authority, transport, playerNames, mapID);
            Directory.CreateDirectory(folder);
            string replayPath = Path.Combine(folder, replayFile.CreateFileName());
            replayFile.Write(replayPath);
            NetBananaConsole.Log($"Replay saved: {replayPath} ({replayFile.Records.Count} messages)");
            return replayPath;
        }

        public string SaveServerReplay(ServerLaunchArguments arguments)
        {
            return ReplayRecorder.SaveServerReplay(arguments, (int)authority, transport, arguments.PlayerNamesText, mapID);
        }

        private void SetMatch(string mapID, NetworkAuthorityMode authority, int transport)
        {
            if (!GameTables.TryGetMap(mapID, out MapData map))
                throw new BrokenGameDataException($"Map {mapID} is not in table {TableNames.MAPS_TABLE_NAME}");

            this.mapID = mapID;
            this.authority = authority;
            this.transport = transport;
            matchController.SetMap(mapID);
        }

        private string CollectPlayerNames()
        {
            string playerNames = string.Empty;

            for (int i = 0; i < NetworkService.Session.Peers.Count; i++)
            {
                SessionPeer peer = NetworkService.Session.Peers[i];

                if (peer.role != (int)PeerRole.Player)
                    continue;

                playerNames = playerNames.Length == 0 ? peer.name : playerNames + ServerLaunchArguments.PLAYER_NAMES_SEPARATOR + peer.name;
            }

            return playerNames;
        }

        public void Dispose()
        {
            matchController.Dispose();
            weaponController.Dispose();
            damageController.Dispose();
            powerUpController.Dispose();
            buffController.Dispose();
            PlayerRoster.Dispose();
            NetworkService.Dispose();
            ServiceProvider.Instance.ClearAllNonPersistanceServices();
        }
    }
}
