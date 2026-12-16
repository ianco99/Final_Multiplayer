using System;

namespace NetBanana.Sync
{
    public sealed class MissingParameterlessConstructorException : Exception
    {
        public MissingParameterlessConstructorException(string message) : base(message)
        {
        }
    }
}
