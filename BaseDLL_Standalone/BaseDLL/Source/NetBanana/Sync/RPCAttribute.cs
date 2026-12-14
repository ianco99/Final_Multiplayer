using System;
using NetBanana.Packets;

namespace NetBanana.Sync
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RPCAttribute : Attribute
    {
        private readonly uint id;
        private readonly RPCTarget target;
        private readonly PacketMetadata metadata;

        public uint ID => id;
        public RPCTarget Target => target;
        public PacketMetadata Metadata => metadata;

        public RPCAttribute(uint id, RPCTarget target, PacketMetadata metadata = PacketMetadata.ImportantSortable)
        {
            this.id = id;
            this.target = target;
            this.metadata = metadata;
        }
    }
}
