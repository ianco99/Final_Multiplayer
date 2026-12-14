using System.IO;
using NetBanana.Packets;

namespace NetBanana.Messages.ArchitecturalTypes
{
    internal sealed class NetHandShake : NetMessage
    {
        public const int PROTOCOL_VERSION = 4;

        private string clientName;
        private int authority;
        private int transport;
        private int purpose;
        private int matchID;
        private int protocolVersion;

        public override PacketType PacketType => PacketType.HandshakeClient;
        public string ClientName => clientName;
        public int Authority => authority;
        public int Transport => transport;
        public int Purpose => purpose;
        public int MatchID => matchID;
        public int ProtocolVersion => protocolVersion;

        public NetHandShake()
        {
            clientName = string.Empty;
            protocolVersion = PROTOCOL_VERSION;
        }

        public NetHandShake(string clientName, int authority, int transport, int purpose, int matchID)
        {
            this.clientName = clientName;
            this.authority = authority;
            this.transport = transport;
            this.purpose = purpose;
            this.matchID = matchID;
            protocolVersion = PROTOCOL_VERSION;
        }

        protected override void Write(BinaryWriter writer)
        {
            WriteNullableString(writer, clientName);
            writer.Write(authority);
            writer.Write(transport);
            writer.Write(purpose);
            writer.Write(matchID);
            writer.Write(protocolVersion);
        }

        protected override void Read(BinaryReader reader)
        {
            clientName = ReadNullableString(reader);
            authority = reader.ReadInt32();
            transport = reader.ReadInt32();
            purpose = reader.ReadInt32();
            matchID = reader.ReadInt32();
            protocolVersion = reader.ReadInt32();
        }
    }
}
