using System;
using System.Collections.Generic;
using System.IO;
using ianco99.ToolBox.DataFlow;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Services;
using NetBanana.Authority;
using NetBanana.Connections.Events;
using NetBanana.Logs;
using NetBanana.Packets;

namespace NetBanana.Vault
{
    public sealed class CriticalVault : IService, IInitable, IDisposable
    {
        public bool IsPersistance => false;

        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();
        private NetworkAuthorityRegistry NetworkAuthority => ServiceProvider.Instance.GetService<NetworkAuthorityRegistry>();

        private string folder;

        public bool IsEnabled => !string.IsNullOrEmpty(folder);

        public CriticalVault()
        {
            folder = string.Empty;
        }

        public void Init()
        {
            EventBus.Subscribe<PeerDisposedEvent>(OnPeerDisposed);
        }

        public void LateInit()
        {
        }

        private void OnPeerDisposed(in PeerDisposedEvent peerDisposedEvent)
        {
            if (!IsEnabled || peerDisposedEvent.criticalPackets == null || peerDisposedEvent.criticalPackets.Count == 0)
                return;

            List<CriticalPacketRecord> records = new List<CriticalPacketRecord>(peerDisposedEvent.criticalPackets);
            CriticalVaultFile vaultFile = new CriticalVaultFile(NetworkAuthority.LocalClientID, peerDisposedEvent.connectionID, peerDisposedEvent.clientID,
                peerDisposedEvent.peerName, DateTime.Now.Ticks, records);
            string vaultPath = Path.Combine(folder, vaultFile.CreateFileName());

            Directory.CreateDirectory(folder);
            vaultFile.Write(vaultPath);
            NetBananaConsole.Log($"Critical vault saved: {vaultPath} ({records.Count} packets from connection {peerDisposedEvent.connectionID})");
        }

        public void SetFolder(string folder)
        {
            this.folder = folder ?? string.Empty;
        }

        public void Dispose()
        {
            EventBus.UnSubscribe<PeerDisposedEvent>(OnPeerDisposed);
        }
    }
}
