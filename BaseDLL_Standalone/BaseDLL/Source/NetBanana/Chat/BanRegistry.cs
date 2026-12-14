using System;
using System.Collections.Generic;
using System.IO;
using ianco99.ToolBox.Services;
using NetBanana.Logs;
using NetBanana.Storage;

namespace NetBanana.Chat
{
    public sealed class BanRegistry : IService
    {
        private const char FIELD_SEPARATOR = ';';
        private const int FIELD_COUNT = 3;
        private const int NAME_FIELD_INDEX = 0;
        private const int REASON_FIELD_INDEX = 2;
        private const string DATE_FORMAT = "yyyy-MM-dd HH:mm:ss";

        public bool IsPersistance => true;

        private readonly Dictionary<string, string> reasonByName;
        private string filePath;
        private NetSystemDatabase database;

        public BanRegistry()
        {
            reasonByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            filePath = string.Empty;
        }

        public void SetFilePath(string filePath)
        {
            this.filePath = filePath;
        }

        public void UseDatabase(NetSystemDatabase database)
        {
            this.database = database;
        }

        public bool IsBanned(string name)
        {
            if (database != null)
                return database.IsBanned(name);

            ReloadFile();
            return reasonByName.ContainsKey(name);
        }

        public void Ban(string name, string reason)
        {
            if (IsBanned(name))
                return;

            if (database != null)
            {
                database.Ban(name, reason);
            }
            else
            {
                reasonByName[name] = reason;
                AppendToFile(name, reason);
            }

            NetBananaConsole.Warning($"{name} banned: {reason}");
        }

        private void ReloadFile()
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return;

            string[] lines = File.ReadAllLines(filePath);

            for (int i = 0; i < lines.Length; i++)
            {
                string[] fields = lines[i].Split(FIELD_SEPARATOR, FIELD_COUNT);
                string name = fields[NAME_FIELD_INDEX].Trim();

                if (name.Length == 0)
                    continue;

                reasonByName[name] = fields.Length == FIELD_COUNT ? fields[REASON_FIELD_INDEX] : string.Empty;
            }
        }

        private void AppendToFile(string name, string reason)
        {
            if (string.IsNullOrEmpty(filePath))
                return;

            string directory = Path.GetDirectoryName(filePath);

            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            File.AppendAllText(filePath, $"{name}{FIELD_SEPARATOR}{DateTime.Now.ToString(DATE_FORMAT)}{FIELD_SEPARATOR}{reason}{Environment.NewLine}");
        }
    }
}
