using System;

namespace NetBanana.RPC
{
    public sealed class RPCMethodInlinableException : Exception
    {
        public RPCMethodInlinableException(string message) : base(message)
        {
        }
    }
}
