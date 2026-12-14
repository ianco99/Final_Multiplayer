using System;
using NetBanana.Packets;

namespace NetBanana.RPC
{
    internal sealed class RPCCall
    {
        private readonly uint rootID;
        private readonly uint rpcID;
        private readonly uint callID;
        private readonly int callerClientID;
        private readonly RPCCallKind kind;
        private readonly object[] arguments;
        private readonly Type[] argumentTypes;
        private readonly PacketMetadata metadata;

        public uint RootID => rootID;
        public uint RPCID => rpcID;
        public uint CallID => callID;
        public int CallerClientID => callerClientID;
        public RPCCallKind Kind => kind;
        public object[] Arguments => arguments;
        public Type[] ArgumentTypes => argumentTypes;
        public PacketMetadata Metadata => metadata;
        public DeliveryTier Tier => NetworkPacket.ResolveTier(metadata);

        public RPCCall(uint rootID, uint rpcID, uint callID, int callerClientID, RPCCallKind kind, object[] arguments, Type[] argumentTypes, PacketMetadata metadata)
        {
            this.rootID = rootID;
            this.rpcID = rpcID;
            this.callID = callID;
            this.callerClientID = callerClientID;
            this.kind = kind;
            this.arguments = arguments;
            this.argumentTypes = argumentTypes;
            this.metadata = metadata;
        }

        public bool HasArgumentsOf(Type[] parameterTypes)
        {
            if (arguments.Length != parameterTypes.Length || argumentTypes.Length != parameterTypes.Length)
                return false;

            for (int i = 0; i < parameterTypes.Length; i++)
            {
                if (argumentTypes[i] != parameterTypes[i])
                    return false;

                if (arguments[i] == null && parameterTypes[i] != typeof(string))
                    return false;

                if (arguments[i] != null && arguments[i].GetType() != parameterTypes[i])
                    return false;
            }

            return true;
        }
    }
}
