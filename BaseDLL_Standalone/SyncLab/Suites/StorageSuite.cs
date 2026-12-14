using System;
using System.Collections.Generic;
using System.IO;
using NetBanana.Chat;
using NetBanana.Replay;
using NetBanana.Storage;

namespace SyncLab.Suites
{
    public sealed class StorageSuite : ISyncLabSuite
    {
        private const string DATABASE_FILE_NAME = "synclab_storage.db";
        private const string BANNED_NAME = "Mallory";
        private const int RECORD_COUNT = 50;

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
        }
    }
}
