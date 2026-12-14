using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NetBanana.Matchmaking;
using NetBanana.Storage;
using NetBanana.Transport;

namespace Matchmaker
{
    internal sealed class MatchmakerArguments
    {
        private const string PORT_FLAG = "--port";
        private const string TRANSPORT_FLAG = "--transport";
        private const string DATA_FLAG = "--data";
        private const string PUBLIC_ADDRESS_FLAG = "--public-address";

        private const int DEFAULT_PORT = 12345;
        private const string DATA_FOLDER_NAME = "Data";
        private const string BLUEPRINTS_FOLDER_NAME = "Blueprints";
        private const string LOGS_FOLDER_NAME = "Logs";
        private const string BANNED_USERS_FILE_NAME = "BannedUsers.txt";
        private const string BANNED_TERMS_FILE_NAME = "BannedTerms.txt";

        private readonly int port;
        private readonly bool hasTransport;
        private readonly TransportKind transport;
        private readonly string dataFolder;
        private readonly string publicAddress;

        public int Port => port;
        public bool HasTransport => hasTransport;
        public TransportKind Transport => transport;
        public string DataFolder => dataFolder;
        public string PublicAddress => publicAddress;
        public string BlueprintsFolder => Path.Combine(dataFolder, BLUEPRINTS_FOLDER_NAME);
        public string LogsFolder => Path.Combine(dataFolder, LOGS_FOLDER_NAME);
        public string BannedUsersPath => Path.Combine(dataFolder, BANNED_USERS_FILE_NAME);
        public string BannedTermsPath => Path.Combine(dataFolder, BANNED_TERMS_FILE_NAME);
        public string DatabasePath => Path.Combine(dataFolder, NetSystemDatabase.FILE_NAME);

        public MatchmakerArguments(string[] arguments)
        {
            Dictionary<string, string> valueByFlag = new Dictionary<string, string>();

            for (int i = 0; i + 1 < arguments.Length; i += 2)
            {
                valueByFlag[arguments[i]] = arguments[i + 1];
            }

            port = valueByFlag.TryGetValue(PORT_FLAG, out string portText) ? int.Parse(portText, CultureInfo.InvariantCulture) : DEFAULT_PORT;
            hasTransport = valueByFlag.TryGetValue(TRANSPORT_FLAG, out string transportText);

            if (hasTransport)
                transport = ServerLaunchArguments.ParseTransport(transportText);

            dataFolder = Path.GetFullPath(valueByFlag.TryGetValue(DATA_FLAG, out string dataText) ? dataText : Path.Combine(AppContext.BaseDirectory, DATA_FOLDER_NAME));
            publicAddress = valueByFlag.TryGetValue(PUBLIC_ADDRESS_FLAG, out string addressText) ? addressText : string.Empty;
        }
    }
}
