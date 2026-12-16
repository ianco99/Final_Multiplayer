using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NetBanana.Packets;

namespace NetBanana.Vault
{
    public sealed class CriticalVaultFile
    {
        public const string FILE_EXTENSION = ".nbvault";

        private const string MAGIC = "NBCV";
        private const int VERSION = 1;
        private const string FILE_DATE_FORMAT = "yyyyMMdd_HHmmss_fff";

        private readonly int localClientID;
        private readonly int peerConnectionID;
        private readonly int peerClientID;
        private readonly string peerName;
        private readonly long dateTicks;
        private readonly List<CriticalPacketRecord> records;

        public int LocalClientID => localClientID;
        public int PeerConnectionID => peerConnectionID;
        public int PeerClientID => peerClientID;
        public string PeerName => peerName;
        public long DateTicks => dateTicks;
        public IReadOnlyList<CriticalPacketRecord> Records => records;

        public CriticalVaultFile(int localClientID, int peerConnectionID, int peerClientID, string peerName, long dateTicks, List<CriticalPacketRecord> records)
        {
            this.localClientID = localClientID;
            this.peerConnectionID = peerConnectionID;
            this.peerClientID = peerClientID;
            this.peerName = peerName ?? string.Empty;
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
                    writer.Write(localClientID);
                    writer.Write(peerConnectionID);
                    writer.Write(peerClientID);
                    writer.Write(peerName);
                    writer.Write(dateTicks);
                    writer.Write(records.Count);

                    for (int i = 0; i < records.Count; i++)
                    {
                        writer.Write(records[i].PacketID);
                        writer.Write(records[i].PacketType);
                        writer.Write(records[i].AuthorClientID);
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

        public static CriticalVaultFile FromBytes(byte[] data)
        {
            using (MemoryStream stream = new MemoryStream(data))
            {
                using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8))
                {
                    string magic = Encoding.ASCII.GetString(reader.ReadBytes(MAGIC.Length));

                    if (magic != MAGIC)
                        throw new InvalidDataException("Not a NetBanana critical vault file");

                    int version = reader.ReadInt32();

                    if (version != VERSION)
                        throw new InvalidDataException($"Unsupported critical vault version {version}");

                    int localClientID = reader.ReadInt32();
                    int peerConnectionID = reader.ReadInt32();
                    int peerClientID = reader.ReadInt32();
                    string peerName = reader.ReadString();
                    long dateTicks = reader.ReadInt64();
                    int recordCount = reader.ReadInt32();
                    List<CriticalPacketRecord> records = new List<CriticalPacketRecord>(recordCount);

                    for (int i = 0; i < recordCount; i++)
                    {
                        uint packetID = reader.ReadUInt32();
                        int packetType = reader.ReadInt32();
                        int authorClientID = reader.ReadInt32();
                        int payloadLength = reader.ReadInt32();
                        records.Add(new CriticalPacketRecord(packetID, packetType, authorClientID, reader.ReadBytes(payloadLength)));
                    }

                    return new CriticalVaultFile(localClientID, peerConnectionID, peerClientID, peerName, dateTicks, records);
                }
            }
        }

        public static CriticalVaultFile Read(string filePath)
        {
            return FromBytes(File.ReadAllBytes(filePath));
        }

        public string CreateFileName()
        {
            string date = new DateTime(dateTicks).ToString(FILE_DATE_FORMAT);
            return $"{date}_from{localClientID}_to{peerClientID}_connection{peerConnectionID}{FILE_EXTENSION}";
        }
    }
}
