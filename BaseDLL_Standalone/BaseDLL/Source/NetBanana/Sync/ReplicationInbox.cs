using System.Collections.Generic;
using ianco99.ToolBox.Services;
using NetBanana.RPC;

namespace NetBanana.Sync
{
    internal sealed class ReplicationInbox : IService
    {
        public bool IsPersistance => false;

        private readonly Queue<InboxEntry> receivedEntries;

        public int Count => receivedEntries.Count;

        public ReplicationInbox()
        {
            receivedEntries = new Queue<InboxEntry>();
        }

        public void Enqueue(ReplicationMessage message)
        {
            receivedEntries.Enqueue(new InboxEntry(message));
        }

        public void Enqueue(RPCCall call)
        {
            receivedEntries.Enqueue(new InboxEntry(call));
        }

        public bool TryDequeue(out InboxEntry entry)
        {
            if (receivedEntries.Count == 0)
            {
                entry = default;
                return false;
            }

            entry = receivedEntries.Dequeue();
            return true;
        }

        public void Clear()
        {
            receivedEntries.Clear();
        }
    }
}
