using System;

namespace NetBanana.RPC
{
    public sealed class DuplicateRPCIDException : Exception
    {
        public DuplicateRPCIDException(string message) : base(message)
        {
        }
    }
}
