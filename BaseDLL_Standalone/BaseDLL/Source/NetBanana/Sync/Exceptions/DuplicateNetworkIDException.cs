using System;

namespace NetBanana.Sync
{
    public sealed class DuplicateNetworkIDException : Exception
    {
        public DuplicateNetworkIDException(string message) : base(message)
        {
        }
    }
}
