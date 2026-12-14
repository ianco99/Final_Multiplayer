using System;
using System.Collections.Generic;
using System.IO;
using ianco99.ToolBox.Services;
using NetBanana.Logs;
using NetBanana.Matchmaking;
using NetBanana.Messages.ArchitecturalTypes;
using NetBanana.Messages.FundamentalTypes;
using NetBanana.Packets;
using NetBanana.RPC;
using NetBanana.Storage;
using NetBanana.Sync;

namespace NetBanana.Replay
{
    public sealed class ReplayRecorder : IService
    {
        public bool IsPersistance => false;

        private PrimitiveMessageRegistry PrimitiveMessageRegistry => ServiceProvider.Instance.GetService<PrimitiveMessageRegistry>();

        private readonly List<ReplayRecord> records;
        private bool isRecording;
        private float startTime;

        public bool IsRecording => isRecording;
        public int RecordCount => records.Count;

        public ReplayRecorder()
        {
            records = new List<ReplayRecord>();
        }

        public void Begin(float now)
        {
            records.Clear();
            startTime = now;
            isRecording = true;
        }

        public void Stop()
        {
            isRecording = false;
        }

        internal void RecordSent(ReplicationMessage message, int authorClientID, float now)
        {
            Record(message, authorClientID, now);
        }

        internal void RecordExecuted(ReplicationMessage message, float now)
        {
            Record(message, message.AuthorClientID, now);
        }

        internal void RecordCall(RPCCall call, float now)
        {
            if (!isRecording)
                return;

            records.Add(new ReplayRecord(now - startTime, call.CallerClientID, PacketType.RPC.Value, new NetRPC(call).Serialize()));
        }

        public ReplayFile CreateFile(int authority, int transport, string playerNames, string mapID)
        {
            return new ReplayFile(authority, transport, playerNames, mapID, DateTime.Now.Ticks, new List<ReplayRecord>(records));
        }

        public string SaveServerReplay(ServerLaunchArguments arguments, int authority, int transport, string playerNames, string mapID)
        {
            ReplayFile replayFile = CreateFile(authority, transport, playerNames, mapID);
            Directory.CreateDirectory(arguments.ReplaysFolder);
            string replayPath = Path.Combine(arguments.ReplaysFolder, replayFile.CreateFileName());
            replayFile.Write(replayPath);
            NetBananaConsole.Log($"Replay saved: {replayPath} ({replayFile.Records.Count} messages)");

            if (arguments.HasDatabase && ServiceProvider.Instance.ContainsService<NetSystemDatabase>())
            {
                int replayID = ServiceProvider.Instance.GetService<NetSystemDatabase>().SaveReplay(replayFile);
                NetBananaConsole.Log($"Replay stored in the database as {replayID}");
            }

            return replayPath;
        }

        private void Record(ReplicationMessage message, int authorClientID, float now)
        {
            if (!isRecording)
                return;

            byte[] payload = PrimitiveMessageRegistry.Encode(message.Path, message.Value, message.ValueType, out PacketType packetType);
            records.Add(new ReplayRecord(now - startTime, authorClientID, packetType.Value, payload));
        }
    }
}
