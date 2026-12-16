using System;

namespace NetBanana.Packets
{
    internal readonly struct NetworkPacket
    {
        public const int HEADER_SIZE = sizeof(byte) + sizeof(int) + sizeof(int) + sizeof(uint) + sizeof(int);
        public const int CHECKSUMS_SIZE = sizeof(uint) + sizeof(uint);

        private const uint CRC_POLYNOMIAL = 0xEDB88320;
        private const uint CRC_SEED = 0xFFFFFFFF;
        private const int BITS_PER_BYTE = 8;

        private readonly bool isEncrypted;
        private readonly PacketType packetType;
        private readonly PacketMetadata metadata;
        private readonly uint packetID;
        private readonly int clientID;
        private readonly byte[] payload;

        public bool IsEncrypted => isEncrypted;
        public PacketType PacketType => packetType;
        public PacketMetadata Metadata => metadata;
        public uint PacketID => packetID;
        public int ClientID => clientID;
        public byte[] Payload => payload;
        public bool IsAcknowledge => (metadata & PacketMetadata.Acknowledge) != 0;
        public DeliveryTier Tier => ResolveTier(metadata);
        public DeliveryStream Stream => StreamOf(ResolveTier(metadata));

        public NetworkPacket(bool isEncrypted, PacketType packetType, PacketMetadata metadata, uint packetID, int clientID, byte[] payload)
        {
            this.isEncrypted = isEncrypted;
            this.packetType = packetType;
            this.metadata = metadata;
            this.packetID = packetID;
            this.clientID = clientID;
            this.payload = payload ?? Array.Empty<byte>();
        }

        public NetworkPacket WithClientID(int newClientID)
        {
            return new NetworkPacket(isEncrypted, packetType, metadata, packetID, newClientID, payload);
        }

        public NetworkPacket WithPayload(bool newIsEncrypted, byte[] newPayload)
        {
            return new NetworkPacket(newIsEncrypted, packetType, metadata, packetID, clientID, newPayload);
        }

        public byte[] Serialize(bool includeChecksum)
        {
            int checksumSize = includeChecksum ? CHECKSUMS_SIZE : 0;
            byte[] data = new byte[HEADER_SIZE + payload.Length + checksumSize];
            int offset = 0;

            data[offset] = isEncrypted ? (byte)1 : (byte)0;
            offset += sizeof(byte);
            WriteInt(data, offset, packetType.Value);
            offset += sizeof(int);
            WriteInt(data, offset, (int)metadata);
            offset += sizeof(int);
            WriteInt(data, offset, (int)packetID);
            offset += sizeof(uint);
            WriteInt(data, offset, clientID);
            offset += sizeof(int);
            Buffer.BlockCopy(payload, 0, data, offset, payload.Length);
            offset += payload.Length;

            if (!includeChecksum)
                return data;

            uint firstChecksum = ComputeCrcChecksum(data, offset);
            WriteInt(data, offset, (int)firstChecksum);
            offset += sizeof(uint);

            uint secondChecksum = ComputeShiftChecksum(data, offset);
            WriteInt(data, offset, (int)secondChecksum);

            return data;
        }

        public static bool TryDeserialize(byte[] data, bool includeChecksum, out NetworkPacket packet)
        {
            packet = default;
            int checksumSize = includeChecksum ? CHECKSUMS_SIZE : 0;

            if (data == null || data.Length < HEADER_SIZE + checksumSize)
                return false;

            int payloadEnd = data.Length - checksumSize;

            if (includeChecksum)
            {
                uint firstChecksum = (uint)ReadInt(data, payloadEnd);
                uint secondChecksum = (uint)ReadInt(data, payloadEnd + sizeof(uint));

                if (ComputeCrcChecksum(data, payloadEnd) != firstChecksum)
                    return false;

                if (ComputeShiftChecksum(data, payloadEnd + sizeof(uint)) != secondChecksum)
                    return false;
            }

            if (data[0] > 1)
                return false;

            int offset = sizeof(byte);
            PacketType packetType = new PacketType(ReadInt(data, offset));
            offset += sizeof(int);
            PacketMetadata metadata = (PacketMetadata)ReadInt(data, offset);
            offset += sizeof(int);
            uint packetID = (uint)ReadInt(data, offset);
            offset += sizeof(uint);
            int clientID = ReadInt(data, offset);
            offset += sizeof(int);

            byte[] payload = new byte[payloadEnd - offset];
            Buffer.BlockCopy(data, offset, payload, 0, payload.Length);

            packet = new NetworkPacket(data[0] == 1, packetType, metadata, packetID, clientID, payload);
            return true;
        }

        public static DeliveryTier ResolveTier(PacketMetadata metadata)
        {
            if ((metadata & PacketMetadata.Critical) != 0)
                return DeliveryTier.Critical;

            bool isImportant = (metadata & PacketMetadata.Important) != 0;
            bool isSortable = (metadata & PacketMetadata.Sortable) != 0;

            if (isImportant && isSortable)
                return DeliveryTier.ImportantSortable;

            if (isImportant)
                return DeliveryTier.Important;

            if (isSortable)
                return DeliveryTier.Sortable;

            return DeliveryTier.Simple;
        }

        public static DeliveryStream StreamOf(DeliveryTier tier)
        {
            if (tier == DeliveryTier.Critical || tier == DeliveryTier.ImportantSortable)
                return DeliveryStream.ImportantSortable;

            if (tier == DeliveryTier.Important)
                return DeliveryStream.Important;

            return DeliveryStream.Simple;
        }

        public static PacketMetadata MetadataOf(DeliveryTier tier, bool isEncrypted)
        {
            PacketMetadata metadata;

            switch (tier)
            {
                case DeliveryTier.Simple:
                    metadata = PacketMetadata.Simple;
                    break;
                case DeliveryTier.Sortable:
                    metadata = PacketMetadata.Sortable;
                    break;
                case DeliveryTier.Important:
                    metadata = PacketMetadata.Important;
                    break;
                case DeliveryTier.ImportantSortable:
                    metadata = PacketMetadata.ImportantSortable;
                    break;
                case DeliveryTier.Critical:
                    metadata = PacketMetadata.Critical;
                    break;
                default:
                    metadata = PacketMetadata.Simple;
                    break;
            }

            if (isEncrypted)
                metadata |= PacketMetadata.Encrypted;

            return metadata;
        }

        //https://en.wikipedia.org/wiki/Computation_of_cyclic_redundancy_checks#CRC-32_example
        private static uint ComputeCrcChecksum(byte[] data, int length)
        {
            uint crc = CRC_SEED;

            for (int i = 0; i < length; i++)
            {
                crc ^= data[i];

                for (int bit = 0; bit < BITS_PER_BYTE; bit++)
                {
                    if ((crc & 1) != 0)
                        crc = (crc >> 1) ^ CRC_POLYNOMIAL;
                    else
                        crc >>= 1;
                }
            }

            return ~crc;
        }

        private static uint ComputeShiftChecksum(byte[] data, int length)
        {
            byte[] checksumBytes = new byte[sizeof(uint)];
            int index = 0;

            for (int i = 0; i < length; i++)
            {
                if (index >= checksumBytes.Length)
                {
                    index = 0;
                    checksumBytes[index] <<= data[i];
                    checksumBytes[index] <<= data[i];
                }

                checksumBytes[index] ^= data[i];
                checksumBytes[index] <<= data[i];
                checksumBytes[index] |= data[i];

                checksumBytes[index] <<= data[i];
                checksumBytes[index] <<= data[i];
                checksumBytes[index] <<= data[i];

                checksumBytes[index] ^= data[i];

                index++;
            }

            return (uint)ReadInt(checksumBytes, 0);
        }

        private static void WriteInt(byte[] data, int offset, int value)
        {
            data[offset] = (byte)value;
            data[offset + 1] = (byte)(value >> 8);
            data[offset + 2] = (byte)(value >> 16);
            data[offset + 3] = (byte)(value >> 24);
        }

        private static int ReadInt(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
        }
    }
}
