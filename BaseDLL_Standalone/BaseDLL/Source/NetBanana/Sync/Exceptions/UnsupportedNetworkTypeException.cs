using System;

namespace NetBanana.Sync
{
    public sealed class UnsupportedNetworkTypeException : Exception
    {
        public UnsupportedNetworkTypeException(string message) : base(message)
        {
        }
    }
}
