using NetBanana.RPC;

namespace NetBanana.Sync
{
    internal readonly struct InboxEntry
    {
        private readonly ReplicationMessage replication;
        private readonly RPCCall call;

        public ReplicationMessage Replication => replication;
        public RPCCall Call => call;
        public bool IsCall => call != null;

        public InboxEntry(ReplicationMessage replication)
        {
            this.replication = replication;
            call = null;
        }

        public InboxEntry(RPCCall call)
        {
            replication = null;
            this.call = call;
        }
    }
}
