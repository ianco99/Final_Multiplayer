using System;
using System.Collections.Generic;
using NetBanana.Packets;
using NetBanana.Packets.Delivery;
using NetBanana.Security;

namespace SyncLab.Suites
{
    public sealed class EncryptionSuite : ISyncLabSuite
    {
        private const int MESSAGE_COUNT = 2000;
        private const int PAYLOAD_SIZE = 20;
        private const int CONNECTION_ID = 0;
        private const long TAMPERING_SEED = 1234567;
        private const float ENCRYPTED_CHANCE = 0.5f;
        private const float DROP_CHANCE = 0.2f;
        private const float DUPLICATE_CHANCE = 0.1f;
        private const float MAX_DELAY_SECONDS = 0.05f;
        private const float STEP_SECONDS = 0.01f;
        private const float RESEND_SECONDS = 0.1f;
        private const float MAX_SIMULATED_SECONDS = 600f;
        private const int MESSAGES_PER_STEP = 20;

        private static readonly PacketType[] ROTATED_PACKET_TYPES = { PacketType.ReplicateInt, PacketType.ReplicateFloat, PacketType.ReplicateString, PacketType.RPC };

        private readonly int seed;

        public string Name => "encryption";

        public EncryptionSuite(int seed)
        {
            this.seed = seed;
        }

        public void Run(SyncLabReport report)
        {
            RunSimpleGapChecks(report);
            RunImportantGapChecks(report);
            RunMixedTypeGapCheck(report);
            RunDirectionChecks(report);
            RunTamperingChecks(report);
            RunTier(report, PacketMetadata.Important);
            RunTier(report, PacketMetadata.ImportantSortable);
            RunTier(report, PacketMetadata.Critical);
            RunTier(report, PacketMetadata.Sortable);
            RunTier(report, PacketMetadata.Simple);
        }

        private void RunSimpleGapChecks(SyncLabReport report)
        {
            NetworkRandomRegistry serverRegistry = CreateRegistry(seed, true);
            NetworkRandomRegistry clientRegistry = CreateRegistry(seed, false);
            NetworkPacket packetThree = EncryptPacket(serverRegistry, PacketType.ReplicateInt, DeliveryTier.Simple, 3);
            NetworkPacket packetFour = EncryptPacket(serverRegistry, PacketType.ReplicateInt, DeliveryTier.Simple, 4);
            NetworkPacket packetFive = EncryptPacket(serverRegistry, PacketType.ReplicateInt, DeliveryTier.Simple, 5);

            bool isThreeRead = IsDecryptedToOriginal(clientRegistry, packetThree, 0);
            bool isFiveRead = IsDecryptedToOriginal(clientRegistry, packetFive, 0);
            bool isFourDiscarded = clientRegistry.HasDiscardedIV(CONNECTION_ID, packetFour);

            report.Check(Name, "Simple: packet 5 after packet 3 decrypts (IVs of 4 and 5 generated)", isThreeRead && isFiveRead, $"3 read {isThreeRead}, 5 read {isFiveRead}");
            report.Check(Name, "Simple: late packet 4 is discarded", isFourDiscarded, "packet 4 still has an IV");
            report.Check(Name, "Simple: no IV is kept", clientRegistry.SavedIVCount(CONNECTION_ID) == 0, $"{clientRegistry.SavedIVCount(CONNECTION_ID)} IVs kept");
        }

        private void RunImportantGapChecks(SyncLabReport report)
        {
            NetworkRandomRegistry serverRegistry = CreateRegistry(seed, true);
            NetworkRandomRegistry clientRegistry = CreateRegistry(seed, false);
            NetworkPacket packetThree = EncryptPacket(serverRegistry, PacketType.ReplicateInt, DeliveryTier.Important, 3);
            NetworkPacket packetFour = EncryptPacket(serverRegistry, PacketType.ReplicateInt, DeliveryTier.Important, 4);
            NetworkPacket packetFive = EncryptPacket(serverRegistry, PacketType.ReplicateInt, DeliveryTier.Important, 5);

            bool isThreeRead = IsDecryptedToOriginal(clientRegistry, packetThree, 3);
            bool isFiveRead = IsDecryptedToOriginal(clientRegistry, packetFive, 4);
            int savedAfterFive = clientRegistry.SavedIVCount(CONNECTION_ID);
            bool isFourKept = !clientRegistry.HasDiscardedIV(CONNECTION_ID, packetFour);
            bool isFourRead = IsDecryptedToOriginal(clientRegistry, packetFour, 4);
            int savedAfterFour = clientRegistry.SavedIVCount(CONNECTION_ID);
            bool isRepeatedFourDiscarded = clientRegistry.HasDiscardedIV(CONNECTION_ID, packetFour);

            report.Check(Name, "Important: packet 5 after packet 3 decrypts and keeps the IV of 4", isThreeRead && isFiveRead && isFourKept && savedAfterFive == 1,
                $"3 read {isThreeRead}, 5 read {isFiveRead}, 4 kept {isFourKept}, {savedAfterFive} IVs kept");
            report.Check(Name, "Important: late packet 4 decrypts with its kept IV, which is then dropped", isFourRead && savedAfterFour == 0, $"4 read {isFourRead}, {savedAfterFour} IVs kept");
            report.Check(Name, "Important: a repeated packet 4 is recognised as already decrypted", isRepeatedFourDiscarded, "repeated packet 4 still has an IV");
        }

        private void RunMixedTypeGapCheck(SyncLabReport report)
        {
            NetworkRandomRegistry serverRegistry = CreateRegistry(seed, true);
            NetworkRandomRegistry clientRegistry = CreateRegistry(seed, false);
            NetworkPacket intThree = EncryptPacket(serverRegistry, PacketType.ReplicateInt, DeliveryTier.Important, 3);
            NetworkPacket floatFour = EncryptPacket(serverRegistry, PacketType.ReplicateFloat, DeliveryTier.Important, 4);
            NetworkPacket intFive = EncryptPacket(serverRegistry, PacketType.ReplicateInt, DeliveryTier.Important, 5);

            bool isIntThreeRead = IsDecryptedToOriginal(clientRegistry, intThree, 3);
            bool isIntFiveRead = IsDecryptedToOriginal(clientRegistry, intFive, 4);
            bool isFloatFourRead = IsDecryptedToOriginal(clientRegistry, floatFour, 4);
            clientRegistry.ForgetReceivedIVsBefore(CONNECTION_ID, DeliveryStream.Important, 6);
            int savedAfterWindow = clientRegistry.SavedIVCount(CONNECTION_ID);

            report.Check(Name, "Important: each packet type keeps its own IV sequence", isIntThreeRead && isIntFiveRead && isFloatFourRead,
                $"int 3 read {isIntThreeRead}, int 5 read {isIntFiveRead}, float 4 read {isFloatFourRead}");
            report.Check(Name, "Important: an IV kept for an ID of another type is dropped when the window passes it", savedAfterWindow == 0, $"{savedAfterWindow} IVs kept");
        }

        private void RunDirectionChecks(SyncLabReport report)
        {
            NetworkRandomRegistry serverRegistry = CreateRegistry(seed, true);
            NetworkRandomRegistry clientRegistry = CreateRegistry(seed, false);
            NetworkRandomRegistry otherClientRegistry = CreateRegistry(seed, false);
            NetworkRandomRegistry otherSeedServerRegistry = CreateRegistry(seed + 1L, true);
            NetworkPacket fromClient = EncryptPacket(clientRegistry, PacketType.ReplicateInt, DeliveryTier.Important, 0);

            bool isReadByServer = IsDecryptedToOriginal(serverRegistry, fromClient, 0);
            bool isReadAsFromServer = IsDecryptedToOriginal(otherClientRegistry, fromClient, 0);
            bool isReadWithOtherSeed = IsDecryptedToOriginal(otherSeedServerRegistry, fromClient, 0);

            report.Check(Name, "a client packet decrypts on the server", isReadByServer, "server could not read the client packet");
            report.Check(Name, "each direction has its own keys", !isReadAsFromServer, "client keys read a client packet");
            report.Check(Name, "another connection seed cannot read the packet", !isReadWithOtherSeed, "another seed read the packet");
        }

        private void RunTamperingChecks(SyncLabReport report)
        {
            NetworkRandomRegistry serverRegistry = CreateRegistry(TAMPERING_SEED, true);
            NetworkRandomRegistry clientRegistry = CreateRegistry(TAMPERING_SEED, false);
            NetworkPacket genuine = EncryptPacket(serverRegistry, PacketType.ReplicateString, DeliveryTier.ImportantSortable, 0);
            byte[] tamperedPayload = (byte[])genuine.Payload.Clone();
            tamperedPayload[tamperedPayload.Length - 1] ^= 0xFF;
            NetworkPacket tampered = genuine.WithPayload(true, tamperedPayload);

            bool isTamperedRejected = !clientRegistry.TryDecrypt(CONNECTION_ID, tampered, 0, out byte[] tamperedPlainPayload);
            bool isGenuineRead = IsDecryptedToOriginal(clientRegistry, genuine, 0);

            report.Check(Name, "tampered ciphertext is rejected without an exception", isTamperedRejected, "tampered packet was decrypted");
            report.Check(Name, "the genuine copy still decrypts after a tampered one", isGenuineRead, "the IV was lost with the tampered packet");
        }

        private void RunTier(SyncLabReport report, PacketMetadata metadata)
        {
            Random random = new Random(seed);
            NetworkRandomRegistry serverRegistry = CreateRegistry(seed, true);
            NetworkRandomRegistry clientRegistry = CreateRegistry(seed, false);
            DeliveryChannel sender = new DeliveryChannel();
            DeliveryChannel receiver = new DeliveryChannel();
            List<InFlightPacket> inFlight = new List<InFlightPacket>();
            List<NetworkPacket> ready = new List<NetworkPacket>();
            List<byte[]> resends = new List<byte[]>();
            List<byte[]> sentPayloads = new List<byte[]>();
            List<int> executed = new List<int>();
            DeliveryTier tier = NetworkPacket.ResolveTier(metadata);
            DeliveryStream stream = NetworkPacket.StreamOf(tier);
            int encryptedSentCount = 0;
            int discardedCount = 0;
            int failedDecryptCount = 0;
            int wrongPayloadCount = 0;
            float now = 0f;

            while (now < MAX_SIMULATED_SECONDS)
            {
                for (int i = 0; i < MESSAGES_PER_STEP && sentPayloads.Count < MESSAGE_COUNT; i++)
                {
                    int messageIndex = sentPayloads.Count;
                    PacketType packetType = ROTATED_PACKET_TYPES[messageIndex % ROTATED_PACKET_TYPES.Length];
                    bool isEncrypted = random.NextDouble() < ENCRYPTED_CHANCE;
                    byte[] payload = CreatePayload(messageIndex);
                    uint packetID = sender.TakeNextPacketID(stream);
                    byte[] wirePayload = isEncrypted ? serverRegistry.Encrypt(CONNECTION_ID, packetType, stream, packetID, payload) : payload;
                    NetworkPacket packet = new NetworkPacket(isEncrypted, packetType, NetworkPacket.MetadataOf(tier, isEncrypted), packetID, 0, wirePayload);
                    byte[] data = packet.Serialize(true);
                    sender.RegisterSent(packet, data, now);
                    Transmit(random, inFlight, data, true, now);
                    sentPayloads.Add(payload);

                    if (isEncrypted)
                        encryptedSentCount++;
                }

                resends.Clear();
                sender.CollectResends(now, RESEND_SECONDS, resends);

                for (int i = 0; i < resends.Count; i++)
                {
                    Transmit(random, inFlight, resends[i], true, now);
                }

                for (int i = inFlight.Count - 1; i >= 0; i--)
                {
                    if (inFlight[i].deliverAt > now)
                        continue;

                    InFlightPacket delivered = inFlight[i];
                    inFlight.RemoveAt(i);

                    if (!NetworkPacket.TryDeserialize(delivered.data, true, out NetworkPacket received))
                        continue;

                    if (!delivered.isToReceiver)
                    {
                        sender.Acknowledge(received.Stream, received.PacketID);
                        continue;
                    }

                    if (received.IsEncrypted)
                    {
                        if (clientRegistry.HasDiscardedIV(CONNECTION_ID, received))
                        {
                            discardedCount++;

                            if (received.Stream != DeliveryStream.Simple)
                                SendAcknowledge(random, inFlight, received, now);

                            continue;
                        }

                        if (!clientRegistry.TryDecrypt(CONNECTION_ID, received, receiver.FirstMissingPacketID(received.Stream), out byte[] plainPayload))
                        {
                            failedDecryptCount++;
                            continue;
                        }

                        received = received.WithPayload(false, plainPayload);
                    }

                    ready.Clear();

                    if (receiver.Receive(received, ready))
                        SendAcknowledge(random, inFlight, received, now);

                    clientRegistry.ForgetReceivedIVsBefore(CONNECTION_ID, received.Stream, receiver.FirstMissingPacketID(received.Stream));

                    for (int j = 0; j < ready.Count; j++)
                    {
                        byte[] executedPayload = ready[j].Payload;
                        int messageIndex = executedPayload.Length == PAYLOAD_SIZE ? BitConverter.ToInt32(executedPayload, 0) : -1;

                        if (messageIndex < 0 || messageIndex >= sentPayloads.Count || !IsSamePayload(executedPayload, sentPayloads[messageIndex]))
                        {
                            wrongPayloadCount++;
                            continue;
                        }

                        executed.Add(messageIndex);
                    }
                }

                bool isSettled = sentPayloads.Count == MESSAGE_COUNT && inFlight.Count == 0 && sender.PendingImportantCount == 0;

                if (isSettled)
                    break;

                now += STEP_SECONDS;
            }

            report.Info(Name, $"{tier}: {encryptedSentCount} of {MESSAGE_COUNT} encrypted, {discardedCount} late or repeated encrypted packets discarded");
            Evaluate(report, tier, executed, failedDecryptCount, wrongPayloadCount, clientRegistry.SavedIVCount(CONNECTION_ID), sender.PendingImportantCount, now);
        }

        private void Evaluate(SyncLabReport report, DeliveryTier tier, List<int> executed, int failedDecryptCount, int wrongPayloadCount, int savedIVCount, int pendingCount, float now)
        {
            string label = $"{tier}, {ENCRYPTED_CHANCE * 100f}% encrypted, {DROP_CHANCE * 100f}% loss, {DUPLICATE_CHANCE * 100f}% duplicates, reordering";

            report.Check(Name, $"{label}: every executed payload is the one that was sent", wrongPayloadCount == 0, $"{wrongPayloadCount} wrong payloads");
            report.Check(Name, $"{label}: no encrypted packet failed to decrypt", failedDecryptCount == 0, $"{failedDecryptCount} failures");

            if (tier == DeliveryTier.Simple || tier == DeliveryTier.Sortable)
            {
                report.Check(Name, $"{label}: some messages arrive", executed.Count > 0, "nothing arrived");
                return;
            }

            if (tier == DeliveryTier.Important)
            {
                HashSet<int> unique = new HashSet<int>(executed);
                bool isExactlyOnce = unique.Count == MESSAGE_COUNT && executed.Count == MESSAGE_COUNT;
                report.Check(Name, $"{label}: every message executed exactly once", isExactlyOnce, $"{executed.Count} executions, {unique.Count} unique");
            }
            else
            {
                bool isInOrder = executed.Count == MESSAGE_COUNT;

                for (int i = 0; isInOrder && i < executed.Count; i++)
                {
                    isInOrder = executed[i] == i;
                }

                report.Check(Name, $"{label}: all messages executed once and in order", isInOrder, $"{executed.Count} executions");
            }

            report.Check(Name, $"{tier}: receiver keeps no IVs after settling ({now:0.0} s)", savedIVCount == 0, $"{savedIVCount} IVs kept");
            report.Check(Name, $"{tier}: sender has no pending packets after settling", pendingCount == 0, $"{pendingCount} pending");
        }

        private NetworkRandomRegistry CreateRegistry(long connectionSeed, bool isServer)
        {
            NetworkRandomRegistry registry = new NetworkRandomRegistry();
            registry.Configure(CONNECTION_ID, connectionSeed, isServer);
            return registry;
        }

        private NetworkPacket EncryptPacket(NetworkRandomRegistry registry, PacketType packetType, DeliveryTier tier, uint packetID)
        {
            byte[] payload = CreatePayload((int)packetID);
            byte[] encryptedPayload = registry.Encrypt(CONNECTION_ID, packetType, NetworkPacket.StreamOf(tier), packetID, payload);
            return new NetworkPacket(true, packetType, NetworkPacket.MetadataOf(tier, true), packetID, 0, encryptedPayload);
        }

        private bool IsDecryptedToOriginal(NetworkRandomRegistry registry, NetworkPacket packet, uint firstMissingPacketID)
        {
            if (!registry.TryDecrypt(CONNECTION_ID, packet, firstMissingPacketID, out byte[] plainPayload))
                return false;

            return IsSamePayload(plainPayload, CreatePayload((int)packet.PacketID));
        }

        private byte[] CreatePayload(int messageIndex)
        {
            byte[] payload = new byte[PAYLOAD_SIZE];
            byte[] indexBytes = BitConverter.GetBytes(messageIndex);
            Buffer.BlockCopy(indexBytes, 0, payload, 0, indexBytes.Length);

            for (int i = indexBytes.Length; i < PAYLOAD_SIZE; i++)
            {
                payload[i] = (byte)(messageIndex * 31 + i);
            }

            return payload;
        }

        private bool IsSamePayload(byte[] left, byte[] right)
        {
            if (left.Length != right.Length)
                return false;

            for (int i = 0; i < left.Length; i++)
            {
                if (left[i] != right[i])
                    return false;
            }

            return true;
        }

        private static void SendAcknowledge(Random random, List<InFlightPacket> inFlight, NetworkPacket received, float now)
        {
            NetworkPacket acknowledge = new NetworkPacket(false, received.PacketType, NetworkPacket.MetadataOf(received.Tier, false) | PacketMetadata.Acknowledge, received.PacketID, 0, null);
            Transmit(random, inFlight, acknowledge.Serialize(true), false, now);
        }

        private static void Transmit(Random random, List<InFlightPacket> inFlight, byte[] data, bool isToReceiver, float now)
        {
            if (random.NextDouble() < DROP_CHANCE)
                return;

            inFlight.Add(new InFlightPacket(data, isToReceiver, now + (float)random.NextDouble() * MAX_DELAY_SECONDS));

            if (random.NextDouble() < DUPLICATE_CHANCE)
                inFlight.Add(new InFlightPacket(data, isToReceiver, now + (float)random.NextDouble() * MAX_DELAY_SECONDS));
        }

        private readonly struct InFlightPacket
        {
            public readonly byte[] data;
            public readonly bool isToReceiver;
            public readonly float deliverAt;

            public InFlightPacket(byte[] data, bool isToReceiver, float deliverAt)
            {
                this.data = data;
                this.isToReceiver = isToReceiver;
                this.deliverAt = deliverAt;
            }
        }
    }
}
