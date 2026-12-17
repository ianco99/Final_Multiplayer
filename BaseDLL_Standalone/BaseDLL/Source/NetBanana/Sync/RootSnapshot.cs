using System;
using System.Collections;
using System.Collections.Generic;
using ianco99.ToolBox.Services;
using NetBanana.Logs;
using NetBanana.Packets;

namespace NetBanana.Sync
{
    internal sealed class RootSnapshot
    {
        private const int NULL_STRING_HASH = int.MinValue + 7;
        private const uint KEY_SEGMENT = 0;
        private const uint VALUE_SEGMENT = 1;

        private NetFieldsCache NetFieldsCache => ServiceProvider.Instance.GetService<NetFieldsCache>();

        private readonly List<uint> path;
        private readonly HashSet<object> visitedReferences;
        private List<ReplicationMessage> output;

        public RootSnapshot()
        {
            path = new List<uint>();
            visitedReferences = new HashSet<object>(new ReferenceComparer());
        }

        public void Diff(uint rootID, object root, Node rootNode, List<ReplicationMessage> output)
        {
            Begin(output);
            path.Add(rootID);
            visitedReferences.Add(root);
            WalkComposite(root, root.GetType(), rootNode, PacketMetadata.None, false);
            End();
        }

        public void CollectFullState(uint rootID, object root, List<ReplicationMessage> output)
        {
            Diff(rootID, root, new Node(), output);
        }

        private void Begin(List<ReplicationMessage> output)
        {
            this.output = output;
            path.Clear();
            visitedReferences.Clear();
        }

        private void End()
        {
            output = null;
            path.Clear();
            visitedReferences.Clear();
        }

        private void WalkComposite(object instance, Type type, Node node, PacketMetadata inheritedMetadata, bool isUnderStructure)
        {
            IReadOnlyList<NetField> fields = NetFieldsCache.GetFields(type);

            for (int i = 0; i < fields.Count; i++)
            {
                NetField field = fields[i];
                path.Add(field.ID);
                WalkValue(field.GetValue(instance), field.FieldType, node.GetOrCreateChild(field.ID), inheritedMetadata | field.Metadata, isUnderStructure);
                path.RemoveAt(path.Count - 1);
            }
        }

        private void WalkValue(object value, Type declaredType, Node node, PacketMetadata metadata, bool isUnderStructure)
        {
            NetValueKind kind = NetFieldsCache.GetKind(declaredType);

            if (kind == NetValueKind.Primitive)
            {
                EmitLeafIfChanged(value, declaredType, node, metadata, isUnderStructure);
                return;
            }

            if (kind == NetValueKind.Unsupported)
                return;

            if (!declaredType.IsValueType)
            {
                bool isNull = value == null;

                if (!node.HasNullState || node.IsNull != isNull)
                {
                    EmitStructural(SyncPath.NULL_SEGMENT, isNull, typeof(bool), metadata);
                    node.SetNullState(isNull);
                }

                if (isNull)
                    return;

                if (!visitedReferences.Add(value))
                {
                    NetBananaConsole.Error($"Shared or circular reference of {declaredType.Name} skipped while syncing");
                    return;
                }
            }

            if (kind == NetValueKind.Polymorphic)
            {
                WalkPolymorphic(value, declaredType, node, metadata);
                return;
            }

            if (kind == NetValueKind.Composite)
            {
                WalkComposite(value, declaredType, node, metadata, isUnderStructure || !declaredType.IsValueType);
                return;
            }

            if (kind == NetValueKind.Array)
            {
                WalkArray((Array)value, declaredType, node, metadata);
                return;
            }

            if (kind == NetValueKind.Dictionary)
            {
                WalkDictionary((IDictionary)value, declaredType, node, metadata);
                return;
            }

            WalkSequence(value, declaredType, node, metadata);
        }

        private void WalkPolymorphic(object value, Type polymorphicType, Node node, PacketMetadata metadata)
        {
            Type concreteType = value.GetType();

            if (!NetFieldsCache.IsImplementationOf(polymorphicType, concreteType))
            {
                NetBananaConsole.Error($"{concreteType.Name} is not a network implementation of {polymorphicType.Name}; skipped while syncing");
                return;
            }

            if (!node.HasConcreteType || node.ConcreteType != concreteType)
            {
                EmitStructural(SyncPath.TYPE_SEGMENT, NetFieldsCache.TypeKeyOf(concreteType), typeof(string), metadata);
                node.SetConcreteType(concreteType);
            }

            WalkComposite(value, concreteType, node, StructuralMetadata(metadata), true);
        }

        private void WalkSequence(object sequence, Type declaredType, Node node, PacketMetadata metadata)
        {
            List<object> items = new List<object>();
            NetFieldsCache.CopyItems(sequence, items);
            UpdateCount(node, items.Count, metadata);
            Type elementType = NetFieldsCache.GetElementType(declaredType);

            for (int i = 0; i < items.Count; i++)
            {
                path.Add((uint)i);
                WalkValue(items[i], elementType, node.GetOrCreateChild((uint)i), metadata, true);
                path.RemoveAt(path.Count - 1);
            }
        }

        private void WalkDictionary(IDictionary dictionary, Type declaredType, Node node, PacketMetadata metadata)
        {
            List<DictionaryEntry> entries = new List<DictionaryEntry>();

            foreach (DictionaryEntry entry in dictionary)
            {
                entries.Add(entry);
            }

            UpdateCount(node, entries.Count, metadata);
            Type keyType = NetFieldsCache.GetDictionaryKeyType(declaredType);
            Type valueType = NetFieldsCache.GetDictionaryValueType(declaredType);

            for (int i = 0; i < entries.Count; i++)
            {
                Node entryNode = node.GetOrCreateChild((uint)i);
                path.Add((uint)i);
                path.Add(KEY_SEGMENT);
                WalkValue(entries[i].Key, keyType, entryNode.GetOrCreateChild(KEY_SEGMENT), metadata, true);
                path[path.Count - 1] = VALUE_SEGMENT;
                WalkValue(entries[i].Value, valueType, entryNode.GetOrCreateChild(VALUE_SEGMENT), metadata, true);
                path.RemoveAt(path.Count - 1);
                path.RemoveAt(path.Count - 1);
            }
        }

        private void WalkArray(Array array, Type declaredType, Node node, PacketMetadata metadata)
        {
            int rank = array.Rank;
            int[] lengths = new int[rank];

            for (int dimension = 0; dimension < rank; dimension++)
            {
                lengths[dimension] = array.GetLength(dimension);
            }

            if (!node.HasSameDimensions(lengths))
            {
                for (int dimension = 0; dimension < rank; dimension++)
                {
                    path.Add(SyncPath.DIMENSION_SEGMENT);
                    path.Add((uint)dimension);
                    output.Add(new ReplicationMessage(path.ToArray(), lengths[dimension], typeof(int), StructuralMetadata(metadata), 0));
                    path.RemoveAt(path.Count - 1);
                    path.RemoveAt(path.Count - 1);
                }

                node.SetDimensions(lengths);
                node.ClearChildren();
            }

            WalkArrayDimension(array, declaredType.GetElementType(), node, metadata, new int[rank], 0);
        }

        private void WalkArrayDimension(Array array, Type elementType, Node node, PacketMetadata metadata, int[] indices, int dimension)
        {
            int length = array.GetLength(dimension);
            bool isLastDimension = dimension == array.Rank - 1;

            for (int i = 0; i < length; i++)
            {
                indices[dimension] = i;
                path.Add((uint)i);
                Node child = node.GetOrCreateChild((uint)i);

                if (isLastDimension)
                    WalkValue(array.GetValue(indices), elementType, child, metadata, true);
                else
                    WalkArrayDimension(array, elementType, child, metadata, indices, dimension + 1);

                path.RemoveAt(path.Count - 1);
            }
        }

        private void UpdateCount(Node node, int count, PacketMetadata metadata)
        {
            if (node.Count == count)
                return;

            EmitStructural(SyncPath.COUNT_SEGMENT, count, typeof(int), metadata);
            node.SetCount(count);
            node.RemoveChildrenFrom(count);
        }

        private void EmitStructural(uint markerSegment, object value, Type valueType, PacketMetadata metadata)
        {
            path.Add(markerSegment);
            output.Add(new ReplicationMessage(path.ToArray(), value, valueType, StructuralMetadata(metadata), 0));
            path.RemoveAt(path.Count - 1);
        }

        private void EmitLeafIfChanged(object value, Type declaredType, Node node, PacketMetadata metadata, bool isUnderStructure)
        {
            int hash = value == null ? NULL_STRING_HASH : value.GetHashCode();

            if (node.HasHash && node.HashValue == hash)
                return;

            node.SetHash(hash);
            output.Add(new ReplicationMessage(path.ToArray(), value, declaredType, LeafMetadata(metadata, isUnderStructure), 0));
        }

        private static PacketMetadata LeafMetadata(PacketMetadata metadata, bool isUnderStructure)
        {
            DeliveryTier tier = NetworkPacket.ResolveTier(metadata);
            bool isEncrypted = (metadata & PacketMetadata.Encrypted) != 0;

            if (tier == DeliveryTier.Important && isUnderStructure)
                tier = DeliveryTier.ImportantSortable;

            return NetworkPacket.MetadataOf(tier, isEncrypted);
        }

        private static PacketMetadata StructuralMetadata(PacketMetadata metadata)
        {
            DeliveryTier tier = NetworkPacket.ResolveTier(metadata) == DeliveryTier.Critical ? DeliveryTier.Critical : DeliveryTier.ImportantSortable;
            return NetworkPacket.MetadataOf(tier, (metadata & PacketMetadata.Encrypted) != 0);
        }
    }
}
