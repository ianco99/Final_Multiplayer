using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using NetBanana;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Shooter.Editor
{
    public static class BuildTools
    {
        private const string BUILDS_FOLDER_NAME = "Builds";
        private const string MATCHMAKER_FOLDER_NAME = "Matchmaker";
        private const string MATCHMAKER_SERVERS_FOLDER_NAME = "Servers";
        private const string RELAY_UDP_FOLDER_NAME = "RelayServerUdp";
        private const string RELAY_STEAM_FOLDER_NAME = "RelayServerSteam";
        private const string MATCHMAKER_PROJECT_PATH = "Matchmaker/Matchmaker/Matchmaker.csproj";
        private const string RELAY_UDP_PROJECT_PATH = "RelayServer/RelayServer.Udp/RelayServer.Udp.csproj";
        private const string RELAY_STEAM_PROJECT_PATH = "RelayServer/RelayServer.Steam/RelayServer.Steam.csproj";
        private const string BASE_DLL_PLUGIN_PATH = "Assets/Plugins/BaseDLL.dll";
        private const string DOTNET_EXECUTABLE = "dotnet";
        private const string PUBLISH_ARGUMENTS_FORMAT = "publish \"{0}\" -c Release -r win-x64 --self-contained true -o \"{1}\" --nologo -v q";
        private const string PUBLISH_PROGRESS_TITLE = "Publishing matchmaker and relays";
        private const string SERVER_FOLDER_NAME = "AuthoritativeServer";
        private const string SERVER_EXE_NAME = "AuthoritativeServer.exe";
        private const string CLIENT_EXE_NAME = "NetBananaArena.exe";
        private const string CLIENT_FOLDER_FORMAT = "Client{0}";
        private const string CLIENT_CONFIG_PATH = "Assets/StreamingAssets/Blueprints/Client.csv";
        private const string STEAM_APP_ID_FILE_NAME = "steam_appid.txt";
        private const string DEFAULT_ROW_PREFIX = "Default,";
        private const char CSV_SEPARATOR = ',';
        private const int AUTHORITY_COLUMN = 1;
        private const int FAILED_EXIT_CODE = 1;
        private const int SUCCESS_EXIT_CODE = 0;

        private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        private static string BuildsFolder => Path.Combine(ProjectRoot, BUILDS_FOLDER_NAME);
        private static string RepositoryRoot => Path.GetFullPath(Path.Combine(ProjectRoot, ".."));
        private static string MatchmakerFolder => Path.Combine(BuildsFolder, MATCHMAKER_FOLDER_NAME);
        private static string MatchmakerServersFolder => Path.Combine(MatchmakerFolder, MATCHMAKER_SERVERS_FOLDER_NAME);

        [MenuItem("Shooter/Build/Authoritative Server", false, 100)]
        public static void BuildServerMenu()
        {
            BuildServer();
        }

        [MenuItem("Shooter/Build/Client (server authority)", false, 101)]
        public static void BuildServerAuthorityClientMenu()
        {
            BuildClient(NetworkAuthorityMode.ServerAuthoritative);
        }

        [MenuItem("Shooter/Build/Client (client authority)", false, 102)]
        public static void BuildClientAuthorityClientMenu()
        {
            BuildClient(NetworkAuthorityMode.ClientAuthoritative);
        }

        [MenuItem("Shooter/Build/All Three", false, 120)]
        public static void BuildAllMenu()
        {
            BuildAll();
        }

        public static void BuildAllFromCommandLine()
        {
            EditorApplication.Exit(BuildAll() ? SUCCESS_EXIT_CODE : FAILED_EXIT_CODE);
        }

        private static bool BuildAll()
        {
            return PublishMatchmakerAndRelays() && BuildServer() && BuildClient(NetworkAuthorityMode.ServerAuthoritative) && BuildClient(NetworkAuthorityMode.ClientAuthoritative);
        }

        private static bool PublishMatchmakerAndRelays()
        {
            byte[] pluginBytesBeforePublish = File.ReadAllBytes(BASE_DLL_PLUGIN_PATH);
            bool isEverythingPublished = PublishConsoleApp("Matchmaker", MATCHMAKER_PROJECT_PATH, MatchmakerFolder)
                && PublishConsoleApp("Relay server (UDP)", RELAY_UDP_PROJECT_PATH, Path.Combine(MatchmakerServersFolder, RELAY_UDP_FOLDER_NAME))
                && PublishConsoleApp("Relay server (Steam)", RELAY_STEAM_PROJECT_PATH, Path.Combine(MatchmakerServersFolder, RELAY_STEAM_FOLDER_NAME));

            if (!isEverythingPublished)
                return false;

            if (HaveSameBytes(pluginBytesBeforePublish, File.ReadAllBytes(BASE_DLL_PLUGIN_PATH)))
                return true;

            AssetDatabase.ImportAsset(BASE_DLL_PLUGIN_PATH);
            Debug.LogError($"[Build] {BASE_DLL_PLUGIN_PATH} was rebuilt from newer source while publishing the matchmaker and relays. Let Unity finish importing it, then build again so the servers and the clients use the same library");
            return false;
        }

        private static bool PublishConsoleApp(string label, string projectPath, string outputFolder)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo(DOTNET_EXECUTABLE, string.Format(PUBLISH_ARGUMENTS_FORMAT, Path.Combine(RepositoryRoot, projectPath), outputFolder));
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.RedirectStandardOutput = true;
            startInfo.RedirectStandardError = true;
            EditorUtility.DisplayProgressBar(PUBLISH_PROGRESS_TITLE, label, 0f);

            try
            {
                using (Process publishProcess = Process.Start(startInfo))
                {
                    Task<string> errorOutputReading = publishProcess.StandardError.ReadToEndAsync();
                    string standardOutput = publishProcess.StandardOutput.ReadToEnd();
                    publishProcess.WaitForExit();

                    if (publishProcess.ExitCode != SUCCESS_EXIT_CODE)
                    {
                        Debug.LogError($"[Build] {label} publish failed with exit code {publishProcess.ExitCode}\n{standardOutput}{errorOutputReading.Result}");
                        return false;
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            Debug.Log($"[Build] {label} published -> {outputFolder}");
            return true;
        }

        private static bool HaveSameBytes(byte[] firstBytes, byte[] secondBytes)
        {
            if (firstBytes.Length != secondBytes.Length)
                return false;

            for (int i = 0; i < firstBytes.Length; i++)
            {
                if (firstBytes[i] != secondBytes[i])
                    return false;
            }

            return true;
        }

        private static bool BuildServer()
        {
            string outputFolder = Path.Combine(MatchmakerServersFolder, SERVER_FOLDER_NAME);
            BuildPlayerOptions options = new BuildPlayerOptions();
            options.scenes = new string[] { SceneBuilder.ARENA_SCENE_PATH };
            options.locationPathName = Path.Combine(outputFolder, SERVER_EXE_NAME);
            options.target = BuildTarget.StandaloneWindows64;
            options.subtarget = (int)StandaloneBuildSubtarget.Server;
            options.options = BuildOptions.None;
            return Build("Authoritative server", options, outputFolder);
        }

        private static bool BuildClient(NetworkAuthorityMode authority)
        {
            string outputFolder = Path.Combine(BuildsFolder, string.Format(CLIENT_FOLDER_FORMAT, authority));
            string originalConfig = File.ReadAllText(CLIENT_CONFIG_PATH);
            File.WriteAllText(CLIENT_CONFIG_PATH, WithAuthority(originalConfig, authority));
            AssetDatabase.ImportAsset(CLIENT_CONFIG_PATH);

            try
            {
                BuildPlayerOptions options = new BuildPlayerOptions();
                options.scenes = new string[] { SceneBuilder.MENU_SCENE_PATH, SceneBuilder.ARENA_SCENE_PATH };
                options.locationPathName = Path.Combine(outputFolder, CLIENT_EXE_NAME);
                options.target = BuildTarget.StandaloneWindows64;
                options.subtarget = (int)StandaloneBuildSubtarget.Player;
                options.options = BuildOptions.None;
                return Build($"Client ({authority})", options, outputFolder);
            }
            finally
            {
                File.WriteAllText(CLIENT_CONFIG_PATH, originalConfig);
                AssetDatabase.ImportAsset(CLIENT_CONFIG_PATH);
            }
        }

        private static string WithAuthority(string clientConfig, NetworkAuthorityMode authority)
        {
            string[] lines = clientConfig.Replace("\r\n", "\n").Split('\n');

            for (int i = 0; i < lines.Length; i++)
            {
                if (!lines[i].StartsWith(DEFAULT_ROW_PREFIX, StringComparison.Ordinal))
                    continue;

                string[] cells = lines[i].Split(CSV_SEPARATOR);
                cells[AUTHORITY_COLUMN] = authority.ToString();
                lines[i] = string.Join(CSV_SEPARATOR.ToString(), cells);
            }

            return string.Join("\n", lines);
        }

        private static bool Build(string label, BuildPlayerOptions options, string outputFolder)
        {
            Directory.CreateDirectory(outputFolder);
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[Build] {label} {summary.result} with {summary.totalErrors} error(s)");
                return false;
            }

            File.Copy(Path.Combine(ProjectRoot, STEAM_APP_ID_FILE_NAME), Path.Combine(outputFolder, STEAM_APP_ID_FILE_NAME), true);
            Debug.Log($"[Build] {label} succeeded in {summary.totalTime.TotalSeconds:F1} s -> {summary.outputPath}");
            return true;
        }
    }
}
