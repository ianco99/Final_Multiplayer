using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using ianco99.ToolBox.Services;
using LiteDB;
using NetBanana.Replay;

namespace NetBanana.Storage
{
    public sealed class NetSystemDatabase : IService
    {
        public const string FILE_NAME = "NetBanana.db";

        private const string CONNECTION_FORMAT = "Filename={0};Connection=direct";
        private const string BANNED_TERMS_COLLECTION = "bannedTerms";
        private const string BANNED_USERS_COLLECTION = "bannedUsers";
        private const string REPLAYS_COLLECTION = "replays";
        private const string TERM_FIELD = "term";
        private const string NAME_FIELD = "name";
        private const string REASON_FIELD = "reason";
        private const string DATE_FIELD = "dateTicks";
        private const string PLAYERS_FIELD = "players";
        private const string MAP_FIELD = "map";
        private const string AUTHORITY_FIELD = "authority";
        private const string TRANSPORT_FIELD = "transport";
        private const string SIZE_FIELD = "sizeBytes";
        private const string DATA_FIELD = "data";
        private const string ID_FIELD = "_id";
        private const int OPEN_ATTEMPTS = 40;
        private const int RETRY_MILLISECONDS = 50;

        public bool IsPersistance => false;

        private readonly string databasePath;

        public string DatabasePath => databasePath;

        public NetSystemDatabase(string databasePath)
        {
            this.databasePath = databasePath;
        }

        public void SeedBannedTermsIfEmpty(IReadOnlyList<string> terms)
        {
            using (LiteDatabase database = Open())
            {
                ILiteCollection<BsonDocument> collection = database.GetCollection(BANNED_TERMS_COLLECTION);

                if (collection.Count() > 0)
                    return;

                for (int i = 0; i < terms.Count; i++)
                {
                    string term = terms[i].Trim();

                    if (term.Length == 0)
                        continue;

                    BsonDocument document = new BsonDocument();
                    document[TERM_FIELD] = term;
                    collection.Insert(document);
                }
            }
        }

        public List<string> LoadBannedTerms()
        {
            List<string> terms = new List<string>();

            using (LiteDatabase database = Open())
            {
                foreach (BsonDocument document in database.GetCollection(BANNED_TERMS_COLLECTION).FindAll())
                {
                    terms.Add(document[TERM_FIELD].AsString);
                }
            }

            return terms;
        }

        public bool IsBanned(string name)
        {
            using (LiteDatabase database = Open())
            {
                return database.GetCollection(BANNED_USERS_COLLECTION).Exists(Query.EQ(NAME_FIELD, new BsonValue(name.ToLowerInvariant())));
            }
        }

        public void Ban(string name, string reason)
        {
            using (LiteDatabase database = Open())
            {
                ILiteCollection<BsonDocument> collection = database.GetCollection(BANNED_USERS_COLLECTION);
                collection.EnsureIndex(NAME_FIELD);
                BsonDocument document = new BsonDocument();
                document[NAME_FIELD] = name.ToLowerInvariant();
                document[REASON_FIELD] = reason;
                document[DATE_FIELD] = DateTime.Now.Ticks;
                collection.Insert(document);
            }
        }

        public int SaveReplay(ReplayFile replayFile)
        {
            byte[] data = replayFile.ToBytes();

            using (LiteDatabase database = Open())
            {
                BsonDocument document = new BsonDocument();
                document[PLAYERS_FIELD] = replayFile.PlayerNames;
                document[MAP_FIELD] = replayFile.MapID;
                document[AUTHORITY_FIELD] = replayFile.Authority;
                document[TRANSPORT_FIELD] = replayFile.Transport;
                document[DATE_FIELD] = replayFile.DateTicks;
                document[SIZE_FIELD] = data.Length;
                document[DATA_FIELD] = data;
                return database.GetCollection(REPLAYS_COLLECTION, BsonAutoId.Int32).Insert(document).AsInt32;
            }
        }

        public void CollectReplays(List<ReplayEntry> entries)
        {
            entries.Clear();

            using (LiteDatabase database = Open())
            {
                foreach (BsonDocument document in database.GetCollection(REPLAYS_COLLECTION, BsonAutoId.Int32).FindAll())
                {
                    entries.Add(new ReplayEntry(document[ID_FIELD].AsInt32, document[PLAYERS_FIELD].AsString, document[MAP_FIELD].AsString,
                        document[AUTHORITY_FIELD].AsInt32, document[TRANSPORT_FIELD].AsInt32, document[DATE_FIELD].AsInt64, document[SIZE_FIELD].AsInt32));
                }
            }
        }

        public bool TryLoadReplay(int replayID, out byte[] data)
        {
            using (LiteDatabase database = Open())
            {
                BsonDocument document = database.GetCollection(REPLAYS_COLLECTION, BsonAutoId.Int32).FindById(new BsonValue(replayID));
                data = document == null ? null : document[DATA_FIELD].AsBinary;
                return data != null;
            }
        }

        private LiteDatabase Open()
        {
            string directory = Path.GetDirectoryName(databasePath);

            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string connection = string.Format(CONNECTION_FORMAT, databasePath);

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return new LiteDatabase(connection);
                }
                catch (IOException) when (attempt < OPEN_ATTEMPTS)
                {
                    Thread.Sleep(RETRY_MILLISECONDS);
                }
            }
        }
    }
}
