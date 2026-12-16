using System;

namespace NetBanana.RPC
{
    public sealed class UnsupportedRPCSignatureException : Exception
    {
        public UnsupportedRPCSignatureException(string message) : base(message)
        {
        }
    }
}
