using System;
using System.Text;
using NetBanana.Packets;

namespace NetBanana.Sync
{
    internal sealed class ReplicationMessage
    {
        private readonly uint[] path;
        private readonly object value;
        private readonly Type valueType;
        private readonly PacketMetadata metadata;
        private readonly int authorClientID;
        private readonly uint packetID;
        private readonly int sourceConnectionID;
        private string pathKey;

        public uint[] Path => path;
        public object Value => value;
        public Type ValueType => valueType;
        public PacketMetadata Metadata => metadata;
        public int AuthorClientID => authorClientID;
        public uint PacketID => packetID;
        public int SourceConnectionID => sourceConnectionID;
        public uint RootID => path[0];
        public string PathKey
        {
            get
            {
                if (pathKey == null)
                    pathKey = BuildPathKey(path);

                return pathKey;
            }
        }
        public bool IsStructural => path.Length > 1 && (path[path.Length - 1] == SyncPath.NULL_SEGMENT ||
            path[path.Length - 1] == SyncPath.COUNT_SEGMENT || path[path.Length - 1] == SyncPath.TYPE_SEGMENT ||
            (path.Length > 2 && path[path.Length - 2] == SyncPath.DIMENSION_SEGMENT));

        public ReplicationMessage(uint[] path, object value, Type valueType, PacketMetadata metadata, int authorClientID)
        {
            this.path = path;
            this.value = value;
            this.valueType = valueType;
            this.metadata = metadata;
            this.authorClientID = authorClientID;
            packetID = 0;
            sourceConnectionID = -1;
        }

        public ReplicationMessage(uint[] path, object value, PacketMetadata metadata, int authorClientID, uint packetID, int sourceConnectionID)
        {
            this.path = path;
            this.value = value;
            valueType = value == null ? typeof(string) : value.GetType();
            this.metadata = metadata;
            this.authorClientID = authorClientID;
            this.packetID = packetID;
            this.sourceConnectionID = sourceConnectionID;
        }

        private static string BuildPathKey(uint[] path)
        {
            StringBuilder builder = new StringBuilder();

            for (int i = 0; i < path.Length; i++)
            {
                builder.Append(path[i]);
                builder.Append('.');
            }

            return builder.ToString();
        }
    }
}
