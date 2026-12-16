using System;
using System.IO;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Services;
using NetBanana;
using NetBanana.Disconnects;
using NetBanana.Disconnects.Events;
using NetBanana.Logs;
using NetBanana.Matchmaking;
using NetBanana.Ping.Events;
using NetBanana.Replay;
using NetBanana.Session;
using NetBanana.Session.Events;
using Shooter.Architecture.Client;
using Shooter.Architecture.Client.Events;
using Shooter.Architecture.Data;
using Shooter.Architecture.Gameplay;
using Shooter.View.Arena;
using Shooter.View.Cameras;
using Shooter.View.Console;
using Shooter.View.Data;
using Shooter.View.Network;
using Shooter.View.Players;
using Shooter.View.PowerUps;
using Shooter.View.Resources;
using Shooter.View.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Shooter.View
{
    public sealed class ArenaGameplayView : MonoBehaviour
    {
        private const string SERVER_FLAG = "--server";
        private const string PORT_FLAG = "--port";
        private const int SERVER_FRAME_RATE = 60;

        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();
        private NetworkService NetworkService => ServiceProvider.Instance.GetService<NetworkService>();
        private ClientSession ClientSession => ServiceProvider.Instance.GetService<ClientSession>();
        private GameTables GameTables => ServiceProvider.Instance.GetService<GameTables>();
        private PrefabsRegistryView PrefabsRegistryView => ServiceProvider.Instance.GetService<PrefabsRegistryView>();

        private ShooterGameplay gameplay;
        private UnityConsoleView consoleView;
        private NetworkViewFactory networkViewFactory;
        private ArenaBuilderView arenaBuilderView;
        private PlayerInputControllerView playerInputControllerView;
        private PlayerMotorControllerView playerMotorControllerView;
        private HitscanControllerView hitscanControllerView;
        private PowerUpSpawnPointControllerView powerUpSpawnPointControllerView;
        private HUDView hudView;
        private SpectatorCameraView spectatorCameraView;
        private ServerLaunchArguments serverArguments;
        private bool isServer;
        private bool isStarted;
        private bool isQuitting;
        private float waitingSeconds;

        private static string BlueprintsFolder => Path.Combine(Application.streamingAssetsPath, TableNamesView.BLUEPRINTS_FOLDER_NAME);

        private void Awake()
        {
            isServer = IsServerLaunch();
            gameplay = new ShooterGameplay(BlueprintsFolder);
            ServiceProvider.Instance.AddService<PrefabsRegistryView>(new PrefabsRegistryView());
            ServiceProvider.Instance.AddService<ClientSession>(new ClientSession());
            consoleView = new UnityConsoleView();
        }

        private void Start()
        {
            gameplay.Init();
            PrefabsRegistryView.Init();
            networkViewFactory = new NetworkViewFactory(transform);
            arenaBuilderView = new ArenaBuilderView(transform);
            playerMotorControllerView = new PlayerMotorControllerView(networkViewFactory);
            hitscanControllerView = new HitscanControllerView(networkViewFactory);
            powerUpSpawnPointControllerView = new PowerUpSpawnPointControllerView(arenaBuilderView);
            gameplay.LateInit();

            EventBus.SubscribeOnlyMainThread<MatchFinishedEvent>(OnMatchFinished);
            EventBus.SubscribeOnlyMainThread<MenuRequestedEvent>(OnMenuRequested);
            EventBus.SubscribeOnlyMainThread<ReplayDownloadRequestedEvent>(OnReplayDownloadRequested);
            EventBus.SubscribeOnlyMainThread<DisconnectedByServerEvent>(OnDisconnectedByServer);
            EventBus.SubscribeOnlyMainThread<ConnectionLostEvent>(OnConnectionLost);

            if (isServer)
                StartAsServer();
            else
                StartAsClient();
        }

        private void StartAsServer()
        {
            new ConsoleWindow().TryDisableQuickEdit();
            Application.targetFrameRate = SERVER_FRAME_RATE;
            serverArguments = new ServerLaunchArguments(Environment.GetCommandLineArgs());
            gameplay.StartServer(serverArguments);
            BuildArena(gameplay.MapID);
            isStarted = true;
        }

        private void StartAsClient()
        {
            ClientSession.Configure(GameTables.ClientConfig);
            UIFactoryView uiFactory = new UIFactoryView();
            uiFactory.EnsureEventSystem();

            if (ClientSession.HasReplayToWatch)
            {
                gameplay.StartReplay(ReplayFile.Read(ClientSession.ReplayToWatchPath));
            }
            else if (ClientSession.HasPendingMatch)
            {
                gameplay.StartClient(ClientSession.CreateGameServerSettings(), ClientSession.MapID, ClientSession.CriticalVaultFolder);
            }
            else
            {
                LoadMenu("There was no match to join");
                return;
            }

            ClientSession.ClearArenaRequest();
            BuildArena(gameplay.MapID);
            networkViewFactory.CreateStaticViews();
            playerInputControllerView = new PlayerInputControllerView(uiFactory);
            hudView = new HUDView(uiFactory, transform);
            spectatorCameraView = new SpectatorCameraView(uiFactory);
            isStarted = true;
        }

        private void BuildArena(string mapID)
        {
            arenaBuilderView.Build(mapID);
            powerUpSpawnPointControllerView.SetMap(mapID);
        }

        private void Update()
        {
            if (!isStarted)
                return;

            float deltaTime = Time.deltaTime;
            gameplay.PullNetwork();

            if (playerInputControllerView != null)
                playerInputControllerView.Tick(deltaTime);

            playerMotorControllerView.Tick(deltaTime);
            gameplay.TickLogic(deltaTime);
            gameplay.PushNetwork(deltaTime);

            if (hudView != null)
                hudView.Tick(deltaTime);

            if (spectatorCameraView != null)
                spectatorCameraView.Tick(deltaTime);

            if (isServer)
                CheckPlayerWaitTimeout(deltaTime);
        }

        private void CheckPlayerWaitTimeout(float deltaTime)
        {
            if (NetworkService.Session.Phase != SessionPhases.WAITING_FOR_PLAYERS || isQuitting)
                return;

            waitingSeconds += deltaTime;

            if (waitingSeconds < serverArguments.PlayerWaitTimeoutSeconds)
                return;

            NetBananaConsole.Warning($"Nobody completed the match within {serverArguments.PlayerWaitTimeoutSeconds} s, shutting down");
            QuitServer();
        }

        private void OnMatchFinished(in MatchFinishedEvent matchFinishedEvent)
        {
            if (isServer)
                QuitServer();
        }

        private void OnMenuRequested(in MenuRequestedEvent menuRequestedEvent)
        {
            LoadMenu(string.Empty);
        }

        private void OnReplayDownloadRequested(in ReplayDownloadRequestedEvent replayDownloadRequestedEvent)
        {
            string replayPath = gameplay.SaveReplay(replayDownloadRequestedEvent.folder);
            EventBus.Raise<ReplaySavedEvent>(replayPath);
        }

        private void OnDisconnectedByServer(in DisconnectedByServerEvent disconnectedByServerEvent)
        {
            ShowConnectionClosed($"Disconnected by the server ({(DisconnectReason)disconnectedByServerEvent.reason}) {disconnectedByServerEvent.text}");
        }

        private void OnConnectionLost(in ConnectionLostEvent connectionLostEvent)
        {
            ShowConnectionClosed("Lost connection to the server");
        }

        private void ShowConnectionClosed(string text)
        {
            if (NetworkService.Session.HasEnded)
                return;

            ClientSession.SetLastMessage(text);

            if (hudView != null)
                hudView.ShowDisconnect(text);

            SessionView sessionView = GetComponentInChildren<SessionView>();

            if (sessionView != null)
                sessionView.ShowConnectionClosed(text);
        }

        private void QuitServer()
        {
            if (isQuitting)
                return;

            isQuitting = true;

            if (NetworkService.Session.Phase != SessionPhases.WAITING_FOR_PLAYERS)
                gameplay.SaveServerReplay(serverArguments);

            NetBananaConsole.Log("Server closing");
            Application.Quit();
        }

        private void LoadMenu(string message)
        {
            if (message.Length > 0)
                ClientSession.SetLastMessage(message);

            SceneManager.LoadScene(TableNamesView.MENU_SCENE_NAME);
        }

        private static bool IsServerLaunch()
        {
            if (Application.isBatchMode)
                return true;

            string[] arguments = Environment.GetCommandLineArgs();

            for (int i = 0; i < arguments.Length; i++)
            {
                if (arguments[i] == SERVER_FLAG || arguments[i] == PORT_FLAG)
                    return true;
            }

            return false;
        }

        private void OnDisable()
        {
            if (ServiceProvider.Instance.ContainsService<EventBus>())
            {
                EventBus.UnsubscribeOnlyMainThread<MatchFinishedEvent>(OnMatchFinished);
                EventBus.UnsubscribeOnlyMainThread<MenuRequestedEvent>(OnMenuRequested);
                EventBus.UnsubscribeOnlyMainThread<ReplayDownloadRequestedEvent>(OnReplayDownloadRequested);
                EventBus.UnsubscribeOnlyMainThread<DisconnectedByServerEvent>(OnDisconnectedByServer);
                EventBus.UnsubscribeOnlyMainThread<ConnectionLostEvent>(OnConnectionLost);
            }

            if (hudView != null)
                hudView.Dispose();

            if (spectatorCameraView != null)
                spectatorCameraView.Dispose();

            if (playerInputControllerView != null)
                playerInputControllerView.Dispose();

            if (powerUpSpawnPointControllerView != null)
                powerUpSpawnPointControllerView.Dispose();

            if (hitscanControllerView != null)
                hitscanControllerView.Dispose();

            if (playerMotorControllerView != null)
                playerMotorControllerView.Dispose();

            if (networkViewFactory != null)
                networkViewFactory.Dispose();

            if (arenaBuilderView != null)
                arenaBuilderView.Dispose();

            consoleView.Dispose();
            gameplay.Dispose();
        }
    }
}
