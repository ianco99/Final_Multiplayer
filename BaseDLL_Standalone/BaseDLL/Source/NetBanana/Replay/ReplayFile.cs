using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NetBanana.Replay
{
    public sealed class ReplayFile
    {
        public const string FILE_EXTENSION = ".nbreplay";

        private const string MAGIC = "NBRP";
        private const int VERSION = 2;

        private readonly int authority;
        private readonly int transport;
        private readonly string playerNames;
        private readonly string mapID;
        private readonly long dateTicks;
        private readonly List<ReplayRecord> records;

        public int Authority => authority;
        public int Transport => transport;
        public string PlayerNames => playerNames;
        public string MapID => mapID;
        public long DateTicks => dateTicks;
        public IReadOnlyList<ReplayRecord> Records => records;
        public float Duration => records.Count == 0 ? 0f : records[records.Count - 1].Time;

        public ReplayFile(int authority, int transport, string playerNames, string mapID, long dateTicks, List<ReplayRecord> records)
        {
            this.authority = authority;
            this.transport = transport;
            this.playerNames = playerNames ?? string.Empty;
            this.mapID = mapID ?? string.Empty;
            this.dateTicks = dateTicks;
            this.records = records;
        }

        public byte[] ToBytes()
        {
            using (MemoryStream stream = new MemoryStream())
            {
                using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8))
                {
                    writer.Write(Encoding.ASCII.GetBytes(MAGIC));
                    writer.Write(VERSION);
                    writer.Write(authority);
                    writer.Write(transport);
                    writer.Write(playerNames);
                    writer.Write(mapID);
                    writer.Write(dateTicks);
                    writer.Write(records.Count);

                    for (int i = 0; i < records.Count; i++)
                    {
                        writer.Write(records[i].Time);
                        writer.Write(records[i].AuthorClientID);
                        writer.Write(records[i].PacketType);
                        writer.Write(records[i].Payload.Length);
                        writer.Write(records[i].Payload);
                    }
                }

                return stream.ToArray();
            }
        }

        public void Write(string filePath)
        {
            string directory = Path.GetDirectoryName(filePath);

            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllBytes(filePath, ToBytes());
        }

        public static ReplayFile FromBytes(byte[] data)
        {
            using (MemoryStream stream = new MemoryStream(data))
            {
                using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8))
                {
                    string magic = Encoding.ASCII.GetString(reader.ReadBytes(MAGIC.Length));

                    if (magic != MAGIC)
                        throw new InvalidDataException("Not a NetBanana replay file");

                    int version = reader.ReadInt32();

                    if (version != VERSION)
                        throw new InvalidDataException($"Unsupported replay version {version}");

                    int authority = reader.ReadInt32();
                    int transport = reader.ReadInt32();
                    string playerNames = reader.ReadString();
                    string mapID = reader.ReadString();
                    long dateTicks = reader.ReadInt64();
                    int recordCount = reader.ReadInt32();
                    List<ReplayRecord> records = new List<ReplayRecord>(recordCount);

                    for (int i = 0; i < recordCount; i++)
                    {
                        float time = reader.ReadSingle();
                        int authorClientID = reader.ReadInt32();
                        int packetType = reader.ReadInt32();
                        int payloadLength = reader.ReadInt32();
                        records.Add(new ReplayRecord(time, authorClientID, packetType, reader.ReadBytes(payloadLength)));
                    }

                    return new ReplayFile(authority, transport, playerNames, mapID, dateTicks, records);
                }
            }
        }

        public static ReplayFile Read(string filePath)
        {
            return FromBytes(File.ReadAllBytes(filePath));
        }

        public string CreateFileName()
        {
            string date = new DateTime(dateTicks).ToString("yyyyMMdd_HHmmss");
            string safeNames = playerNames.Replace(',', '_').Replace(' ', '_');
            return $"{date}_{safeNames}{FILE_EXTENSION}";
        }
    }
}
