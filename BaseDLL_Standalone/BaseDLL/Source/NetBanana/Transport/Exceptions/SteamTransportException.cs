using System;

namespace NetBanana.Transport
{
    public sealed class SteamTransportException : Exception
    {
        public SteamTransportException(string message) : base(message)
        {
        }
    }
}
