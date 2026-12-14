namespace NetBanana.Sync
{
    internal static class SyncPath
    {
        public const uint COUNT_SEGMENT = uint.MaxValue;
        public const uint NULL_SEGMENT = uint.MaxValue - 1;
        public const uint DIMENSION_SEGMENT = uint.MaxValue - 2;
        public const uint FIRST_RESERVED_SEGMENT = DIMENSION_SEGMENT;
    }
}
