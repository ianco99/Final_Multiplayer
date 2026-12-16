using System;

namespace NetBanana.Transport
{
    public sealed class DuplicateTransportException : Exception
    {
        public DuplicateTransportException(string message) : base(message)
        {
        }
    }
}
