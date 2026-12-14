using System.Collections.Generic;
using System.Runtime.CompilerServices;
using NetBanana.Packets;
using NetBanana.Sync;

namespace SyncLab.Models
{
    public enum RPCShapeKind
    {
        First = 0,
        Second = 1,
    }

    public struct RPCShapeStruct
    {
        public int number;
    }

    public class RPCShapeBase
    {
        public const uint BASE_CALL_ID = 0;

        [RPC(BASE_CALL_ID, RPCTarget.Everyone, PacketMetadata.Critical)]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void BaseCall(int number, string text)
        {
        }
    }

    public sealed class RPCShapeRoot : RPCShapeBase
    {
        public const uint DEFAULT_FLAGS_CALL_ID = 1;
        public const uint NO_ARGUMENTS_CALL_ID = 2;

        [RPC(DEFAULT_FLAGS_CALL_ID, RPCTarget.Authority)]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void DefaultFlagsCall(float value, bool isActive, decimal amount)
        {
        }

        [RPC(NO_ARGUMENTS_CALL_ID, RPCTarget.Authority, PacketMetadata.Sortable | PacketMetadata.Encrypted)]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void NoArgumentsCall()
        {
        }
    }

    public sealed class RPCListParameterShape
    {
        [RPC(0, RPCTarget.Authority)]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Call(List<int> values)
        {
        }
    }

    public sealed class RPCStructParameterShape
    {
        [RPC(0, RPCTarget.Authority)]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Call(RPCShapeStruct value)
        {
        }
    }

    public sealed class RPCEnumParameterShape
    {
        [RPC(0, RPCTarget.Authority)]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void Call(RPCShapeKind kind)
        {
        }
    }

    public sealed class RPCDuplicateShape : RPCShapeBase
    {
        [RPC(BASE_CALL_ID, RPCTarget.Authority)]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void SameIDCall()
        {
        }
    }

    public sealed class RPCInlinableShape
    {
        [RPC(0, RPCTarget.Authority)]
        public void Call()
        {
        }
    }
}
