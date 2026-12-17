using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Services;
using NetBanana.Authority;
using NetBanana.Factory;
using NetBanana.Packets;
using NetBanana.RPC;
using NetBanana.Sync;
using Shooter.Architecture.Assets.Shooter.Architecture.Models;
using Shooter.Architecture.Events;

namespace Shooter.Architecture.Models
{
    [NetworkObject(NetworkTypeIDs.PLAYER)]
    public sealed class PlayerModel
    {
        public const int NO_KILLER = int.MinValue;

        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();
        private NetworkAuthorityRegistry NetworkAuthority => ServiceProvider.Instance.GetService<NetworkAuthorityRegistry>();
        private NetworkFactory NetworkFactory => ServiceProvider.Instance.GetService<NetworkFactory>();

        [Net(0, PacketMetadata.Sortable)] private float positionX;
        [Net(1, PacketMetadata.Sortable)] private float positionY;
        [Net(2, PacketMetadata.Sortable)] private float positionZ;
        [Net(3, PacketMetadata.Sortable)] private float yaw;
        [Net(4, PacketMetadata.Sortable)] private float pitch;
        [Net(5)] private bool isGrounded;
        [Net(6)] private int currentWeaponIndex;
        [Net(7)] private float speedMultiplier = 1f;
        [Net(8)] private float jumpMultiplier = 1f;
        [Net(9)] private int buffSecondsLeft;
        [Net(10, PacketMetadata.ImportantSortable)] private int health;
        [Net(11)] private WeaponState[] weapons = new WeaponState[0];
        [Net(12)] private string displayName = string.Empty;
        [Net(13)] private int spawnIndex;
        [Net(14)] private bool isInitialized;
        [Net(15)] private A sasa = new BClasser();
        [Net(20, PacketMetadata.Critical)] private bool isDead;
        [Net(21, PacketMetadata.Critical)] private int killerClientID = NO_KILLER;

        public float PositionX => positionX;
        public float PositionY => positionY;
        public float PositionZ => positionZ;
        public float Yaw => yaw;
        public float Pitch => pitch;
        public bool IsGrounded => isGrounded;
        public int CurrentWeaponIndex => currentWeaponIndex;
        public float SpeedMultiplier => speedMultiplier;
        public float JumpMultiplier => jumpMultiplier;
        public int BuffSecondsLeft => buffSecondsLeft;
        public int Health => health;
        public int WeaponCount => weapons.Length;
        public string DisplayName => displayName;
        public int SpawnIndex => spawnIndex;
        public bool IsInitialized => isInitialized;
        public bool IsDead => isDead;
        public int KillerClientID => killerClientID;

        public WeaponState WeaponAt(int weaponIndex) => weapons[weaponIndex];

        public void Initialize(string displayName, int health, WeaponState[] weapons, int spawnIndex, float positionX, float positionY, float positionZ, float yaw)
        {
            this.displayName = displayName;
            this.health = health;
            this.weapons = weapons;
            this.spawnIndex = spawnIndex;
            this.positionX = positionX;
            this.positionY = positionY;
            this.positionZ = positionZ;
            this.yaw = yaw;
            pitch = 0f;
            currentWeaponIndex = 0;
            speedMultiplier = 1f;
            jumpMultiplier = 1f;
            isDead = false;
            killerClientID = NO_KILLER;
            isInitialized = true;
        }

        public void SetMotion(float positionX, float positionY, float positionZ, float yaw, float pitch, bool isGrounded)
        {
            this.positionX = positionX;
            this.positionY = positionY;
            this.positionZ = positionZ;
            this.yaw = yaw;
            this.pitch = pitch;
            this.isGrounded = isGrounded;
        }

        public void SetCurrentWeapon(int weaponIndex)
        {
            currentWeaponIndex = weaponIndex;
        }

        public void SetAmmo(int weaponIndex, int ammo)
        {
            weapons[weaponIndex].ammo = ammo;
        }

        public void SetBuff(float speedMultiplier, float jumpMultiplier, int buffSecondsLeft)
        {
            this.speedMultiplier = speedMultiplier;
            this.jumpMultiplier = jumpMultiplier;
            this.buffSecondsLeft = buffSecondsLeft;
        }

        public void SetHealth(int health)
        {
            this.health = health;
        }

        public void Kill(int killerClientID)
        {
            health = 0;
            isDead = true;
            this.killerClientID = killerClientID;
        }

        [RPC(0, RPCTarget.Authority, PacketMetadata.Critical)]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ReceiveDamage(int amount, int attackerClientID)
        {
            sasa = new AClasser();
            if (NetworkFactory.TryGetNetworkID(this, out uint networkID))
                EventBus.Raise<DamageRequestedEvent>(networkID, amount, attackerClientID, NetworkAuthority.InvokingClientID);
        }

        [RPC(1, RPCTarget.Authority, PacketMetadata.ImportantSortable)]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ApplySpeedBuff()
        {
            if (NetworkFactory.TryGetNetworkID(this, out uint networkID))
                EventBus.Raise<SpeedBuffRequestedEvent>(networkID, NetworkAuthority.InvokingClientID);
        }

        [RPC(2, RPCTarget.Everyone, PacketMetadata.Important)]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void AnnounceRejection(int rejectionCode)
        {
            if (NetworkFactory.TryGetNetworkID(this, out uint networkID))
                EventBus.Raise<ActionRejectedEvent>(networkID, rejectionCode);
        }

        [RPC(3, RPCTarget.Everyone, PacketMetadata.Simple)]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void PlayShotEffects(int weaponIndex, float hitDistance)
        {
            if (NetworkFactory.TryGetNetworkID(this, out uint networkID))
                EventBus.Raise<ShotEffectsPlayedEvent>(networkID, weaponIndex, hitDistance);
        }
    }
}
