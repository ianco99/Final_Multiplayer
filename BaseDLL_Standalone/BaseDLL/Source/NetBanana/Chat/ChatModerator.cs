using System;
using System.Collections.Generic;
using System.IO;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Services;
using NetBanana.Authority;
using NetBanana.Chat.Events;
using NetBanana.Connections;
using NetBanana.Disconnects;
using NetBanana.Logs;
using NetBanana.Matchmaking;
using NetBanana.Storage;

namespace NetBanana.Chat
{
    public sealed class ChatModerator : IService
    {
        private const int BASE64_GROUP_BYTES = 3;
        private const int BASE64_GROUP_CHARACTERS = 4;

        public bool IsPersistance => false;

        private NetworkService NetworkService => ServiceProvider.Instance.GetService<NetworkService>();
        private NetworkAuthorityRegistry NetworkAuthority => ServiceProvider.Instance.GetService<NetworkAuthorityRegistry>();
        private PeerRegistry PeerRegistry => ServiceProvider.Instance.GetService<PeerRegistry>();
        private BanRegistry BanRegistry => ServiceProvider.Instance.GetService<BanRegistry>();
        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();

        private readonly BannedTermsFilter bannedTermsFilter;
        private readonly Dictionary<(int senderClientID, int transferID), int> chunksLeftByUpload;
        private NetworkChat chat;

        internal BannedTermsFilter BannedTermsFilter => bannedTermsFilter;

        public ChatModerator()
        {
            bannedTermsFilter = new BannedTermsFilter();
            chunksLeftByUpload = new Dictionary<(int senderClientID, int transferID), int>();
        }

        public void Bind(NetworkChat chat)
        {
            this.chat = chat;
        }

        public void UseStorage(ServerLaunchArguments arguments)
        {
            if (!arguments.HasDatabase)
            {
                bannedTermsFilter.LoadFile(arguments.BannedTermsPath);
                BanRegistry.SetFilePath(arguments.BannedUsersPath);
                return;
            }

            NetSystemDatabase database = new NetSystemDatabase(arguments.DatabasePath);
            ServiceProvider.Instance.AddService<NetSystemDatabase>(database);
            bannedTermsFilter.SetTerms(database.LoadBannedTerms());
            BanRegistry.UseDatabase(database);
            NetBananaConsole.Log($"Moderation reads the database {arguments.DatabasePath}: {bannedTermsFilter.TermCount} banned terms");
        }

        public void OnSubmitted(string text)
        {
            int senderClientID = NetworkAuthority.InvokingClientID;
            string senderName = NameOf(senderClientID);

            if (string.IsNullOrWhiteSpace(text))
                return;

            if (bannedTermsFilter.TryFindBannedTerm(text, out string bannedTerm))
            {
                BanAndKick(senderClientID, senderName, bannedTerm);
                return;
            }

            chat.Publish(senderClientID, senderName, text);
        }

        public void OnFileSubmitted(int transferID, string fileName, int totalBytes, int chunkCount)
        {
            int senderClientID = NetworkAuthority.InvokingClientID;
            string senderName = NameOf(senderClientID);
            string safeFileName = Path.GetFileName(fileName ?? string.Empty);
            NetworkSettings settings = NetworkService.Settings;

            if (bannedTermsFilter.TryFindBannedTerm(safeFileName, out string bannedTerm))
            {
                BanAndKick(senderClientID, senderName, bannedTerm);
                return;
            }

            int expectedChunks = (int)Math.Ceiling(totalBytes / (double)settings.ChatChunkBytes);

            if (safeFileName.Length == 0 || totalBytes <= 0 || totalBytes > settings.MaxChatFileBytes || chunkCount != expectedChunks)
            {
                NetBananaConsole.Warning($"File '{safeFileName}' from {senderName} refused ({totalBytes} bytes in {chunkCount} chunks)");
                return;
            }

            chunksLeftByUpload[(senderClientID, transferID)] = chunkCount;
            NetBananaConsole.Log($"{senderName} is sending {safeFileName} ({totalBytes} bytes, {chunkCount} chunks)");
            chat.PublishFile(senderClientID, senderName, transferID, safeFileName, totalBytes, chunkCount);
        }

        public void OnFileChunkSubmitted(int transferID, int chunkIndex, string base64Chunk)
        {
            int senderClientID = NetworkAuthority.InvokingClientID;
            (int senderClientID, int transferID) uploadKey = (senderClientID, transferID);
            int maxChunkCharacters = (int)Math.Ceiling(NetworkService.Settings.ChatChunkBytes / (double)BASE64_GROUP_BYTES) * BASE64_GROUP_CHARACTERS;

            if (!chunksLeftByUpload.TryGetValue(uploadKey, out int chunksLeft) || !ChatFile.IsValidBase64Chunk(base64Chunk) || base64Chunk.Length > maxChunkCharacters)
                return;

            if (chunksLeft <= 1)
                chunksLeftByUpload.Remove(uploadKey);
            else
                chunksLeftByUpload[uploadKey] = chunksLeft - 1;

            chat.PublishFileChunk(senderClientID, transferID, chunkIndex, base64Chunk);
        }

        private void BanAndKick(int senderClientID, string senderName, string bannedTerm)
        {
            BanRegistry.Ban(senderName, $"used banned term '{bannedTerm}'");
            EventBus.Raise<ClientBannedEvent>(senderClientID, senderName, bannedTerm);
            NetBananaConsole.Warning($"Chat from {senderName} contained '{bannedTerm}': kicked and banned");
            NetworkService.Kick(senderClientID, DisconnectReason.Banned, $"You were banned for using the term '{bannedTerm}'");
        }

        public bool TryApproveFileName(string fileName)
        {
            return !bannedTermsFilter.TryFindBannedTerm(fileName, out string ignoredTerm);
        }

        public string NameOf(int clientID)
        {
            if (clientID == Peer.SERVER_CLIENT_ID)
                return "Server";

            return PeerRegistry.TryGetByClient(clientID, out Peer peer) ? peer.Name : $"Client {clientID}";
        }
    }
}
