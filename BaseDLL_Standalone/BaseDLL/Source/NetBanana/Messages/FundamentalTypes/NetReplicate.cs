using System;
using System.IO;

namespace NetBanana.Messages.FundamentalTypes
{
    internal abstract class NetReplicate : NetMessage
    {
        private uint[] path;

        public uint[] Path => path;
        public abstract Type ValueType { get; }
        public abstract object Value { get; }

        protected NetReplicate()
        {
            path = Array.Empty<uint>();
        }

        public void SetData(uint[] path, object value)
        {
            this.path = path;
            SetValue(value);
        }

        public void WriteArgument(BinaryWriter writer, object value)
        {
            SetValue(value);
            WriteValue(writer);
        }

        public object ReadArgument(BinaryReader reader)
        {
            ReadValue(reader);
            return Value;
        }

        protected abstract void SetValue(object value);
        protected abstract void WriteValue(BinaryWriter writer);
        protected abstract void ReadValue(BinaryReader reader);

        protected override void Write(BinaryWriter writer)
        {
            writer.Write(path.Length);

            for (int i = 0; i < path.Length; i++)
            {
                writer.Write(path[i]);
            }

            WriteValue(writer);
        }

        protected override void Read(BinaryReader reader)
        {
            int pathLength = reader.ReadInt32();
            path = new uint[pathLength];

            for (int i = 0; i < pathLength; i++)
            {
                path[i] = reader.ReadUInt32();
            }

            ReadValue(reader);
        }
    }
}
