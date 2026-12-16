using System;
using System.IO;
using ianco99.ToolBox.Services;
using NetBanana;
using NetBanana.Handshake;
using NetBanana.Transport;
using Shooter.Architecture.Data;

namespace Shooter.Architecture.Client
{
    public sealed class ClientSession : IService
    {
        private const string DOWNLOADS_FOLDER_NAME = "Downloads";
        private const string NETBANANA_FOLDER_NAME = "NetBanana";
        private const string CRITICAL_VAULT_FOLDER_NAME = "CriticalVault";

        public bool IsPersistance => true;

        private bool isConfigured;
        private string playerName;
        private string matchmakerAddress;
        private int matchmakerPort;
        private TransportKind matchmakerTransport;
        private NetworkAuthorityMode gameAuthority;
        private TransportKind gameTransport;
        private bool hasPendingMatch;
        private string serverAddress;
        private int serverPort;
        private TransportKind serverTransport;
        private int matchID;
        private string mapID;
        private HandshakePurpose purpose;
        private string replayToWatchPath;
        private string lastMessage;

        public bool IsConfigured => isConfigured;
        public string PlayerName => playerName;
        public string MatchmakerAddress => matchmakerAddress;
        public int MatchmakerPort => matchmakerPort;
        public TransportKind MatchmakerTransport => matchmakerTransport;
        public NetworkAuthorityMode GameAuthority => gameAuthority;
        public TransportKind GameTransport => gameTransport;
        public bool HasPendingMatch => hasPendingMatch;
        public string ServerAddress => serverAddress;
        public int ServerPort => serverPort;
        public TransportKind ServerTransport => serverTransport;
        public int MatchID => matchID;
        public string MapID => mapID;
        public HandshakePurpose Purpose => purpose;
        public bool HasReplayToWatch => !string.IsNullOrEmpty(replayToWatchPath);
        public string ReplayToWatchPath => replayToWatchPath;
        public string LastMessage => lastMessage;
        public string DownloadsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), DOWNLOADS_FOLDER_NAME, NETBANANA_FOLDER_NAME);
        public string CriticalVaultFolder => Path.Combine(DownloadsFolder, CRITICAL_VAULT_FOLDER_NAME);

        public ClientSession()
        {
            playerName = string.Empty;
            matchmakerAddress = string.Empty;
            serverAddress = string.Empty;
            mapID = string.Empty;
            replayToWatchPath = string.Empty;
            lastMessage = string.Empty;
        }

        public void Configure(ClientConfigData clientConfig)
        {
            if (isConfigured)
                return;

            playerName = clientConfig.playerName;
            matchmakerAddress = clientConfig.matchmakerAddress;
            matchmakerPort = clientConfig.matchmakerPort;
            matchmakerTransport = clientConfig.matchmakerTransport;
            gameAuthority = clientConfig.authority;
            gameTransport = clientConfig.gameTransport;
            isConfigured = true;
        }

        public void SetIdentity(string playerName, string matchmakerAddress, TransportKind gameTransport)
        {
            this.playerName = playerName;
            this.matchmakerAddress = matchmakerAddress;
            this.gameTransport = gameTransport;
        }

        public void SetMatchmakerPort(int matchmakerPort)
        {
            this.matchmakerPort = matchmakerPort;
        }

        public void SetPendingMatch(string serverAddress, int serverPort, TransportKind serverTransport, int matchID, string mapID, HandshakePurpose purpose)
        {
            this.serverAddress = serverAddress;
            this.serverPort = serverPort;
            this.serverTransport = serverTransport;
            this.matchID = matchID;
            this.mapID = mapID;
            this.purpose = purpose;
            hasPendingMatch = true;
            replayToWatchPath = string.Empty;
        }

        public void SetReplayToWatch(string replayPath)
        {
            replayToWatchPath = replayPath;
            hasPendingMatch = false;
        }

        public void SetLastMessage(string message)
        {
            lastMessage = message;
        }

        public void ClearArenaRequest()
        {
            hasPendingMatch = false;
            replayToWatchPath = string.Empty;
        }

        public NetworkStartSettings CreateGameServerSettings()
        {
            return NetworkStartSettings.ForGameServer(serverTransport, serverAddress, serverPort, playerName, gameAuthority, purpose, matchID);
        }
    }
}
