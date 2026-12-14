using System;
using System.IO;
using System.Reflection;
using ianco99.ToolBox.Services;
using NetBanana.Connections;
using NetBanana.Messages.ArchitecturalTypes;
using NetBanana.Messages.Handlers;
using NetBanana.Packets;
using NetBanana.RPC;
using NetBanana.Sync;
using SyncLab.Models;

namespace SyncLab.Suites
{
    public sealed class RPCSuite : ISyncLabSuite
    {
        private const uint ROOT_ID = 1000;
        private const uint CALL_ID = 77;
        private const int CALLER_CLIENT_ID = 7;
        private const int OTHER_CLIENT_ID = 8;
        private const int CONNECTION_ID = 3;
        private const uint PACKET_ID = 9;
        private const int ARGUMENT_NUMBER = 42;
        private const string ARGUMENT_TEXT = "hello";
        private const int UNKNOWN_TYPE_TAG = 99;
        private const byte UNKNOWN_KIND = 7;
        private const int WRONG_PATH_LENGTH = 3;

        private NetMethodsCache NetMethodsCache => ServiceProvider.Instance.GetService<NetMethodsCache>();
        private ReplicationInbox ReplicationInbox => ServiceProvider.Instance.GetService<ReplicationInbox>();

        private static readonly Type[] baseCallParameterTypes = new Type[] { typeof(int), typeof(string) };

        private static readonly object[] everyTypeArguments = new object[]
        {
            (sbyte)-5, (byte)200, (short)-300, (ushort)60000, -70000, 4000000000u, -9000000000L, 18000000000000000000UL,
            1.5f, 2.25, 3.75m, true, 'ñ', ARGUMENT_TEXT, null,
        };

        private static readonly Type[] everyTypeArgumentTypes = new Type[]
        {
            typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong),
            typeof(float), typeof(double), typeof(decimal), typeof(bool), typeof(char), typeof(string), typeof(string),
        };

        public string Name => "rpc";

        public void Run(SyncLabReport report)
        {
            CheckLookups(report);
            CheckValidation(report);
            CheckMessage(report);
            CheckMalformedMessages(report);
            CheckArguments(report);
            CheckHandler(report);
        }

        private void CheckLookups(SyncLabReport report)
        {
            MethodInfo baseMethod = typeof(RPCShapeBase).GetMethod(nameof(RPCShapeBase.BaseCall));
            bool isFoundByID = NetMethodsCache.TryGetRPC(typeof(RPCShapeRoot), RPCShapeBase.BASE_CALL_ID, out RPCData rpcByID);
            bool isFoundByMethod = NetMethodsCache.TryGetRPC(typeof(RPCShapeRoot), baseMethod, out RPCData rpcByMethod);
            report.Check(Name, "base-class RPC found by id and by method", isFoundByID && isFoundByMethod && ReferenceEquals(rpcByID, rpcByMethod), "lookups disagree");

            report.Check(Name, "root and base-class RPCs are all found", NetMethodsCache.GetRPCs(typeof(RPCShapeRoot)).Count == 3,
                $"{NetMethodsCache.GetRPCs(typeof(RPCShapeRoot)).Count} RPCs found");

            bool isDefaultFound = NetMethodsCache.TryGetRPC(typeof(RPCShapeRoot), RPCShapeRoot.DEFAULT_FLAGS_CALL_ID, out RPCData defaultFlagsRPC);
            report.Check(Name, "an [RPC] with no flags is ImportantSortable", isDefaultFound && defaultFlagsRPC.Tier == DeliveryTier.ImportantSortable, "wrong default tier");

            bool isNoArgumentsFound = NetMethodsCache.TryGetRPC(typeof(RPCShapeRoot), RPCShapeRoot.NO_ARGUMENTS_CALL_ID, out RPCData noArgumentsRPC);
            report.Check(Name, "declared flags are kept (Sortable + Encrypted)", isNoArgumentsFound && noArgumentsRPC.Tier == DeliveryTier.Sortable &&
                (noArgumentsRPC.Metadata & PacketMetadata.Encrypted) != 0, "flags changed");
        }

        private void CheckValidation(SyncLabReport report)
        {
            report.Check(Name, "List<int> parameter throws", Throws<UnsupportedRPCSignatureException>(typeof(RPCListParameterShape)), "no exception");
            report.Check(Name, "struct parameter throws", Throws<UnsupportedRPCSignatureException>(typeof(RPCStructParameterShape)), "no exception");
            report.Check(Name, "enum parameter throws", Throws<UnsupportedRPCSignatureException>(typeof(RPCEnumParameterShape)), "no exception");
            report.Check(Name, "duplicate [RPC] id across base and derived throws", Throws<DuplicateRPCIDException>(typeof(RPCDuplicateShape)), "no exception");
            report.Check(Name, "RPC without NoInlining throws", Throws<RPCMethodInlinableException>(typeof(RPCInlinableShape)), "no exception");
        }

        private void CheckMessage(SyncLabReport report)
        {
            RPCCall sentCall = new RPCCall(ROOT_ID, RPCShapeBase.BASE_CALL_ID, CALL_ID, CALLER_CLIENT_ID, RPCCallKind.Mirror, everyTypeArguments, everyTypeArgumentTypes, PacketMetadata.Critical);
            NetRPC received = new NetRPC();
            bool isLoaded = received.TryLoadData(new NetRPC(sentCall).Serialize());

            report.Check(Name, "one RPC message carries all 14 fundamental types and a null string", isLoaded && HasSameArguments(received, everyTypeArguments, everyTypeArgumentTypes),
                "arguments changed on the way");

            report.Check(Name, "path [root, rpc], call id, caller and kind survive", isLoaded && received.Path.Length == NetRPC.PATH_LENGTH && received.RootID == ROOT_ID &&
                received.RPCID == RPCShapeBase.BASE_CALL_ID && received.CallID == CALL_ID && received.CallerClientID == CALLER_CLIENT_ID && received.Kind == RPCCallKind.Mirror,
                "call data changed on the way");

            RPCCall emptyCall = new RPCCall(ROOT_ID, RPCShapeRoot.NO_ARGUMENTS_CALL_ID, CALL_ID, CALLER_CLIENT_ID, RPCCallKind.Request, new object[0], Type.EmptyTypes, PacketMetadata.Sortable);
            NetRPC receivedEmpty = new NetRPC();
            bool isEmptyLoaded = receivedEmpty.TryLoadData(new NetRPC(emptyCall).Serialize());
            report.Check(Name, "a call without arguments is one message with an empty argument list", isEmptyLoaded && receivedEmpty.Arguments.Length == 0 &&
                receivedEmpty.Kind == RPCCallKind.Request, "empty call changed");

            byte[] payload = new NetRPC(sentCall).Serialize();
            NetworkPacket packet = new NetworkPacket(false, PacketType.RPC, PacketMetadata.Critical, PACKET_ID, CALLER_CLIENT_ID, payload);
            bool isPacketRead = NetworkPacket.TryDeserialize(packet.Serialize(true), true, out NetworkPacket readPacket);
            NetRPC fromPacket = new NetRPC();
            bool isPacketPayloadLoaded = isPacketRead && fromPacket.TryLoadData(readPacket.Payload);
            report.Check(Name, "an RPC packet survives serialization with checksums", isPacketPayloadLoaded && readPacket.PacketType == PacketType.RPC &&
                readPacket.ClientID == CALLER_CLIENT_ID && HasSameArguments(fromPacket, everyTypeArguments, everyTypeArgumentTypes), "packet changed");
        }

        private void CheckMalformedMessages(SyncLabReport report)
        {
            RPCCall call = new RPCCall(ROOT_ID, RPCShapeBase.BASE_CALL_ID, CALL_ID, CALLER_CLIENT_ID, RPCCallKind.Request, everyTypeArguments, everyTypeArgumentTypes, PacketMetadata.Critical);
            byte[] payload = new NetRPC(call).Serialize();
            int acceptedTruncationCount = 0;

            for (int length = 0; length < payload.Length; length++)
            {
                byte[] truncated = new byte[length];
                Buffer.BlockCopy(payload, 0, truncated, 0, length);

                if (new NetRPC().TryLoadData(truncated))
                    acceptedTruncationCount++;
            }

            report.Check(Name, "every truncation of an RPC payload is rejected without an exception", acceptedTruncationCount == 0, $"{acceptedTruncationCount} truncations accepted");

            byte[] unknownTag = WritePayload(NetRPC.PATH_LENGTH, (byte)RPCCallKind.Request, UNKNOWN_TYPE_TAG);
            report.Check(Name, "an unknown argument type tag is rejected", !new NetRPC().TryLoadData(unknownTag), "accepted");

            byte[] wrongPath = WritePayload(WRONG_PATH_LENGTH, (byte)RPCCallKind.Request, PacketType.ReplicateInt.Value);
            report.Check(Name, "a path that is not [root, rpc] is rejected", !new NetRPC().TryLoadData(wrongPath), "accepted");

            byte[] unknownKind = WritePayload(NetRPC.PATH_LENGTH, UNKNOWN_KIND, PacketType.ReplicateInt.Value);
            report.Check(Name, "an unknown call kind is rejected", !new NetRPC().TryLoadData(unknownKind), "accepted");

            byte[] leftOver = new byte[payload.Length + 1];
            Buffer.BlockCopy(payload, 0, leftOver, 0, payload.Length);
            report.Check(Name, "a payload with bytes left over is rejected", !new NetRPC().TryLoadData(leftOver), "accepted");
        }

        private void CheckArguments(SyncLabReport report)
        {
            RPCCall matching = CreateBaseCall(new object[] { ARGUMENT_NUMBER, ARGUMENT_TEXT }, new Type[] { typeof(int), typeof(string) });
            RPCCall nullText = CreateBaseCall(new object[] { ARGUMENT_NUMBER, null }, new Type[] { typeof(int), typeof(string) });
            RPCCall wrongType = CreateBaseCall(new object[] { ARGUMENT_TEXT, ARGUMENT_TEXT }, new Type[] { typeof(string), typeof(string) });
            RPCCall missingArgument = CreateBaseCall(new object[] { ARGUMENT_NUMBER }, new Type[] { typeof(int) });

            report.Check(Name, "arguments of the method's own types are accepted, a null string too", matching.HasArgumentsOf(baseCallParameterTypes) &&
                nullText.HasArgumentsOf(baseCallParameterTypes), "rejected");
            report.Check(Name, "an argument of the wrong type is rejected", !wrongType.HasArgumentsOf(baseCallParameterTypes), "accepted");
            report.Check(Name, "a missing argument is rejected", !missingArgument.HasArgumentsOf(baseCallParameterTypes), "accepted");
        }

        private void CheckHandler(SyncLabReport report)
        {
            RPCHandler handler = new RPCHandler();
            Peer peer = new Peer(CONNECTION_ID);
            ReplicationInbox.Clear();

            RPCCall genuineCall = CreateBaseCall(new object[] { ARGUMENT_NUMBER, ARGUMENT_TEXT }, baseCallParameterTypes);
            handler.Handle(peer, CreatePacket(genuineCall, CALLER_CLIENT_ID));
            bool isQueued = ReplicationInbox.TryDequeue(out InboxEntry entry) && entry.IsCall && entry.Call.CallerClientID == CALLER_CLIENT_ID &&
                entry.Call.RootID == ROOT_ID && entry.Call.Metadata == PacketMetadata.ImportantSortable && entry.Call.HasArgumentsOf(baseCallParameterTypes);
            report.Check(Name, "the handler queues a call whose caller is the packet's client", isQueued, "call not queued");

            handler.Handle(peer, CreatePacket(genuineCall, OTHER_CLIENT_ID));
            report.Check(Name, "the handler drops a call whose caller is not the packet's client", ReplicationInbox.Count == 0, $"{ReplicationInbox.Count} calls queued");

            NetworkPacket garbage = new NetworkPacket(false, PacketType.RPC, PacketMetadata.ImportantSortable, PACKET_ID, CALLER_CLIENT_ID, new byte[] { 1, 2, 3 });
            handler.Handle(peer, garbage);
            report.Check(Name, "the handler drops a malformed RPC without an exception", ReplicationInbox.Count == 0, $"{ReplicationInbox.Count} calls queued");
            ReplicationInbox.Clear();
        }

        private bool Throws<ExceptionType>(Type rootType) where ExceptionType : Exception
        {
            try
            {
                NetMethodsCache.GetRPCs(rootType);
            }
            catch (ExceptionType)
            {
                return true;
            }

            return false;
        }

        private static RPCCall CreateBaseCall(object[] arguments, Type[] argumentTypes)
        {
            return new RPCCall(ROOT_ID, RPCShapeBase.BASE_CALL_ID, CALL_ID, CALLER_CLIENT_ID, RPCCallKind.Request, arguments, argumentTypes, PacketMetadata.ImportantSortable);
        }

        private static NetworkPacket CreatePacket(RPCCall call, int headerClientID)
        {
            return new NetworkPacket(false, PacketType.RPC, call.Metadata, PACKET_ID, headerClientID, new NetRPC(call).Serialize());
        }

        private static bool HasSameArguments(NetRPC message, object[] arguments, Type[] argumentTypes)
        {
            if (message.Arguments.Length != arguments.Length)
                return false;

            for (int i = 0; i < arguments.Length; i++)
            {
                if (!Equals(message.Arguments[i], arguments[i]) || message.ArgumentTypes[i] != argumentTypes[i])
                    return false;
            }

            return true;
        }

        private static byte[] WritePayload(int pathLength, byte kind, int argumentTag)
        {
            using (MemoryStream stream = new MemoryStream())
            {
                using (BinaryWriter writer = new BinaryWriter(stream))
                {
                    writer.Write(pathLength);

                    for (int i = 0; i < pathLength; i++)
                    {
                        writer.Write(ROOT_ID);
                    }

                    writer.Write(CALL_ID);
                    writer.Write(CALLER_CLIENT_ID);
                    writer.Write(kind);
                    writer.Write(1);
                    writer.Write((byte)argumentTag);
                    writer.Write(ARGUMENT_NUMBER);
                }

                return stream.ToArray();
            }
        }
    }
}
