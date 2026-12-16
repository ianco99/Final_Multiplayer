using System;

namespace NetBanana.Transport
{
    public sealed class MissingTransportException : Exception
    {
        public MissingTransportException(string message) : base(message)
        {
        }
    }
}
