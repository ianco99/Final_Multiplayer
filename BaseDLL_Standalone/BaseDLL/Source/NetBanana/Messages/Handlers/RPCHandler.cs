using ianco99.ToolBox.Services;
using NetBanana.Connections;
using NetBanana.Logs;
using NetBanana.Messages.ArchitecturalTypes;
using NetBanana.Packets;
using NetBanana.Sync;

namespace NetBanana.Messages.Handlers
{
    internal sealed class RPCHandler : IMessageHandler
    {
        private ReplicationInbox ReplicationInbox => ServiceProvider.Instance.GetService<ReplicationInbox>();

        private readonly NetRPC message = new NetRPC();

        public void Handle(Peer peer, NetworkPacket packet)
        {
            if (!message.TryLoadData(packet.Payload))
            {
                NetBananaConsole.Warning($"Malformed RPC from connection {peer.ConnectionID} dropped");
                return;
            }

            if (message.CallerClientID != packet.ClientID)
            {
                NetBananaConsole.Warning($"RPC {message.RPCID} on root {message.RootID} claims caller {message.CallerClientID} but came from client {packet.ClientID}; dropped");
                return;
            }

            ReplicationInbox.Enqueue(message.ToCall(packet.Metadata));
        }
    }
}
