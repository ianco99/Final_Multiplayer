using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using ianco99.ToolBox.Blueprints;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Scheduling;
using ianco99.ToolBox.Services;
using Matchmaker.Matchmaking;
using Matchmaker.Servers;
using NetBanana;
using NetBanana.Chat;
using NetBanana.Disconnects;
using NetBanana.Handshake;
using NetBanana.Logs;
using NetBanana.Storage;
using NetBanana.Transport;

namespace Matchmaker
{
    internal sealed class MatchmakerApp : IDisposable
    {
        private const string LIST_COMMAND = "list";
        private const string CLOSE_COMMAND = "close";
        private const string QUIT_COMMAND = "quit";
        private const string HELP_COMMAND = "help";
        private const char COMMAND_SEPARATOR = ' ';

        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();
        private NetworkService NetworkService => ServiceProvider.Instance.GetService<NetworkService>();
        private HandshakeProtocol HandshakeProtocol => ServiceProvider.Instance.GetService<HandshakeProtocol>();
        private BanRegistry BanRegistry => ServiceProvider.Instance.GetService<BanRegistry>();
        private ServerCatalog ServerCatalog => ServiceProvider.Instance.GetService<ServerCatalog>();
        private MatchLauncher MatchLauncher => ServiceProvider.Instance.GetService<MatchLauncher>();

        private readonly MatchmakerArguments arguments;
        private readonly MatchmakerConsoleView consoleView;
        private MatchmakingController matchmakingController;
        private volatile bool isStopRequested;

        public MatchmakerApp(MatchmakerArguments arguments)
        {
            this.arguments = arguments;

            ServiceProvider.Instance.AddService<EventBus>(new EventBus());
            ServiceProvider.Instance.AddService<TaskerScheduler>(new TaskerScheduler());
            ServiceProvider.Instance.AddService<BlueprintFieldsCache>(new BlueprintFieldsCache());
            ServiceProvider.Instance.AddService<BlueprintRegistry>(new BlueprintRegistry(arguments.BlueprintsFolder));
            ServiceProvider.Instance.AddService<BlueprintBinder>(new BlueprintBinder());
            ServiceProvider.Instance.AddService<NetworkService>(new NetworkService(new NetworkSettings()));
            ServiceProvider.Instance.AddService<ServerCatalog>(new ServerCatalog());
            ServiceProvider.Instance.AddService<MatchQueue>(new MatchQueue());
            ServiceProvider.Instance.AddService<TicketRegistry>(new TicketRegistry());
            ServiceProvider.Instance.AddService<MatchLauncher>(new MatchLauncher(arguments.DataFolder, arguments.LogsFolder));

            consoleView = new MatchmakerConsoleView();
            Console.CancelKeyPress += OnCancelKeyPressed;
        }

        public void Run()
        {
            new ConsoleWindow().TryDisableQuickEdit();
            NetworkService.Settings.LoadFromTable();
            NetworkService.Init();
            ServerCatalog.Init();
            MatchLauncher.Init();
            NetworkService.LateInit();

            ConfigureStorage();
            HandshakeProtocol.SetPolicy(new MatchmakerHandshakePolicy());
            matchmakingController = new MatchmakingController(arguments.PublicAddress);

            TransportKind transport = arguments.HasTransport ? arguments.Transport : MatchLauncher.Settings.transport;
            NetworkService.StartServer(NetworkStartSettings.ForServer(transport, arguments.Port, NetworkAuthorityMode.ServerAuthoritative));
            NetBananaConsole.Log($"Matchmaker listening on port {arguments.Port} over {transport}. Data folder: {arguments.DataFolder}");
            NetBananaConsole.Log($"Commands: {LIST_COMMAND}, {CLOSE_COMMAND} <match id>, {QUIT_COMMAND}");

            Stopwatch stopwatch = Stopwatch.StartNew();
            double lastTime = 0;

            while (!isStopRequested && NetworkService.IsRunning)
            {
                Thread.Sleep(MatchLauncher.Settings.tickMilliseconds);
                double currentTime = stopwatch.Elapsed.TotalSeconds;
                float deltaTime = (float)(currentTime - lastTime);
                lastTime = currentTime;

                NetworkService.PullNetwork();
                EventBus.Tick(deltaTime);
                HandleCommands();
                matchmakingController.Tick();
                MatchLauncher.Tick(deltaTime);
                NetworkService.PushNetwork(deltaTime);
            }

            NetBananaConsole.Log("Matchmaker stopping");
        }

        private void ConfigureStorage()
        {
            if (!MatchLauncher.Settings.useDatabase)
            {
                BanRegistry.SetFilePath(arguments.BannedUsersPath);
                return;
            }

            NetSystemDatabase database = new NetSystemDatabase(arguments.DatabasePath);
            ServiceProvider.Instance.AddService<NetSystemDatabase>(database);

            if (File.Exists(arguments.BannedTermsPath))
                database.SeedBannedTermsIfEmpty(File.ReadAllLines(arguments.BannedTermsPath));

            BanRegistry.UseDatabase(database);
            MatchLauncher.UseDatabase(database.DatabasePath);
            NetBananaConsole.Log($"Database {database.DatabasePath}: {database.LoadBannedTerms().Count} banned terms");
        }

        private void HandleCommands()
        {
            while (consoleView.TryTakeCommand(out string command))
            {
                string[] words = command.Split(COMMAND_SEPARATOR, StringSplitOptions.RemoveEmptyEntries);
                string verb = words[0].ToLowerInvariant();

                if (verb == LIST_COMMAND)
                    ListMatches();
                else if (verb == CLOSE_COMMAND && words.Length > 1 && int.TryParse(words[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int matchID))
                    CloseMatch(matchID);
                else if (verb == QUIT_COMMAND)
                    isStopRequested = true;
                else
                    consoleView.Write($"Commands: {LIST_COMMAND}, {CLOSE_COMMAND} <match id>, {QUIT_COMMAND} ({HELP_COMMAND} shows this)");
            }
        }

        private void ListMatches()
        {
            IReadOnlyList<RunningMatch> runningMatches = MatchLauncher.RunningMatches;

            if (runningMatches.Count == 0)
            {
                consoleView.Write("No running matches");
                return;
            }

            for (int i = 0; i < runningMatches.Count; i++)
            {
                RunningMatch match = runningMatches[i];
                consoleView.Write($"Match {match.MatchID}: {match.Authority} over {match.Transport}, port {match.Port}, pid {match.ProcessID}, " +
                                  $"players {string.Join(", ", match.PlayerNames)}, {match.RunningSeconds:0} s");
            }
        }

        private void CloseMatch(int matchID)
        {
            if (!MatchLauncher.Close(matchID, "closed from the console"))
                consoleView.Write($"Match {matchID} is not running");
        }

        private void OnCancelKeyPressed(object sender, ConsoleCancelEventArgs cancelEventArgs)
        {
            cancelEventArgs.Cancel = true;
            isStopRequested = true;
        }

        public void Dispose()
        {
            Console.CancelKeyPress -= OnCancelKeyPressed;

            if (matchmakingController != null)
                matchmakingController.Dispose();

            MatchLauncher.Dispose();
            NetworkService.Disconnect(DisconnectReason.ServerShutdown);
            NetworkService.Dispose();
            consoleView.Dispose();
        }
    }
}
