using System;
using System.IO;
using ianco99.ToolBox.Services;
using NetBanana.Messages.FundamentalTypes;
using NetBanana.Packets;
using NetBanana.RPC;

namespace NetBanana.Messages.ArchitecturalTypes
{
    internal sealed class NetRPC : NetMessage
    {
        public const int MAX_ARGUMENT_COUNT = 32;
        public const int PATH_LENGTH = 2;

        private const int ROOT_INDEX = 0;
        private const int RPC_ID_INDEX = 1;

        private PrimitiveMessageRegistry PrimitiveMessageRegistry => ServiceProvider.Instance.GetService<PrimitiveMessageRegistry>();

        private uint[] path;
        private uint callID;
        private int callerClientID;
        private RPCCallKind kind;
        private object[] arguments;
        private Type[] argumentTypes;

        public override PacketType PacketType => PacketType.RPC;
        public uint[] Path => path;
        public uint RootID => path[ROOT_INDEX];
        public uint RPCID => path[RPC_ID_INDEX];
        public uint CallID => callID;
        public int CallerClientID => callerClientID;
        public RPCCallKind Kind => kind;
        public object[] Arguments => arguments;
        public Type[] ArgumentTypes => argumentTypes;

        public NetRPC()
        {
            path = new uint[PATH_LENGTH];
            arguments = Array.Empty<object>();
            argumentTypes = Type.EmptyTypes;
        }

        public NetRPC(RPCCall call)
        {
            path = new uint[] { call.RootID, call.RPCID };
            callID = call.CallID;
            callerClientID = call.CallerClientID;
            kind = call.Kind;
            arguments = call.Arguments;
            argumentTypes = call.ArgumentTypes;
        }

        public RPCCall ToCall(PacketMetadata metadata)
        {
            return new RPCCall(RootID, RPCID, callID, callerClientID, kind, arguments, argumentTypes, metadata);
        }

        protected override void Write(BinaryWriter writer)
        {
            writer.Write(path.Length);

            for (int i = 0; i < path.Length; i++)
            {
                writer.Write(path[i]);
            }

            writer.Write(callID);
            writer.Write(callerClientID);
            writer.Write((byte)kind);
            writer.Write(arguments.Length);

            for (int i = 0; i < arguments.Length; i++)
            {
                PrimitiveMessageRegistry.WriteTaggedValue(writer, arguments[i], argumentTypes[i]);
            }
        }

        protected override void Read(BinaryReader reader)
        {
            int pathLength = reader.ReadInt32();

            if (pathLength != PATH_LENGTH)
                throw new InvalidDataException($"RPC path has {pathLength} segments; it must be [root, rpc]");

            path = new uint[PATH_LENGTH];

            for (int i = 0; i < PATH_LENGTH; i++)
            {
                path[i] = reader.ReadUInt32();
            }

            callID = reader.ReadUInt32();
            callerClientID = reader.ReadInt32();
            byte kindValue = reader.ReadByte();

            if (kindValue != (byte)RPCCallKind.Request && kindValue != (byte)RPCCallKind.Mirror)
                throw new InvalidDataException($"RPC {path[RPC_ID_INDEX]} on root {path[ROOT_INDEX]} has an unknown kind {kindValue}");

            kind = (RPCCallKind)kindValue;
            int argumentCount = reader.ReadInt32();

            if (argumentCount < 0 || argumentCount > MAX_ARGUMENT_COUNT)
                throw new InvalidDataException($"RPC {path[RPC_ID_INDEX]} on root {path[ROOT_INDEX]} claims {argumentCount} arguments");

            arguments = new object[argumentCount];
            argumentTypes = new Type[argumentCount];

            for (int i = 0; i < argumentCount; i++)
            {
                if (!PrimitiveMessageRegistry.TryReadTaggedValue(reader, out object value, out Type valueType))
                    throw new InvalidDataException($"RPC {path[RPC_ID_INDEX]} on root {path[ROOT_INDEX]} argument {i} has an unknown type tag");

                arguments[i] = value;
                argumentTypes[i] = valueType;
            }

            if (reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException($"RPC {path[RPC_ID_INDEX]} on root {path[ROOT_INDEX]} has {reader.BaseStream.Length - reader.BaseStream.Position} bytes left over");
        }
    }
}
