namespace NetBanana.Packets
{
    public readonly struct CriticalPacketRecord
    {
        private readonly uint packetID;
        private readonly int packetType;
        private readonly int authorClientID;
        private readonly byte[] payload;

        public uint PacketID => packetID;
        public int PacketType => packetType;
        public int AuthorClientID => authorClientID;
        public byte[] Payload => payload;

        public CriticalPacketRecord(uint packetID, int packetType, int authorClientID, byte[] payload)
        {
            this.packetID = packetID;
            this.packetType = packetType;
            this.authorClientID = authorClientID;
            this.payload = payload;
        }
    }
}
