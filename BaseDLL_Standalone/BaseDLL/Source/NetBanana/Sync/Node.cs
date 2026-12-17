using System;
using System.Collections.Generic;

namespace NetBanana.Sync
{
    internal sealed class Node
    {
        private const int NO_COUNT = -1;

        private readonly Dictionary<uint, Node> childByID;
        private readonly List<uint> childIDsBuffer;
        private bool hasHash;
        private int hashValue;
        private bool hasNullState;
        private bool isNull;
        private bool hasConcreteType;
        private Type concreteType;
        private int count;
        private int[] dimensionLengths;

        public bool HasHash => hasHash;
        public int HashValue => hashValue;
        public bool HasNullState => hasNullState;
        public bool IsNull => isNull;
        public bool HasConcreteType => hasConcreteType;
        public Type ConcreteType => concreteType;
        public int Count => count;

        public Node()
        {
            childByID = new Dictionary<uint, Node>();
            childIDsBuffer = new List<uint>();
            count = NO_COUNT;
        }

        public Node GetOrCreateChild(uint id)
        {
            if (!childByID.TryGetValue(id, out Node child))
            {
                child = new Node();
                childByID.Add(id, child);
            }

            return child;
        }

        public void SetHash(int hashValue)
        {
            hasHash = true;
            this.hashValue = hashValue;
        }

        public void SetNullState(bool isNull)
        {
            hasNullState = true;
            this.isNull = isNull;

            if (!isNull)
                return;

            hasConcreteType = false;
            concreteType = null;
            ClearChildren();
        }

        public void SetConcreteType(Type concreteType)
        {
            if (hasConcreteType && this.concreteType == concreteType)
                return;

            hasConcreteType = true;
            this.concreteType = concreteType;
            ClearChildren();
        }

        public void SetCount(int count)
        {
            this.count = count;
        }

        public bool HasSameDimensions(int[] lengths)
        {
            if (dimensionLengths == null || dimensionLengths.Length != lengths.Length)
                return false;

            for (int i = 0; i < lengths.Length; i++)
            {
                if (dimensionLengths[i] != lengths[i])
                    return false;
            }

            return true;
        }

        public void SetDimensions(int[] lengths)
        {
            dimensionLengths = (int[])lengths.Clone();
        }

        public void RemoveChildrenFrom(int firstRemovedIndex)
        {
            childIDsBuffer.Clear();

            foreach (uint childID in childByID.Keys)
            {
                if (childID >= firstRemovedIndex)
                    childIDsBuffer.Add(childID);
            }

            for (int i = 0; i < childIDsBuffer.Count; i++)
            {
                childByID.Remove(childIDsBuffer[i]);
            }
        }

        public void ClearChildren()
        {
            childByID.Clear();
        }
    }
}
