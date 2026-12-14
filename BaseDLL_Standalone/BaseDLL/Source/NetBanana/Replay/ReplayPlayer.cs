using ianco99.ToolBox.Events;
using ianco99.ToolBox.Services;
using NetBanana.Logs;
using NetBanana.Messages.ArchitecturalTypes;
using NetBanana.Messages.FundamentalTypes;
using NetBanana.Packets;
using NetBanana.Replay.Events;
using NetBanana.Sync;

namespace NetBanana.Replay
{
    internal sealed class ReplayPlayer : IService
    {
        private const int REPLAY_CONNECTION_ID = -1;

        public bool IsPersistance => false;

        private PrimitiveMessageRegistry PrimitiveMessageRegistry => ServiceProvider.Instance.GetService<PrimitiveMessageRegistry>();
        private ReplicationInbox ReplicationInbox => ServiceProvider.Instance.GetService<ReplicationInbox>();
        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();

        private readonly NetRPC rpcMessage = new NetRPC();
        private ReplayFile file;
        private int nextRecordIndex;
        private float elapsed;
        private float speed;
        private bool isPlaying;

        public bool IsPlaying => isPlaying;
        public ReplayFile File => file;
        public float Elapsed => elapsed;
        public float Speed => speed;

        public void Start(ReplayFile file)
        {
            this.file = file;
            nextRecordIndex = 0;
            elapsed = 0f;
            speed = 1f;
            isPlaying = true;
            NetBananaConsole.Log($"Replay started: {file.PlayerNames}, {file.Records.Count} messages, {file.Duration:0.0} s");
        }

        public void SetSpeed(float speed)
        {
            this.speed = speed;
        }

        public void Stop()
        {
            isPlaying = false;
        }

        public void Tick(float deltaTime)
        {
            if (!isPlaying)
                return;

            elapsed += deltaTime * speed;

            while (nextRecordIndex < file.Records.Count && file.Records[nextRecordIndex].Time <= elapsed)
            {
                ReplayRecord record = file.Records[nextRecordIndex];
                nextRecordIndex++;

                if (record.PacketType == PacketType.RPC.Value)
                {
                    PlayCall(record);
                    continue;
                }

                if (!PrimitiveMessageRegistry.TryDecode(new PacketType(record.PacketType), record.Payload, out uint[] path, out object value))
                    continue;

                ReplicationInbox.Enqueue(new ReplicationMessage(path, value, PacketMetadata.ImportantSortable, record.AuthorClientID, 0, REPLAY_CONNECTION_ID));
            }

            if (nextRecordIndex < file.Records.Count)
                return;

            isPlaying = false;
            NetBananaConsole.Log("Replay finished");
            EventBus.Raise<ReplayFinishedEvent>();
        }

        private void PlayCall(ReplayRecord record)
        {
            if (!rpcMessage.TryLoadData(record.Payload))
            {
                NetBananaConsole.Warning($"Replay record at {record.Time:0.00} s holds a malformed RPC");
                return;
            }

            ReplicationInbox.Enqueue(rpcMessage.ToCall(PacketMetadata.ImportantSortable));
        }
    }
}
