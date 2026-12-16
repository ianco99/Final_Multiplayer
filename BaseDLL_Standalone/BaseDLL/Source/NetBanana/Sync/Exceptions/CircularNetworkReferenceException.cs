using System;

namespace NetBanana.Sync
{
    public sealed class CircularNetworkReferenceException : Exception
    {
        public CircularNetworkReferenceException(string message) : base(message)
        {
        }
    }
}
