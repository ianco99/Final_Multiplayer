using System;

namespace NetBanana.Packets
{
    internal readonly struct PacketType : IEquatable<PacketType>
    {
        public const int FIRST_PRIMITIVE_VALUE = 201;
        public const int LAST_PRIMITIVE_VALUE = 214;

        public static readonly PacketType HandshakeClient = new PacketType(0);
        public static readonly PacketType HandshakeServer = new PacketType(1);
        public static readonly PacketType Ping = new PacketType(40);
        public static readonly PacketType Pong = new PacketType(41);
        public static readonly PacketType DisconnectNotify = new PacketType(50);
        public static readonly PacketType DisconnectTimeout = new PacketType(51);
        public static readonly PacketType RPC = new PacketType(60);

        public static readonly PacketType ReplicateSByte = new PacketType(201);
        public static readonly PacketType ReplicateByte = new PacketType(202);
        public static readonly PacketType ReplicateShort = new PacketType(203);
        public static readonly PacketType ReplicateUShort = new PacketType(204);
        public static readonly PacketType ReplicateInt = new PacketType(205);
        public static readonly PacketType ReplicateUInt = new PacketType(206);
        public static readonly PacketType ReplicateLong = new PacketType(207);
        public static readonly PacketType ReplicateULong = new PacketType(208);
        public static readonly PacketType ReplicateFloat = new PacketType(209);
        public static readonly PacketType ReplicateDouble = new PacketType(210);
        public static readonly PacketType ReplicateDecimal = new PacketType(211);
        public static readonly PacketType ReplicateBool = new PacketType(212);
        public static readonly PacketType ReplicateChar = new PacketType(213);
        public static readonly PacketType ReplicateString = new PacketType(214);

        private readonly int value;
        public int Value => value;
        public bool IsPrimitive => value >= FIRST_PRIMITIVE_VALUE && value <= LAST_PRIMITIVE_VALUE;
        public bool IsSyncMessage => IsPrimitive || value == RPC.value;

        public PacketType(int value)
        {
            this.value = value;
        }

        public bool Equals(PacketType other) => value == other.value;
        public override bool Equals(object obj) => obj is PacketType other && Equals(other);
        public override int GetHashCode() => value;
        public override string ToString() => value.ToString();

        public static bool operator ==(PacketType left, PacketType right) => left.value == right.value;
        public static bool operator !=(PacketType left, PacketType right) => left.value != right.value;
    }
}
