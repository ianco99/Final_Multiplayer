using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using ianco99.ToolBox.Blueprints;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Scheduling;
using ianco99.ToolBox.Services;
using NetBanana;
using NetBanana.Chat;
using NetBanana.Disconnects;
using NetBanana.Handshake;
using NetBanana.Logs;
using NetBanana.Matchmaking;
using NetBanana.Relay;
using NetBanana.Replay;
using NetBanana.Session;
using NetBanana.Session.Events;
using NetBanana.Transport;
using NetBanana.Vault;

namespace RelayServer.Core
{
    public sealed class RelayServerApp : IDisposable
    {
        private const int FRAME_MILLISECONDS = 5;
        private const int DEFAULT_EXPECTED_PLAYERS = 2;

        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();
        private NetworkService NetworkService => ServiceProvider.Instance.GetService<NetworkService>();
        private HandshakeProtocol HandshakeProtocol => ServiceProvider.Instance.GetService<HandshakeProtocol>();
        private RelayForwarder RelayForwarder => ServiceProvider.Instance.GetService<RelayForwarder>();
        private ChatModerator ChatModerator => ServiceProvider.Instance.GetService<ChatModerator>();
        private SessionController SessionController => ServiceProvider.Instance.GetService<SessionController>();
        private ReplayRecorder ReplayRecorder => ServiceProvider.Instance.GetService<ReplayRecorder>();
        private CriticalVault CriticalVault => ServiceProvider.Instance.GetService<CriticalVault>();

        private readonly ServerLaunchArguments arguments;
        private readonly TransportKind transport;
        private readonly RelayConsoleView consoleView;
        private volatile bool isStopRequested;
        private bool isMatchFinished;

        public RelayServerApp(ServerLaunchArguments arguments, TransportKind transport)
        {
            this.arguments = arguments;
            this.transport = transport;

            ServiceProvider.Instance.AddService<EventBus>(new EventBus());
            ServiceProvider.Instance.AddService<TaskerScheduler>(new TaskerScheduler());
            ServiceProvider.Instance.AddService<BlueprintFieldsCache>(new BlueprintFieldsCache());
            ServiceProvider.Instance.AddService<BlueprintRegistry>(new BlueprintRegistry(arguments.BlueprintsFolder));
            ServiceProvider.Instance.AddService<BlueprintBinder>(new BlueprintBinder());
            ServiceProvider.Instance.AddService<NetworkService>(new NetworkService(new NetworkSettings()));

            consoleView = new RelayConsoleView(arguments.MatchID);
            Console.CancelKeyPress += OnCancelKeyPressed;
        }

        public void Run()
        {
            new ConsoleWindow().TryDisableQuickEdit();
            NetworkService.Settings.LoadFromTable();
            NetworkService.Init();
            NetworkService.LateInit();

            if (arguments.Transport != transport)
                NetBananaConsole.Warning($"This relay always uses {transport}; ignoring --transport {arguments.Transport}");

            int expectedPlayers = arguments.PlayerNames.Count > 0 ? arguments.PlayerNames.Count : DEFAULT_EXPECTED_PLAYERS;
            HandshakeProtocol.SetPolicy(new SessionHandshakePolicy(NetworkAuthorityMode.ClientAuthoritative));
            RelayForwarder.SetEnabled(true);
            ChatModerator.UseStorage(arguments);
            CriticalVault.SetFolder(arguments.CriticalVaultFolder);
            SessionController.Configure(expectedPlayers, arguments.PlayerNames, arguments.ReconnectWindowSeconds, arguments.MatchEndGraceSeconds, arguments.MapID);
            EventBus.Subscribe<MatchFinishedEvent>(OnMatchFinished);

            NetworkService.StartServer(NetworkStartSettings.ForServer(transport, arguments.Port, NetworkAuthorityMode.ClientAuthoritative));
            string expectedNames = arguments.PlayerNames.Count > 0 ? arguments.PlayerNamesText : $"any {expectedPlayers} players";
            NetBananaConsole.Log($"Relay for match {arguments.MatchID} listening on port {arguments.Port} over {transport}, waiting for {expectedNames}");

            Stopwatch stopwatch = Stopwatch.StartNew();
            double lastTime = 0;
            float waitingSeconds = 0f;

            while (!isStopRequested && !isMatchFinished && NetworkService.IsRunning)
            {
                Thread.Sleep(FRAME_MILLISECONDS);
                double currentTime = stopwatch.Elapsed.TotalSeconds;
                float deltaTime = (float)(currentTime - lastTime);
                lastTime = currentTime;

                NetworkService.PullNetwork();
                EventBus.Tick(deltaTime);
                NetworkService.PushNetwork(deltaTime);

                if (NetworkService.Session.Phase != SessionPhases.WAITING_FOR_PLAYERS)
                    continue;

                waitingSeconds += deltaTime;

                if (waitingSeconds < arguments.PlayerWaitTimeoutSeconds)
                    continue;

                NetBananaConsole.Warning($"Nobody completed the match within {arguments.PlayerWaitTimeoutSeconds} s, shutting down");
                break;
            }

            SaveReplay();
        }

        private void SaveReplay()
        {
            if (ReplayRecorder.RecordCount == 0 || NetworkService.Session.Phase == SessionPhases.WAITING_FOR_PLAYERS)
                return;

            ReplayRecorder.SaveServerReplay(arguments, (int)NetworkAuthorityMode.ClientAuthoritative, (int)transport, arguments.PlayerNamesText, arguments.MapID);
        }

        private void OnMatchFinished(in MatchFinishedEvent matchFinishedEvent)
        {
            isMatchFinished = true;
        }

        private void OnCancelKeyPressed(object sender, ConsoleCancelEventArgs cancelEventArgs)
        {
            cancelEventArgs.Cancel = true;
            isStopRequested = true;
        }

        public void Dispose()
        {
            Console.CancelKeyPress -= OnCancelKeyPressed;
            EventBus.UnSubscribe<MatchFinishedEvent>(OnMatchFinished);
            NetworkService.Disconnect(isMatchFinished ? DisconnectReason.MatchEnded : DisconnectReason.ServerShutdown);
            NetworkService.Dispose();
            NetBananaConsole.Log("Relay closed");
            consoleView.Dispose();
        }
    }
}
