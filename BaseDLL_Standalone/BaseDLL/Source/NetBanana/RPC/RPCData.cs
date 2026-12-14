using System;
using System.Reflection;
using NetBanana.Packets;
using NetBanana.Sync;

namespace NetBanana.RPC
{
    internal sealed class RPCData
    {
        private readonly MethodInfo method;
        private readonly uint id;
        private readonly RPCTarget target;
        private readonly PacketMetadata metadata;
        private readonly Type[] parameterTypes;

        public MethodInfo Method => method;
        public uint ID => id;
        public RPCTarget Target => target;
        public PacketMetadata Metadata => metadata;
        public Type[] ParameterTypes => parameterTypes;
        public DeliveryTier Tier => NetworkPacket.ResolveTier(metadata);

        public RPCData(MethodInfo method, uint id, RPCTarget target, PacketMetadata metadata, Type[] parameterTypes)
        {
            this.method = method;
            this.id = id;
            this.target = target;
            this.metadata = metadata;
            this.parameterTypes = parameterTypes;
        }
    }
}
