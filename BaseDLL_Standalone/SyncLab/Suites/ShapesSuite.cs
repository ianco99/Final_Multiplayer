using System;
using System.Collections.Generic;
using ianco99.ToolBox.Services;
using NetBanana.Messages.FundamentalTypes;
using NetBanana.Packets;
using NetBanana.Sync;
using SyncLab.Models;

namespace SyncLab.Suites
{
    public sealed class ShapesSuite : ISyncLabSuite
    {
        private const uint ROOT_ID = 1000;
        private const int RANDOM_ROUNDS = 300;

        private NetFieldsCache NetFieldsCache => ServiceProvider.Instance.GetService<NetFieldsCache>();
        private PrimitiveMessageRegistry PrimitiveMessageRegistry => ServiceProvider.Instance.GetService<PrimitiveMessageRegistry>();

        private readonly int seed;
        private readonly RootSnapshot rootSnapshot;
        private readonly ReplicationBinder replicationBinder;
        private readonly DeepComparer deepComparer;
        private readonly List<ReplicationMessage> messages;
        private uint nextPacketID;

        public string Name => "shapes";

        public ShapesSuite(int seed)
        {
            this.seed = seed;
            rootSnapshot = new RootSnapshot();
            replicationBinder = new ReplicationBinder();
            deepComparer = new DeepComparer();
            messages = new List<ReplicationMessage>();
        }

        public void Run(SyncLabReport report)
        {
            CheckValidation(report);

            ShapeRoot sender = new ShapeRoot();
            ShapeRoot receiver = new ShapeRoot();
            Node senderNode = new Node();

            FillInitial(sender);
            int messageCount = Sync(sender, receiver, senderNode);
            Expect(report, "initial full state", sender, receiver, $"{messageCount} messages");

            Sync(sender, receiver, senderNode);
            report.Check(Name, "no messages when nothing changed", messages.Count == 0, $"{messages.Count} messages sent for an unchanged graph");

            ApplyShrinkAndNull(sender);
            Sync(sender, receiver, senderNode);
            Expect(report, "shrink collections, null references, reshape arrays", sender, receiver, string.Empty);

            ApplyRegrow(sender);
            Sync(sender, receiver, senderNode);
            Expect(report, "regrow after shrink (A3.1 case)", sender, receiver, string.Empty);

            ApplySequenceOperations(sender);
            Sync(sender, receiver, senderNode);
            Expect(report, "queue dequeue/enqueue, stack pop/push, dictionary remove/add", sender, receiver, string.Empty);

            Random random = new Random(seed);
            bool isAlwaysEqual = true;
            string failure = string.Empty;

            for (int round = 0; round < RANDOM_ROUNDS && isAlwaysEqual; round++)
            {
                ApplyRandomMutation(sender, random);
                Sync(sender, receiver, senderNode);
                isAlwaysEqual = deepComparer.AreEqual(sender, receiver, typeof(ShapeRoot));

                if (!isAlwaysEqual)
                    failure = $"round {round}: {deepComparer.FirstDifference}";
            }

            report.Check(Name, $"{RANDOM_ROUNDS} random mutation rounds stay equal (seed {seed})", isAlwaysEqual, failure);

            ShapeRoot lateJoiner = new ShapeRoot();
            messages.Clear();
            rootSnapshot.CollectFullState(ROOT_ID, sender, messages);
            ApplyMessages(lateJoiner);
            Expect(report, "full state brings a late joiner up to date", sender, lateJoiner, $"{messages.Count} messages");
        }

        private void CheckValidation(SyncLabReport report)
        {
            report.Check(Name, "duplicate [Net] id across base and derived throws", Throws<DuplicateNetworkIDException>(typeof(DuplicateDerived)), "no exception");
            report.Check(Name, "circular reference type throws", Throws<CircularNetworkReferenceException>(typeof(CircularShape)), "no exception");
            report.Check(Name, "unsupported collection (HashSet) throws", Throws<UnsupportedNetworkTypeException>(typeof(UnsupportedShape)), "no exception");
            report.Check(Name, "private base-class fields are found", NetFieldsCache.TryGetField(typeof(ShapeRoot), 0, out NetField baseField) && baseField.FieldInfo.Name == "baseSecret", "baseSecret not found");
        }

        private bool Throws<ExceptionType>(Type type) where ExceptionType : Exception
        {
            try
            {
                NetFieldsCache.Validate(type);
            }
            catch (ExceptionType)
            {
                return true;
            }

            return false;
        }

        private int Sync(ShapeRoot sender, ShapeRoot receiver, Node senderNode)
        {
            messages.Clear();
            rootSnapshot.Diff(ROOT_ID, sender, senderNode, messages);
            ApplyMessages(receiver);
            return messages.Count;
        }

        private void ApplyMessages(ShapeRoot receiver)
        {
            for (int i = 0; i < messages.Count; i++)
            {
                byte[] payload = PrimitiveMessageRegistry.Encode(messages[i].Path, messages[i].Value, messages[i].ValueType, out PacketType packetType);
                PrimitiveMessageRegistry.TryDecode(packetType, payload, out uint[] path, out object value);
                ReplicationMessage received = new ReplicationMessage(path, value, messages[i].Metadata, 0, nextPacketID, 0);
                nextPacketID++;
                replicationBinder.Apply(receiver, received);
            }
        }

        private void Expect(SyncLabReport report, string checkName, ShapeRoot sender, ShapeRoot receiver, string detail)
        {
            bool isEqual = deepComparer.AreEqual(sender, receiver, typeof(ShapeRoot));
            report.Check(Name, checkName + (detail.Length > 0 ? $" ({detail})" : string.Empty), isEqual, deepComparer.FirstDifference);
        }

        private static void FillInitial(ShapeRoot root)
        {
            root.SetBase(42, "base name");
            root.sbyteValue = -5;
            root.byteValue = 250;
            root.shortValue = -30000;
            root.ushortValue = 60000;
            root.intValue = -123456;
            root.uintValue = 4000000000;
            root.longValue = -9000000000000;
            root.ulongValue = 18000000000000000000;
            root.floatValue = 3.25f;
            root.doubleValue = 2.718281828;
            root.decimalValue = 1234.5678m;
            root.boolValue = true;
            root.charValue = 'ñ';
            root.stringValue = "Hola, señor 🍌";
            root.nullString = null;
            root.kind = ShapeKind.Triangle;
            root.SetChild(new ShapeChild { value = 9.5, values = new List<int> { 1, 2, 3 } });
            root.structValue = new ShapeStruct { number = 7, inner = new ShapeInnerStruct { weight = 1.5f, label = "inner" }, kind = ShapeKind.Square };
            root.numbers = new int[] { 5, 6, 7, 8 };
            root.grid = new int[,] { { 1, 2, 3 }, { 4, 5, 6 } };
            root.cube = new float[2, 2, 2];
            root.cube[1, 1, 1] = 8.5f;
            root.cube[0, 1, 0] = -1f;
            root.jagged = new int[][] { new int[] { 1 }, null, new int[] { 2, 3 } };
            root.structList.Add(new ShapeStruct { number = 1, inner = new ShapeInnerStruct { weight = 2f, label = "a" } });
            root.structList.Add(new ShapeStruct { number = 2, inner = new ShapeInnerStruct { weight = 3f, label = "b" } });
            root.nestedLists.Add(new List<float> { 1f, 2f });
            root.nestedLists.Add(new List<float>());
            root.nestedLists.Add(new List<float> { 3f });
            root.queue.Enqueue(10);
            root.queue.Enqueue(20);
            root.queue.Enqueue(30);
            root.stack.Push("bottom");
            root.stack.Push("middle");
            root.stack.Push("top");
            root.dictionary.Add("alpha", new List<ShapeStruct> { new ShapeStruct { number = 100 } });
            root.dictionary.Add("beta", new List<ShapeStruct>());
            root.enumDictionary.Add(ShapeKind.Circle, 1);
            root.enumDictionary.Add(ShapeKind.Triangle, 3);
            root.children.Add(new ShapeChild { value = 1 });
            root.children.Add(null);
            root.children.Add(new ShapeChild { value = 3, values = new List<int> { 9 } });
            root.structKeyDictionary.Add(new ShapeStruct { number = 1, inner = new ShapeInnerStruct { label = "k1" } }, "first");
            root.structKeyDictionary.Add(new ShapeStruct { number = 2, inner = new ShapeInnerStruct { label = "k2" } }, "second");
        }

        private static void ApplyShrinkAndNull(ShapeRoot root)
        {
            root.SetChild(null);
            root.numbers = new int[] { 5 };
            root.grid = new int[,] { { 9 }, { 8 }, { 7 } };
            root.structList.RemoveAt(1);
            root.nestedLists.RemoveRange(1, 2);
            root.children[0] = null;
            root.dictionary.Remove("beta");
            root.stringValue = null;
        }

        private static void ApplyRegrow(ShapeRoot root)
        {
            root.SetChild(new ShapeChild { value = 77, values = new List<int> { 4, 4, 4 } });
            root.nestedLists.Add(new List<float> { 10f, 11f });
            root.nestedLists.Add(new List<float> { 12f });
            root.structList.Add(new ShapeStruct { number = 3, kind = ShapeKind.Triangle });
            root.children[0] = new ShapeChild { value = 5 };
            root.stringValue = "back";
            root.nestedLists[0].Add(99f);
            ShapeStruct mutated = root.structList[0];
            mutated.inner.label = "changed inside list";
            root.structList[0] = mutated;
        }

        private static void ApplySequenceOperations(ShapeRoot root)
        {
            root.queue.Dequeue();
            root.queue.Enqueue(40);
            root.stack.Pop();
            root.stack.Push("new top");
            root.dictionary.Add("gamma", new List<ShapeStruct> { new ShapeStruct { number = 1 }, new ShapeStruct { number = 2 } });
            root.dictionary["alpha"].Add(new ShapeStruct { number = 101 });
            root.enumDictionary.Remove(ShapeKind.Circle);
            root.enumDictionary.Add(ShapeKind.Square, 2);
            root.structKeyDictionary.Remove(new ShapeStruct { number = 1, inner = new ShapeInnerStruct { label = "k1" } });
        }

        private static void ApplyRandomMutation(ShapeRoot root, Random random)
        {
            int operation = random.Next(14);

            if (operation == 0)
                root.intValue = random.Next();
            else if (operation == 1)
                root.floatValue = (float)random.NextDouble();
            else if (operation == 2)
                root.stringValue = random.Next(4) == 0 ? null : "s" + random.Next(1000);
            else if (operation == 3)
                ResizeIntArray(root, random.Next(0, 6));
            else if (operation == 4)
                root.grid = new int[random.Next(0, 3), random.Next(0, 3)];
            else if (operation == 5 && root.structList.Count > 0)
                root.structList.RemoveAt(random.Next(root.structList.Count));
            else if (operation == 6)
                root.structList.Add(new ShapeStruct { number = random.Next(100), inner = new ShapeInnerStruct { label = "r" + random.Next(10) } });
            else if (operation == 7 && root.queue.Count > 0)
                root.queue.Dequeue();
            else if (operation == 8)
                root.queue.Enqueue(random.Next(100));
            else if (operation == 9)
                root.stack.Push("p" + random.Next(100));
            else if (operation == 10 && root.stack.Count > 0)
                root.stack.Pop();
            else if (operation == 11)
                root.dictionary["k" + random.Next(6)] = new List<ShapeStruct> { new ShapeStruct { number = random.Next(50) } };
            else if (operation == 12)
                root.dictionary.Remove("k" + random.Next(6));
            else if (operation == 13)
                root.SetChild(random.Next(3) == 0 ? null : new ShapeChild { value = random.NextDouble() });
        }

        private static void ResizeIntArray(ShapeRoot root, int length)
        {
            int[] resized = new int[length];

            for (int i = 0; i < length; i++)
            {
                resized[i] = i * 3;
            }

            root.numbers = resized;
        }
    }
}
