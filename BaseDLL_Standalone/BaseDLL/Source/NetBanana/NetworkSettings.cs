using ianco99.ToolBox.Blueprints;
using ianco99.ToolBox.Services;

namespace NetBanana
{
    public sealed class NetworkSettings
    {
        public const string TABLE_NAME = "Network";
        public const string DEFAULT_BLUEPRINT_ID = "Default";

        private BlueprintBinder BlueprintBinder => ServiceProvider.Instance.GetService<BlueprintBinder>();

        [BlueprintParameter("Ping Interval")] private float pingInterval = 1f;
        [BlueprintParameter("Client Timeout")] private float clientTimeout = 3f;
        [BlueprintParameter("Server Timeout")] private float serverTimeout = 5f;
        [BlueprintParameter("Sync Tick Rate")] private float syncTickRate = 30f;
        [BlueprintParameter("Simple Refresh Seconds")] private float simpleRefreshSeconds = 1f;
        [BlueprintParameter("Important Give Up Seconds")] private float importantGiveUpSeconds = 10f;
        [BlueprintParameter("Server Connect Retry Seconds")] private float serverConnectRetrySeconds = 30f;
        [BlueprintParameter("Matchmaker Connect Seconds")] private float matchmakerConnectSeconds = 5f;
        [BlueprintParameter("Pending Root Seconds")] private float pendingRootSeconds = 10f;
        [BlueprintParameter("Minimum Resend Seconds")] private float minimumResendSeconds = 0.1f;
        [BlueprintParameter("Chat Chunk Bytes")] private int chatChunkBytes = 96;
        [BlueprintParameter("Chat Chunks Per Tick")] private int chatChunksPerTick = 8;
        [BlueprintParameter("Max Chat File Bytes")] private int maxChatFileBytes = 4194304;

        public float PingInterval => pingInterval;
        public float ClientTimeout => clientTimeout;
        public float ServerTimeout => serverTimeout;
        public float SyncTickRate => syncTickRate;
        public float SimpleRefreshSeconds => simpleRefreshSeconds;
        public float ImportantGiveUpSeconds => importantGiveUpSeconds;
        public float ServerConnectRetrySeconds => serverConnectRetrySeconds;
        public float MatchmakerConnectSeconds => matchmakerConnectSeconds;
        public float PendingRootSeconds => pendingRootSeconds;
        public float MinimumResendSeconds => minimumResendSeconds;
        public int ChatChunkBytes => chatChunkBytes;
        public int ChatChunksPerTick => chatChunksPerTick;
        public int MaxChatFileBytes => maxChatFileBytes;

        public void LoadFromTable()
        {
            object boundSettings = this;
            BlueprintBinder.Apply(ref boundSettings, TABLE_NAME, DEFAULT_BLUEPRINT_ID);
        }
    }
}
