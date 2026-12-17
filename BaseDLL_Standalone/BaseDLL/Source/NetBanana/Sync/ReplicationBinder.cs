using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using ianco99.ToolBox.Services;
using NetBanana.Logs;

namespace NetBanana.Sync
{
    internal sealed class ReplicationBinder
    {
        private const uint KEY_SEGMENT = 0;
        private const char KEY_SEPARATOR = '.';

        private NetFieldsCache NetFieldsCache => ServiceProvider.Instance.GetService<NetFieldsCache>();

        private readonly Dictionary<string, List<DictionaryEntryShadow>> shadowByDictionaryPath;
        private readonly List<string> forgottenKeysBuffer;

        public ReplicationBinder()
        {
            shadowByDictionaryPath = new Dictionary<string, List<DictionaryEntryShadow>>();
            forgottenKeysBuffer = new List<string>();
        }

        public void Apply(object root, ReplicationMessage message)
        {
            ApplyToValue(root, root.GetType(), message.Path, 1, message.Value);
        }

        public object ApplyToValue(object current, Type declaredType, uint[] path, int index, object incomingValue)
        {
            if (index >= path.Length)
                return ConvertLeaf(current, incomingValue, declaredType);

            uint segment = path[index];
            NetValueKind kind = NetFieldsCache.GetKind(declaredType);

            if (segment == SyncPath.NULL_SEGMENT && index == path.Length - 1)
                return ApplyNullState(current, declaredType, (bool)incomingValue);

            if (segment == SyncPath.TYPE_SEGMENT && index == path.Length - 1)
                return ApplyConcreteType(current, declaredType, kind, incomingValue as string);

            if (kind == NetValueKind.Primitive || kind == NetValueKind.Unsupported)
            {
                NetBananaConsole.Warning($"Path continues below a {declaredType.Name} value; message ignored");
                return current;
            }

            if (kind == NetValueKind.Polymorphic)
                return ApplyToPolymorphic(current, declaredType, path, index, incomingValue);

            if (current == null)
                current = NetFieldsCache.CreateInstance(declaredType);

            if (kind == NetValueKind.Composite)
                return ApplyToComposite(current, declaredType, path, index, incomingValue);

            if (kind == NetValueKind.List)
                return ApplyToList((IList)current, declaredType, path, index, incomingValue);

            if (kind == NetValueKind.Array)
                return ApplyToArray((Array)current, declaredType, path, index, incomingValue);

            if (kind == NetValueKind.Dictionary)
                return ApplyToDictionary((IDictionary)current, declaredType, path, index, incomingValue);

            return ApplyToSequence(current, declaredType, kind, path, index, incomingValue);
        }

        public void ForgetRoot(uint rootID)
        {
            ForgetPrefix(rootID.ToString() + KEY_SEPARATOR);
        }

        public void ForgetPrefix(string keyPrefix)
        {
            forgottenKeysBuffer.Clear();

            foreach (string key in shadowByDictionaryPath.Keys)
            {
                if (key.StartsWith(keyPrefix, StringComparison.Ordinal))
                    forgottenKeysBuffer.Add(key);
            }

            for (int i = 0; i < forgottenKeysBuffer.Count; i++)
            {
                shadowByDictionaryPath.Remove(forgottenKeysBuffer[i]);
            }
        }

        private object ApplyNullState(object current, Type declaredType, bool isNull)
        {
            if (declaredType.IsValueType)
                return current;

            if (isNull)
                return null;

            if (NetFieldsCache.GetKind(declaredType) == NetValueKind.Polymorphic)
                return current;

            return current ?? NetFieldsCache.CreateInstance(declaredType);
        }

        private object ApplyConcreteType(object current, Type declaredType, NetValueKind kind, string typeKey)
        {
            if (kind != NetValueKind.Polymorphic)
            {
                NetBananaConsole.Warning($"A concrete type arrived for {declaredType.Name}, which is not polymorphic; message ignored");
                return current;
            }

            if (!NetFieldsCache.TryResolveImplementation(declaredType, typeKey, out Type concreteType))
            {
                NetBananaConsole.Warning($"{typeKey} is not a network implementation of {declaredType.Name}; message ignored");
                return current;
            }

            if (current != null && current.GetType() == concreteType)
                return current;

            return NetFieldsCache.CreateInstance(concreteType);
        }

        private object ApplyToPolymorphic(object current, Type polymorphicType, uint[] path, int index, object incomingValue)
        {
            if (current == null)
            {
                NetBananaConsole.Warning($"{polymorphicType.Name} has no concrete type yet; message ignored");
                return null;
            }

            return ApplyToComposite(current, current.GetType(), path, index, incomingValue);
        }

        private object ApplyToComposite(object composite, Type declaredType, uint[] path, int index, object incomingValue)
        {
            if (!NetFieldsCache.TryGetField(declaredType, path[index], out NetField field))
            {
                NetBananaConsole.Warning($"{declaredType.Name} has no [Net({path[index]})] field; message ignored");
                return composite;
            }

            object child = field.GetValue(composite);
            object updatedChild = ApplyToValue(child, field.FieldType, path, index + 1, incomingValue);
            field.SetValue(composite, updatedChild);
            return composite;
        }

        private object ApplyToList(IList list, Type declaredType, uint[] path, int index, object incomingValue)
        {
            Type elementType = NetFieldsCache.GetElementType(declaredType);
            uint segment = path[index];

            if (segment == SyncPath.COUNT_SEGMENT)
            {
                ResizeList(list, (int)incomingValue, elementType);
                return list;
            }

            int elementIndex = (int)segment;

            if (list.Count <= elementIndex)
                ResizeList(list, elementIndex + 1, elementType);

            list[elementIndex] = ApplyToValue(list[elementIndex], elementType, path, index + 1, incomingValue);
            return list;
        }

        private object ApplyToSequence(object sequence, Type declaredType, NetValueKind kind, uint[] path, int index, object incomingValue)
        {
            Type elementType = NetFieldsCache.GetElementType(declaredType);
            List<object> items = new List<object>();
            NetFieldsCache.CopyItems(sequence, items);
            uint segment = path[index];

            if (segment == SyncPath.COUNT_SEGMENT)
            {
                ResizeItems(items, (int)incomingValue, elementType);
            }
            else
            {
                int elementIndex = (int)segment;

                if (items.Count <= elementIndex)
                    ResizeItems(items, elementIndex + 1, elementType);

                items[elementIndex] = ApplyToValue(items[elementIndex], elementType, path, index + 1, incomingValue);
            }

            NetFieldsCache.RebuildSequence(sequence, kind, items);
            return sequence;
        }

        private object ApplyToArray(Array array, Type declaredType, uint[] path, int index, object incomingValue)
        {
            Type elementType = declaredType.GetElementType();
            int rank = array.Rank;

            if (path[index] == SyncPath.DIMENSION_SEGMENT)
            {
                if (index + 1 >= path.Length)
                    return array;

                int dimension = (int)path[index + 1];
                int newLength = (int)incomingValue;

                if (dimension >= rank || array.GetLength(dimension) == newLength)
                    return array;

                int[] lengths = new int[rank];

                for (int i = 0; i < rank; i++)
                {
                    lengths[i] = i == dimension ? newLength : array.GetLength(i);
                }

                return Array.CreateInstance(elementType, lengths);
            }

            if (index + rank > path.Length)
                return array;

            int[] indices = new int[rank];

            for (int dimension = 0; dimension < rank; dimension++)
            {
                indices[dimension] = (int)path[index + dimension];

                if (indices[dimension] >= array.GetLength(dimension))
                    return array;
            }

            object element = array.GetValue(indices);
            array.SetValue(ApplyToValue(element, elementType, path, index + rank, incomingValue), indices);
            return array;
        }

        private object ApplyToDictionary(IDictionary dictionary, Type declaredType, uint[] path, int index, object incomingValue)
        {
            Type keyType = NetFieldsCache.GetDictionaryKeyType(declaredType);
            Type valueType = NetFieldsCache.GetDictionaryValueType(declaredType);
            List<DictionaryEntryShadow> shadow = GetShadow(dictionary, path, index);
            uint segment = path[index];

            if (segment == SyncPath.COUNT_SEGMENT)
            {
                ResizeShadow(shadow, (int)incomingValue, valueType);
            }
            else
            {
                if (index + 1 >= path.Length)
                    return dictionary;

                int entryIndex = (int)segment;

                if (shadow.Count <= entryIndex)
                    ResizeShadow(shadow, entryIndex + 1, valueType);

                DictionaryEntryShadow entry = shadow[entryIndex];

                if (path[index + 1] == KEY_SEGMENT)
                    entry = entry.WithKey(ApplyToValue(entry.key, keyType, path, index + 2, incomingValue));
                else
                    entry = entry.WithValue(ApplyToValue(entry.value, valueType, path, index + 2, incomingValue));

                shadow[entryIndex] = entry;
            }

            dictionary.Clear();

            for (int i = 0; i < shadow.Count; i++)
            {
                if (shadow[i].hasKey && shadow[i].key != null)
                    dictionary[shadow[i].key] = shadow[i].value;
            }

            return dictionary;
        }

        private List<DictionaryEntryShadow> GetShadow(IDictionary dictionary, uint[] path, int index)
        {
            StringBuilder builder = new StringBuilder();

            for (int i = 0; i < index; i++)
            {
                builder.Append(path[i]);
                builder.Append(KEY_SEPARATOR);
            }

            string key = builder.ToString();

            if (shadowByDictionaryPath.TryGetValue(key, out List<DictionaryEntryShadow> shadow))
                return shadow;

            shadow = new List<DictionaryEntryShadow>();

            foreach (DictionaryEntry entry in dictionary)
            {
                shadow.Add(new DictionaryEntryShadow(entry.Key, true, entry.Value));
            }

            shadowByDictionaryPath.Add(key, shadow);
            return shadow;
        }

        private void ResizeList(IList list, int count, Type elementType)
        {
            while (list.Count > count)
            {
                list.RemoveAt(list.Count - 1);
            }

            while (list.Count < count)
            {
                list.Add(NetFieldsCache.DefaultOf(elementType));
            }
        }

        private void ResizeItems(List<object> items, int count, Type elementType)
        {
            while (items.Count > count)
            {
                items.RemoveAt(items.Count - 1);
            }

            while (items.Count < count)
            {
                items.Add(NetFieldsCache.DefaultOf(elementType));
            }
        }

        private void ResizeShadow(List<DictionaryEntryShadow> shadow, int count, Type valueType)
        {
            while (shadow.Count > count)
            {
                shadow.RemoveAt(shadow.Count - 1);
            }

            while (shadow.Count < count)
            {
                shadow.Add(new DictionaryEntryShadow(null, false, NetFieldsCache.DefaultOf(valueType)));
            }
        }

        private object ConvertLeaf(object current, object incomingValue, Type declaredType)
        {
            if (incomingValue == null)
                return declaredType.IsValueType ? current : null;

            if (declaredType.IsEnum)
                return Enum.ToObject(declaredType, incomingValue);

            if (declaredType.IsInstanceOfType(incomingValue))
                return incomingValue;

            if (!NetFieldsCache.IsPrimitive(declaredType))
            {
                NetBananaConsole.Warning($"A primitive value arrived for {declaredType.Name}; message ignored");
                return current;
            }

            return Convert.ChangeType(incomingValue, declaredType);
        }

        private readonly struct DictionaryEntryShadow
        {
            public readonly object key;
            public readonly bool hasKey;
            public readonly object value;

            public DictionaryEntryShadow(object key, bool hasKey, object value)
            {
                this.key = key;
                this.hasKey = hasKey;
                this.value = value;
            }

            public DictionaryEntryShadow WithKey(object newKey) => new DictionaryEntryShadow(newKey, true, value);
            public DictionaryEntryShadow WithValue(object newValue) => new DictionaryEntryShadow(key, hasKey, newValue);
        }
    }
}
