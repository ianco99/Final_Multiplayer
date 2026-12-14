using System;
using System.Collections.Generic;
using NetBanana.Packets;
using NetBanana.Packets.Delivery;

namespace SyncLab.Suites
{
    public sealed class DeliverySuite : ISyncLabSuite
    {
        private const int MESSAGE_COUNT = 2000;
        private const float DROP_CHANCE = 0.2f;
        private const float DUPLICATE_CHANCE = 0.1f;
        private const float MAX_DELAY_SECONDS = 0.05f;
        private const float STEP_SECONDS = 0.01f;
        private const float RESEND_SECONDS = 0.1f;
        private const float MAX_SIMULATED_SECONDS = 600f;
        private const int MESSAGES_PER_STEP = 20;
        private const uint LATE_RPC_NEWER_ID = 5;
        private const uint LATE_RPC_OLDER_ID = 3;

        private readonly int seed;

        public string Name => "delivery";

        public DeliverySuite(int seed)
        {
            this.seed = seed;
        }

        public void Run(SyncLabReport report)
        {
            RunTier(report, PacketMetadata.Important, PacketType.ReplicateInt);
            RunTier(report, PacketMetadata.ImportantSortable, PacketType.ReplicateInt);
            RunTier(report, PacketMetadata.Critical, PacketType.ReplicateInt);
            RunTier(report, PacketMetadata.Sortable, PacketType.Ping);
            RunTier(report, PacketMetadata.Simple, PacketType.ReplicateInt);
            RunLateSortableRPCCheck(report);
        }

        private void RunLateSortableRPCCheck(SyncLabReport report)
        {
            DeliveryChannel receiver = new DeliveryChannel();
            List<NetworkPacket> ready = new List<NetworkPacket>();
            NetworkPacket newerCall = new NetworkPacket(false, PacketType.RPC, PacketMetadata.Sortable, LATE_RPC_NEWER_ID, 0, Array.Empty<byte>());
            NetworkPacket olderCall = new NetworkPacket(false, PacketType.RPC, PacketMetadata.Sortable, LATE_RPC_OLDER_ID, 0, Array.Empty<byte>());

            receiver.Receive(newerCall, ready);
            receiver.Receive(olderCall, ready);

            report.Check(Name, "Sortable: a late RPC packet reaches the RPC layer, which filters per root and method", ready.Count == 2, $"{ready.Count} of 2 delivered");
        }

        private void RunTier(SyncLabReport report, PacketMetadata metadata, PacketType packetType)
        {
            Random random = new Random(seed);
            DeliveryChannel sender = new DeliveryChannel();
            DeliveryChannel receiver = new DeliveryChannel();
            List<InFlightPacket> inFlight = new List<InFlightPacket>();
            List<NetworkPacket> ready = new List<NetworkPacket>();
            List<byte[]> resends = new List<byte[]>();
            List<int> executed = new List<int>();
            DeliveryTier tier = NetworkPacket.ResolveTier(metadata);
            DeliveryStream stream = NetworkPacket.StreamOf(tier);
            float now = 0f;
            int sentCount = 0;

            while (now < MAX_SIMULATED_SECONDS)
            {
                for (int i = 0; i < MESSAGES_PER_STEP && sentCount < MESSAGE_COUNT; i++)
                {
                    uint packetID = sender.TakeNextPacketID(stream);
                    NetworkPacket packet = new NetworkPacket(false, packetType, NetworkPacket.MetadataOf(tier, false), packetID, 0, BitConverter.GetBytes(sentCount));
                    byte[] data = packet.Serialize(true);
                    sender.RegisterSent(packet, data, now);
                    Transmit(random, inFlight, data, true, now);
                    sentCount++;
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

                    ready.Clear();

                    if (receiver.Receive(received, ready))
                    {
                        NetworkPacket acknowledge = new NetworkPacket(false, received.PacketType, NetworkPacket.MetadataOf(received.Tier, false) | PacketMetadata.Acknowledge, received.PacketID, 0, null);
                        Transmit(random, inFlight, acknowledge.Serialize(true), false, now);
                    }

                    for (int j = 0; j < ready.Count; j++)
                    {
                        executed.Add(BitConverter.ToInt32(ready[j].Payload, 0));
                    }
                }

                bool isSettled = sentCount == MESSAGE_COUNT && inFlight.Count == 0 && sender.PendingImportantCount == 0;

                if (isSettled)
                    break;

                now += STEP_SECONDS;
            }

            Evaluate(report, tier, executed, sender, receiver, now);
        }

        private void Evaluate(SyncLabReport report, DeliveryTier tier, List<int> executed, DeliveryChannel sender, DeliveryChannel receiver, float now)
        {
            string label = $"{tier} under {DROP_CHANCE * 100f}% loss, {DUPLICATE_CHANCE * 100f}% duplicates, reordering";

            if (tier == DeliveryTier.Important)
            {
                HashSet<int> unique = new HashSet<int>(executed);
                bool isExactlyOnce = unique.Count == MESSAGE_COUNT && executed.Count == MESSAGE_COUNT;
                report.Check(Name, $"{label}: every message executed exactly once", isExactlyOnce, $"{executed.Count} executions, {unique.Count} unique");
            }
            else if (tier == DeliveryTier.ImportantSortable || tier == DeliveryTier.Critical)
            {
                bool isInOrder = executed.Count == MESSAGE_COUNT;

                for (int i = 0; isInOrder && i < executed.Count; i++)
                {
                    isInOrder = executed[i] == i;
                }

                report.Check(Name, $"{label}: all messages executed once and in order", isInOrder, $"{executed.Count} executions");
                report.Check(Name, $"{tier}: nothing left held after settling", receiver.HeldImportantSortableCount == 0, $"{receiver.HeldImportantSortableCount} held");
            }
            else if (tier == DeliveryTier.Sortable)
            {
                bool isIncreasing = true;

                for (int i = 1; isIncreasing && i < executed.Count; i++)
                {
                    isIncreasing = executed[i] > executed[i - 1];
                }

                report.Check(Name, $"{label}: only newer messages executed", isIncreasing, "an older message was executed after a newer one");
            }
            else
            {
                report.Check(Name, $"{label}: some messages arrive, none required", executed.Count > 0, "nothing arrived");
            }

            if (tier != DeliveryTier.Simple && tier != DeliveryTier.Sortable)
                report.Check(Name, $"{tier}: sender has no pending packets after settling ({now:0.0} s)", sender.PendingImportantCount == 0, $"{sender.PendingImportantCount} pending");

            if (tier == DeliveryTier.Critical)
                report.Check(Name, "Critical packets stay saved after their ack", sender.SavedCriticals.Count == MESSAGE_COUNT, $"{sender.SavedCriticals.Count} saved");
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
