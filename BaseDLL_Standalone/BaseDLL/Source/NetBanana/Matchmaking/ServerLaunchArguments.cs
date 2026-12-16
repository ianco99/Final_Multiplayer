using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NetBanana.Transport;

namespace NetBanana.Matchmaking
{
    public sealed class ServerLaunchArguments
    {
        public const char PLAYER_NAMES_SEPARATOR = ',';

        private const string FLAG_PREFIX = "--";
        private const string PORT_FLAG = "--port";
        private const string TRANSPORT_FLAG = "--transport";
        private const string AUTHORITY_FLAG = "--authority";
        private const string MATCH_FLAG = "--match";
        private const string PLAYER_NAMES_FLAG = "--player-names";
        private const string MAP_FLAG = "--map";
        private const string DATA_FLAG = "--data";
        private const string RECONNECT_WINDOW_FLAG = "--reconnect-window";
        private const string MATCH_END_GRACE_FLAG = "--match-end-grace";
        private const string PLAYER_WAIT_TIMEOUT_FLAG = "--player-wait-timeout";
        private const string DATABASE_FLAG = "--database";
        private const string SERVER_AUTHORITY_VALUE = "server";
        private const string CLIENT_AUTHORITY_VALUE = "client";
        private const string BANNED_TERMS_FILE_NAME = "BannedTerms.txt";
        private const string BANNED_USERS_FILE_NAME = "BannedUsers.txt";
        private const string REPLAYS_FOLDER_NAME = "Replays";
        private const string CRITICAL_VAULT_FOLDER_NAME = "CriticalVault";
        private const string MATCH_FOLDER_FORMAT = "Match{0}";
        private const string BLUEPRINTS_FOLDER_NAME = "Blueprints";
        private const string DEFAULT_DATA_FOLDER_NAME = "Data";
        private const string DEFAULT_MAP_ID = "Arena";
        private const int DEFAULT_PORT = 5005;
        private const int DEFAULT_MATCH_ID = 0;
        private const float DEFAULT_RECONNECT_WINDOW_SECONDS = 0f;
        private const float DEFAULT_MATCH_END_GRACE_SECONDS = 15f;
        private const float DEFAULT_PLAYER_WAIT_TIMEOUT_SECONDS = 120f;

        private readonly int port;
        private readonly TransportKind transport;
        private readonly NetworkAuthorityMode authority;
        private readonly int matchID;
        private readonly List<string> playerNames;
        private readonly string mapID;
        private readonly string dataFolder;
        private readonly float reconnectWindowSeconds;
        private readonly float matchEndGraceSeconds;
        private readonly float playerWaitTimeoutSeconds;
        private readonly string databasePath;

        public int Port => port;
        public TransportKind Transport => transport;
        public NetworkAuthorityMode Authority => authority;
        public int MatchID => matchID;
        public IReadOnlyList<string> PlayerNames => playerNames;
        public string MapID => mapID;
        public string DataFolder => dataFolder;
        public float ReconnectWindowSeconds => reconnectWindowSeconds;
        public float MatchEndGraceSeconds => matchEndGraceSeconds;
        public float PlayerWaitTimeoutSeconds => playerWaitTimeoutSeconds;
        public string DatabasePath => databasePath;
        public bool HasDatabase => databasePath.Length > 0;
        public string BannedTermsPath => Path.Combine(dataFolder, BANNED_TERMS_FILE_NAME);
        public string BannedUsersPath => Path.Combine(dataFolder, BANNED_USERS_FILE_NAME);
        public string ReplaysFolder => Path.Combine(dataFolder, REPLAYS_FOLDER_NAME);
        public string CriticalVaultFolder => Path.Combine(dataFolder, CRITICAL_VAULT_FOLDER_NAME, string.Format(CultureInfo.InvariantCulture, MATCH_FOLDER_FORMAT, matchID));
        public string BlueprintsFolder => Path.Combine(dataFolder, BLUEPRINTS_FOLDER_NAME);
        public string PlayerNamesText => string.Join(PLAYER_NAMES_SEPARATOR.ToString(), playerNames);

        public ServerLaunchArguments(string[] arguments)
        {
            Dictionary<string, string> valueByFlag = new Dictionary<string, string>();

            for (int i = 0; i + 1 < arguments.Length; i++)
            {
                if (arguments[i].StartsWith(FLAG_PREFIX, StringComparison.Ordinal))
                    valueByFlag[arguments[i]] = arguments[i + 1];
            }

            port = valueByFlag.TryGetValue(PORT_FLAG, out string portText) ? int.Parse(portText, CultureInfo.InvariantCulture) : DEFAULT_PORT;
            transport = valueByFlag.TryGetValue(TRANSPORT_FLAG, out string transportText) ? ParseTransport(transportText) : TransportKind.Udp;
            authority = valueByFlag.TryGetValue(AUTHORITY_FLAG, out string authorityText) ? ParseAuthority(authorityText) : NetworkAuthorityMode.ServerAuthoritative;
            matchID = valueByFlag.TryGetValue(MATCH_FLAG, out string matchText) ? int.Parse(matchText, CultureInfo.InvariantCulture) : DEFAULT_MATCH_ID;
            playerNames = new List<string>();

            if (valueByFlag.TryGetValue(PLAYER_NAMES_FLAG, out string playerNamesText))
                AddPlayerNames(playerNamesText);

            mapID = valueByFlag.TryGetValue(MAP_FLAG, out string mapText) ? mapText : DEFAULT_MAP_ID;
            dataFolder = valueByFlag.TryGetValue(DATA_FLAG, out string dataText) ? dataText : Path.Combine(AppContext.BaseDirectory, DEFAULT_DATA_FOLDER_NAME);
            reconnectWindowSeconds = valueByFlag.TryGetValue(RECONNECT_WINDOW_FLAG, out string reconnectText)
                ? float.Parse(reconnectText, CultureInfo.InvariantCulture) : DEFAULT_RECONNECT_WINDOW_SECONDS;
            matchEndGraceSeconds = valueByFlag.TryGetValue(MATCH_END_GRACE_FLAG, out string graceText)
                ? float.Parse(graceText, CultureInfo.InvariantCulture) : DEFAULT_MATCH_END_GRACE_SECONDS;
            playerWaitTimeoutSeconds = valueByFlag.TryGetValue(PLAYER_WAIT_TIMEOUT_FLAG, out string waitText)
                ? float.Parse(waitText, CultureInfo.InvariantCulture) : DEFAULT_PLAYER_WAIT_TIMEOUT_SECONDS;
            databasePath = valueByFlag.TryGetValue(DATABASE_FLAG, out string databaseText) ? databaseText : string.Empty;
        }

        public ServerLaunchArguments(int port, TransportKind transport, NetworkAuthorityMode authority, int matchID, IReadOnlyList<string> playerNames,
            string mapID, string dataFolder, float reconnectWindowSeconds, float matchEndGraceSeconds, float playerWaitTimeoutSeconds, string databasePath)
        {
            this.port = port;
            this.transport = transport;
            this.authority = authority;
            this.matchID = matchID;
            this.playerNames = new List<string>(playerNames);
            this.mapID = mapID;
            this.dataFolder = dataFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            this.reconnectWindowSeconds = reconnectWindowSeconds;
            this.matchEndGraceSeconds = matchEndGraceSeconds;
            this.playerWaitTimeoutSeconds = playerWaitTimeoutSeconds;
            this.databasePath = databasePath;
        }

        public string ToCommandLine()
        {
            StringBuilder commandLine = new StringBuilder();
            AppendFlag(commandLine, PORT_FLAG, port.ToString(CultureInfo.InvariantCulture));
            AppendFlag(commandLine, TRANSPORT_FLAG, transport.ToString().ToLowerInvariant());
            AppendFlag(commandLine, AUTHORITY_FLAG, authority == NetworkAuthorityMode.ServerAuthoritative ? SERVER_AUTHORITY_VALUE : CLIENT_AUTHORITY_VALUE);
            AppendFlag(commandLine, MATCH_FLAG, matchID.ToString(CultureInfo.InvariantCulture));
            AppendFlag(commandLine, PLAYER_NAMES_FLAG, PlayerNamesText);
            AppendFlag(commandLine, MAP_FLAG, mapID);
            AppendFlag(commandLine, DATA_FLAG, dataFolder);
            AppendFlag(commandLine, RECONNECT_WINDOW_FLAG, reconnectWindowSeconds.ToString(CultureInfo.InvariantCulture));
            AppendFlag(commandLine, MATCH_END_GRACE_FLAG, matchEndGraceSeconds.ToString(CultureInfo.InvariantCulture));
            AppendFlag(commandLine, PLAYER_WAIT_TIMEOUT_FLAG, playerWaitTimeoutSeconds.ToString(CultureInfo.InvariantCulture));

            if (HasDatabase)
                AppendFlag(commandLine, DATABASE_FLAG, databasePath);
            return commandLine.ToString();
        }

        public static TransportKind ParseTransport(string transportText)
        {
            if (!Enum.TryParse(transportText, true, out TransportKind parsedTransport))
                throw new ArgumentException($"Unknown transport '{transportText}' (expected udp, steam or tcp)");

            return parsedTransport;
        }

        public static NetworkAuthorityMode ParseAuthority(string authorityText)
        {
            if (string.Equals(authorityText, SERVER_AUTHORITY_VALUE, StringComparison.OrdinalIgnoreCase))
                return NetworkAuthorityMode.ServerAuthoritative;

            if (string.Equals(authorityText, CLIENT_AUTHORITY_VALUE, StringComparison.OrdinalIgnoreCase))
                return NetworkAuthorityMode.ClientAuthoritative;

            throw new ArgumentException($"Unknown authority '{authorityText}' (expected server or client)");
        }

        private void AddPlayerNames(string playerNamesText)
        {
            string[] names = playerNamesText.Split(PLAYER_NAMES_SEPARATOR);

            for (int i = 0; i < names.Length; i++)
            {
                string trimmedName = names[i].Trim();

                if (trimmedName.Length > 0)
                    playerNames.Add(trimmedName);
            }
        }

        private static void AppendFlag(StringBuilder commandLine, string flag, string value)
        {
            if (commandLine.Length > 0)
                commandLine.Append(' ');

            commandLine.Append(flag).Append(' ').Append('"').Append(value).Append('"');
        }
    }
}
