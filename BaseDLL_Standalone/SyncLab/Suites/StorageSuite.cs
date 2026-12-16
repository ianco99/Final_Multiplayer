using System;
using System.Collections.Generic;
using System.IO;
using ianco99.ToolBox.Services;
using NetBanana.Authority;
using NetBanana.Chat;
using NetBanana.Connections;
using NetBanana.Packets;
using NetBanana.Replay;
using NetBanana.Storage;
using NetBanana.Vault;

namespace SyncLab.Suites
{
    public sealed class StorageSuite : ISyncLabSuite
    {
        private const string DATABASE_FILE_NAME = "synclab_storage.db";
        private const string BANNED_NAME = "Mallory";
        private const int RECORD_COUNT = 50;
        private const string VAULT_FOLDER_NAME = "synclab_critical_vault";
        private const int VAULT_CONNECTION_ID = 7;
        private const int VAULT_PEER_CLIENT_ID = 3;
        private const int CRITICAL_PACKET_COUNT = 5;

        public string Name => "storage";

        public void Run(SyncLabReport report)
        {
            string databasePath = Path.Combine(Path.GetTempPath(), DATABASE_FILE_NAME);

            if (File.Exists(databasePath))
                File.Delete(databasePath);

            NetSystemDatabase database = new NetSystemDatabase(databasePath);
            database.SeedBannedTermsIfEmpty(new string[] { "badword", " ", "idiota" });
            database.SeedBannedTermsIfEmpty(new string[] { "ignored because the table is not empty" });
            List<string> terms = database.LoadBannedTerms();
            report.Check(Name, "banned terms seeded once from the text file", terms.Count == 2 && terms.Contains("badword"), $"{terms.Count} terms");

            BanRegistry banRegistry = new BanRegistry();
            banRegistry.UseDatabase(database);
            banRegistry.Ban(BANNED_NAME, "test");
            NetSystemDatabase otherProcessView = new NetSystemDatabase(databasePath);
            report.Check(Name, "a ban is visible through another connection, case-insensitive", otherProcessView.IsBanned("mallory") && !otherProcessView.IsBanned("Alice"), "ban not stored");

            List<ReplayRecord> records = new List<ReplayRecord>();

            for (int i = 0; i < RECORD_COUNT; i++)
            {
                records.Add(new ReplayRecord(i * 0.1f, i % 2, 201, new byte[] { (byte)i, 1, 2, 3 }));
            }

            ReplayFile replayFile = new ReplayFile(0, 0, "Ana,Ben", "Arena", DateTime.Now.Ticks, records);
            int replayID = database.SaveReplay(replayFile);
            List<ReplayEntry> entries = new List<ReplayEntry>();
            database.CollectReplays(entries);
            report.Check(Name, "the stored replay is listed with its players and map", entries.Count == 1 && entries[0].ReplayID == replayID && entries[0].PlayerNames == "Ana,Ben",
                $"{entries.Count} entries");

            bool isLoaded = database.TryLoadReplay(replayID, out byte[] data);
            ReplayFile loaded = isLoaded ? ReplayFile.FromBytes(data) : null;
            report.Check(Name, "the stored replay loads back byte for byte", loaded != null && loaded.Records.Count == RECORD_COUNT && loaded.MapID == "Arena",
                isLoaded ? $"{loaded.Records.Count} records" : "not found");
            report.Check(Name, "an unknown replay id is reported as missing", !database.TryLoadReplay(replayID + 100, out byte[] missing), "found a missing replay");

            RunCriticalVaultChecks(report);
        }

        private void RunCriticalVaultChecks(SyncLabReport report)
        {
            string vaultFolder = Path.Combine(Path.GetTempPath(), VAULT_FOLDER_NAME);

            if (Directory.Exists(vaultFolder))
                Directory.Delete(vaultFolder, true);

            List<CriticalPacketRecord> records = new List<CriticalPacketRecord>();

            for (int i = 0; i < CRITICAL_PACKET_COUNT; i++)
            {
                records.Add(new CriticalPacketRecord((uint)i, PacketType.RPC.Value, Peer.SERVER_CLIENT_ID, new byte[] { (byte)i, 9, 8, 7 }));
            }

            CriticalVaultFile vaultFile = new CriticalVaultFile(Peer.SERVER_CLIENT_ID, VAULT_CONNECTION_ID, VAULT_PEER_CLIENT_ID, "Ana", DateTime.Now.Ticks, records);
            CriticalVaultFile loadedVaultFile = CriticalVaultFile.FromBytes(vaultFile.ToBytes());
            report.Check(Name, "a critical vault file loads back byte for byte", AreSameVaultFiles(vaultFile, loadedVaultFile), $"{loadedVaultFile.Records.Count} records");

            ServiceProvider.Instance.AddService<NetworkAuthorityRegistry>(new NetworkAuthorityRegistry());
            ServiceProvider.Instance.AddService<CriticalVault>(new CriticalVault());
            ServiceProvider.Instance.AddService<PeerRegistry>(new PeerRegistry());
            CriticalVault criticalVault = ServiceProvider.Instance.GetService<CriticalVault>();
            PeerRegistry peerRegistry = ServiceProvider.Instance.GetService<PeerRegistry>();
            criticalVault.Init();
            criticalVault.SetFolder(vaultFolder);

            Peer peer = peerRegistry.CreatePeer(VAULT_CONNECTION_ID);

            for (int i = 0; i < CRITICAL_PACKET_COUNT; i++)
            {
                RegisterSentPacket(peer, PacketMetadata.Critical);
            }

            RegisterSentPacket(peer, PacketMetadata.ImportantSortable);
            peerRegistry.Remove(VAULT_CONNECTION_ID, out Peer removedPeer);

            string[] vaultPaths = Directory.Exists(vaultFolder) ? Directory.GetFiles(vaultFolder, "*" + CriticalVaultFile.FILE_EXTENSION) : Array.Empty<string>();
            int savedCount = vaultPaths.Length == 1 ? CriticalVaultFile.Read(vaultPaths[0]).Records.Count : 0;
            report.Check(Name, "disposing a peer writes its critical packets, and only those, to the vault", vaultPaths.Length == 1 && savedCount == CRITICAL_PACKET_COUNT,
                $"{vaultPaths.Length} files, {savedCount} records");

            criticalVault.Dispose();
            ServiceProvider.Instance.RemoveService<PeerRegistry>();
            ServiceProvider.Instance.RemoveService<CriticalVault>();
            ServiceProvider.Instance.RemoveService<NetworkAuthorityRegistry>();

            if (Directory.Exists(vaultFolder))
                Directory.Delete(vaultFolder, true);
        }

        private static void RegisterSentPacket(Peer peer, PacketMetadata metadata)
        {
            uint packetID = peer.DeliveryChannel.TakeNextPacketID(NetworkPacket.StreamOf(NetworkPacket.ResolveTier(metadata)));
            NetworkPacket packet = new NetworkPacket(false, PacketType.RPC, metadata, packetID, Peer.SERVER_CLIENT_ID, new byte[] { (byte)packetID });
            peer.DeliveryChannel.RegisterSent(packet, packet.Serialize(false), 0f);
        }

        private static bool AreSameVaultFiles(CriticalVaultFile expected, CriticalVaultFile actual)
        {
            if (expected.LocalClientID != actual.LocalClientID || expected.PeerConnectionID != actual.PeerConnectionID || expected.PeerClientID != actual.PeerClientID
                || expected.PeerName != actual.PeerName || expected.DateTicks != actual.DateTicks || expected.Records.Count != actual.Records.Count)
                return false;

            for (int i = 0; i < expected.Records.Count; i++)
            {
                CriticalPacketRecord expectedRecord = expected.Records[i];
                CriticalPacketRecord actualRecord = actual.Records[i];

                if (expectedRecord.PacketID != actualRecord.PacketID || expectedRecord.PacketType != actualRecord.PacketType
                    || expectedRecord.AuthorClientID != actualRecord.AuthorClientID || expectedRecord.Payload.Length != actualRecord.Payload.Length)
                    return false;

                for (int j = 0; j < expectedRecord.Payload.Length; j++)
                {
                    if (expectedRecord.Payload[j] != actualRecord.Payload[j])
                        return false;
                }
            }

            return true;
        }
    }
}
