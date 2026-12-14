using System;
using System.Collections.Generic;
using System.IO;
using ianco99.ToolBox.Services;
using NetBanana.Packets;

namespace NetBanana.Messages.FundamentalTypes
{
    internal sealed class PrimitiveMessageRegistry : IService
    {
        public bool IsPersistance => true;

        private readonly Dictionary<Type, NetReplicate> messageByValueType;
        private readonly Dictionary<int, NetReplicate> messageByPacketType;

        public PrimitiveMessageRegistry()
        {
            messageByValueType = new Dictionary<Type, NetReplicate>();
            messageByPacketType = new Dictionary<int, NetReplicate>();

            Register(new NetReplicateSByte());
            Register(new NetReplicateByte());
            Register(new NetReplicateShort());
            Register(new NetReplicateUShort());
            Register(new NetReplicateInt());
            Register(new NetReplicateUInt());
            Register(new NetReplicateLong());
            Register(new NetReplicateULong());
            Register(new NetReplicateFloat());
            Register(new NetReplicateDouble());
            Register(new NetReplicateDecimal());
            Register(new NetReplicateBool());
            Register(new NetReplicateChar());
            Register(new NetReplicateString());
        }

        public bool IsPrimitive(Type type) => messageByValueType.ContainsKey(type);

        public byte[] Encode(uint[] path, object value, Type valueType, out PacketType packetType)
        {
            Type wireType = valueType.IsEnum ? Enum.GetUnderlyingType(valueType) : valueType;

            if (!messageByValueType.TryGetValue(wireType, out NetReplicate message))
                throw new ArgumentException($"{valueType.Name} has no primitive message");

            object wireValue = valueType.IsEnum ? Convert.ChangeType(value, wireType) : value;
            message.SetData(path, wireValue);
            packetType = message.PacketType;
            return message.Serialize();
        }

        public bool TryDecode(PacketType packetType, byte[] payload, out uint[] path, out object value)
        {
            path = null;
            value = null;

            if (!messageByPacketType.TryGetValue(packetType.Value, out NetReplicate message))
                return false;

            if (!message.TryLoadData(payload))
                return false;

            path = message.Path;
            value = message.Value;
            return true;
        }

        public void WriteTaggedValue(BinaryWriter writer, object value, Type valueType)
        {
            if (!messageByValueType.TryGetValue(valueType, out NetReplicate message))
                throw new ArgumentException($"{valueType.Name} has no primitive message");

            writer.Write((byte)message.PacketType.Value);
            message.WriteArgument(writer, value);
        }

        public bool TryReadTaggedValue(BinaryReader reader, out object value, out Type valueType)
        {
            int packetTypeValue = reader.ReadByte();

            if (!messageByPacketType.TryGetValue(packetTypeValue, out NetReplicate message))
            {
                value = null;
                valueType = null;
                return false;
            }

            value = message.ReadArgument(reader);
            valueType = message.ValueType;
            return true;
        }

        private void Register(NetReplicate message)
        {
            messageByValueType.Add(message.ValueType, message);
            messageByPacketType.Add(message.PacketType.Value, message);
        }
    }
}
