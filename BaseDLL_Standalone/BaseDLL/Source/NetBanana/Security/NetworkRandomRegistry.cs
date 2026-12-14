using System.Collections.Generic;
using System.Security.Cryptography;
using ianco99.ToolBox.Services;
using NetBanana.Packets;

namespace NetBanana.Security
{
    internal sealed class NetworkRandomRegistry : IService
    {
        private const int SEED_BYTES = 8;
        private const int STREAM_COUNT = 3;

        public bool IsPersistance => false;

        private readonly Dictionary<int, ConnectionCipher> cipherByConnectionID;
        private readonly List<int> encryptablePacketTypeValues;
        private readonly RandomNumberGenerator seedGenerator;

        public NetworkRandomRegistry()
        {
            cipherByConnectionID = new Dictionary<int, ConnectionCipher>();
            encryptablePacketTypeValues = new List<int>();
            seedGenerator = RandomNumberGenerator.Create();

            for (int packetTypeValue = PacketType.FIRST_PRIMITIVE_VALUE; packetTypeValue <= PacketType.LAST_PRIMITIVE_VALUE; packetTypeValue++)
            {
                encryptablePacketTypeValues.Add(packetTypeValue);
            }

            encryptablePacketTypeValues.Add(PacketType.RPC.Value);
        }

        public long CreateConnectionSeed()
        {
            byte[] seedBytes = new byte[SEED_BYTES];
            seedGenerator.GetBytes(seedBytes);
            return System.BitConverter.ToInt64(seedBytes, 0);
        }

        public void Configure(int connectionID, long seed, bool isServer)
        {
            Remove(connectionID);

            NetworkRandomNumberGenerator connectionGenerator = new NetworkRandomNumberGenerator(seed);
            Dictionary<(int packetTypeValue, DeliveryStream stream), PacketTypeCipher> fromServerCipherByTypeAndStream = CreatePacketTypeCiphers(connectionGenerator);
            Dictionary<(int packetTypeValue, DeliveryStream stream), PacketTypeCipher> fromClientCipherByTypeAndStream = CreatePacketTypeCiphers(connectionGenerator);

            Aes aes = Aes.Create();
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            ConnectionCipher connectionCipher = isServer
                ? new ConnectionCipher(aes, fromServerCipherByTypeAndStream, fromClientCipherByTypeAndStream)
                : new ConnectionCipher(aes, fromClientCipherByTypeAndStream, fromServerCipherByTypeAndStream);

            cipherByConnectionID.Add(connectionID, connectionCipher);
        }

        public bool IsConfigured(int connectionID) => cipherByConnectionID.ContainsKey(connectionID);

        public byte[] Encrypt(int connectionID, PacketType packetType, DeliveryStream stream, uint packetID, byte[] payload)
        {
            ConnectionCipher connectionCipher = cipherByConnectionID[connectionID];
            PacketTypeCipher packetTypeCipher = connectionCipher.sendingCipherByTypeAndStream[(packetType.Value, stream)];
            byte[] iv = packetTypeCipher.TakeSendingIV(packetID);

            using (ICryptoTransform encryptor = connectionCipher.aes.CreateEncryptor(packetTypeCipher.Key, iv))
            {
                return encryptor.TransformFinalBlock(payload, 0, payload.Length);
            }
        }

        public bool HasDiscardedIV(int connectionID, NetworkPacket packet)
        {
            if (!TryGetReceivingCipher(connectionID, packet, out ConnectionCipher connectionCipher, out PacketTypeCipher packetTypeCipher))
                return false;

            return packetTypeCipher.HasDiscardedIV(packet.PacketID);
        }

        public bool TryDecrypt(int connectionID, NetworkPacket packet, uint firstMissingPacketID, out byte[] plainPayload)
        {
            plainPayload = null;

            if (!TryGetReceivingCipher(connectionID, packet, out ConnectionCipher connectionCipher, out PacketTypeCipher packetTypeCipher))
                return false;

            if (!packetTypeCipher.TryTakeReceivingIV(packet.PacketID, firstMissingPacketID, out byte[] iv))
                return false;

            try
            {
                using (ICryptoTransform decryptor = connectionCipher.aes.CreateDecryptor(packetTypeCipher.Key, iv))
                {
                    plainPayload = decryptor.TransformFinalBlock(packet.Payload, 0, packet.Payload.Length);
                }
            }
            catch (CryptographicException)
            {
                return false;
            }

            packetTypeCipher.ForgetIV(packet.PacketID);
            return true;
        }

        public void ForgetReceivedIVsBefore(int connectionID, DeliveryStream stream, uint firstMissingPacketID)
        {
            if (stream == DeliveryStream.Simple)
                return;

            if (!cipherByConnectionID.TryGetValue(connectionID, out ConnectionCipher connectionCipher))
                return;

            for (int i = 0; i < encryptablePacketTypeValues.Count; i++)
            {
                connectionCipher.receivingCipherByTypeAndStream[(encryptablePacketTypeValues[i], stream)].ForgetIVsBefore(firstMissingPacketID);
            }
        }

        public int SavedIVCount(int connectionID)
        {
            if (!cipherByConnectionID.TryGetValue(connectionID, out ConnectionCipher connectionCipher))
                return 0;

            int savedIVCount = 0;

            foreach (PacketTypeCipher packetTypeCipher in connectionCipher.receivingCipherByTypeAndStream.Values)
            {
                savedIVCount += packetTypeCipher.SavedIVCount;
            }

            return savedIVCount;
        }

        public void Remove(int connectionID)
        {
            if (!cipherByConnectionID.TryGetValue(connectionID, out ConnectionCipher cipher))
                return;

            cipher.aes.Dispose();
            cipherByConnectionID.Remove(connectionID);
        }

        public void Clear()
        {
            foreach (ConnectionCipher cipher in cipherByConnectionID.Values)
            {
                cipher.aes.Dispose();
            }

            cipherByConnectionID.Clear();
        }

        private Dictionary<(int packetTypeValue, DeliveryStream stream), PacketTypeCipher> CreatePacketTypeCiphers(NetworkRandomNumberGenerator connectionGenerator)
        {
            Dictionary<(int packetTypeValue, DeliveryStream stream), PacketTypeCipher> cipherByTypeAndStream = new Dictionary<(int packetTypeValue, DeliveryStream stream), PacketTypeCipher>();
            byte[] ivSeedBuffer = new byte[SEED_BYTES];

            for (int i = 0; i < encryptablePacketTypeValues.Count; i++)
            {
                for (int streamValue = 0; streamValue < STREAM_COUNT; streamValue++)
                {
                    DeliveryStream stream = (DeliveryStream)streamValue;
                    byte[] key = connectionGenerator.GetKey();
                    long ivSeed = connectionGenerator.GetLong(ivSeedBuffer);
                    cipherByTypeAndStream.Add((encryptablePacketTypeValues[i], stream), new PacketTypeCipher(key, ivSeed, stream != DeliveryStream.Simple));
                }
            }

            return cipherByTypeAndStream;
        }

        private bool TryGetReceivingCipher(int connectionID, NetworkPacket packet, out ConnectionCipher connectionCipher, out PacketTypeCipher packetTypeCipher)
        {
            packetTypeCipher = null;

            if (!cipherByConnectionID.TryGetValue(connectionID, out connectionCipher))
                return false;

            return connectionCipher.receivingCipherByTypeAndStream.TryGetValue((packet.PacketType.Value, packet.Stream), out packetTypeCipher);
        }

        private readonly struct ConnectionCipher
        {
            public readonly Aes aes;
            public readonly Dictionary<(int packetTypeValue, DeliveryStream stream), PacketTypeCipher> sendingCipherByTypeAndStream;
            public readonly Dictionary<(int packetTypeValue, DeliveryStream stream), PacketTypeCipher> receivingCipherByTypeAndStream;

            public ConnectionCipher(Aes aes, Dictionary<(int packetTypeValue, DeliveryStream stream), PacketTypeCipher> sendingCipherByTypeAndStream,
                Dictionary<(int packetTypeValue, DeliveryStream stream), PacketTypeCipher> receivingCipherByTypeAndStream)
            {
                this.aes = aes;
                this.sendingCipherByTypeAndStream = sendingCipherByTypeAndStream;
                this.receivingCipherByTypeAndStream = receivingCipherByTypeAndStream;
            }
        }
    }
}
