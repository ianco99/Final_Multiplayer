using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Services;
using NetBanana;
using NetBanana.Authority;
using NetBanana.Logs.Events;
using Shooter.Architecture.Data;
using Shooter.Architecture.Events;
using Shooter.Architecture.Gameplay;
using Shooter.Architecture.Models;

namespace SyncLab.Network
{
    public sealed class LabGameplayNode : IDisposable
    {
        private const int FRAME_MILLISECONDS = 10;
        private const float AIRBORNE_HEIGHT = 1f;

        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();
        private NetworkAuthorityRegistry NetworkAuthority => ServiceProvider.Instance.GetService<NetworkAuthorityRegistry>();
        private PlayerRoster PlayerRoster => ServiceProvider.Instance.GetService<PlayerRoster>();
        private GameTables GameTables => ServiceProvider.Instance.GetService<GameTables>();

        private readonly ShooterGameplay gameplay;
        private readonly Stopwatch stopwatch;
        private readonly string logPrefix;
        private readonly List<float> pistolShotTimes;
        private readonly List<float> rifleShotTimes;
        private readonly float powerUpX;
        private readonly float powerUpZ;
        private double lastTime;
        private float elapsedSeconds;
        private float targetX;
        private float targetZ;
        private bool hasTarget;
        private bool isAirborne;
        private bool areShotsHitting;

        public IReadOnlyList<float> PistolShotTimes => pistolShotTimes;
        public IReadOnlyList<float> RifleShotTimes => rifleShotTimes;
        public float ElapsedSeconds => elapsedSeconds;

        public LabGameplayNode(string logPrefix, string blueprintsFolder, float powerUpX, float powerUpZ)
        {
            this.logPrefix = logPrefix;
            this.powerUpX = powerUpX;
            this.powerUpZ = powerUpZ;
            stopwatch = new Stopwatch();
            pistolShotTimes = new List<float>();
            rifleShotTimes = new List<float>();
            gameplay = new ShooterGameplay(blueprintsFolder);

            EventBus.Subscribe<ConsoleLogEvent>(OnConsoleLog);
            EventBus.Subscribe<ConsoleWarningEvent>(OnConsoleWarning);
            EventBus.Subscribe<ConsoleErrorEvent>(OnConsoleError);

            gameplay.Init();
            EventBus.Subscribe<ShotFiredEvent>(OnShotFired);
            EventBus.SubscribeOnlyMainThread<PowerUpSpawnPointRequestedEvent>(OnPowerUpSpawnPointRequested);
            gameplay.LateInit();
            stopwatch.Start();
        }

        public void Connect(NetworkStartSettings startSettings, string mapID)
        {
            gameplay.StartClient(startSettings, mapID, string.Empty);
        }

        public void MoveTo(float targetX, float targetZ)
        {
            this.targetX = targetX;
            this.targetZ = targetZ;
            hasTarget = true;
        }

        public void SetAirborne(bool isAirborne)
        {
            this.isAirborne = isAirborne;
        }

        public void SetShotsHitting(bool areShotsHitting)
        {
            this.areShotsHitting = areShotsHitting;
        }

        public void ClearShots()
        {
            pistolShotTimes.Clear();
            rifleShotTimes.Clear();
        }

        public float Step()
        {
            Thread.Sleep(FRAME_MILLISECONDS);
            return StepWithoutWaiting();
        }

        public void Stall(int milliseconds)
        {
            Thread.Sleep(milliseconds);
            lastTime = stopwatch.Elapsed.TotalSeconds;
        }

        private float StepWithoutWaiting()
        {
            double currentTime = stopwatch.Elapsed.TotalSeconds;
            float deltaTime = (float)(currentTime - lastTime);
            lastTime = currentTime;
            elapsedSeconds += deltaTime;

            gameplay.PullNetwork();
            MoveLocalPlayer();
            gameplay.TickLogic(deltaTime);
            gameplay.PushNetwork(deltaTime);
            return deltaTime;
        }

        private void MoveLocalPlayer()
        {
            if (!PlayerRoster.TryGetLocalPlayer(out uint playerNetworkID, out PlayerModel player) || !player.IsInitialized)
                return;

            if (!NetworkAuthority.IsLocalAuthority(playerNetworkID))
                return;

            float positionX = hasTarget ? targetX : player.PositionX;
            float positionZ = hasTarget ? targetZ : player.PositionZ;
            float positionY = isAirborne ? AIRBORNE_HEIGHT : 0f;
            player.SetMotion(positionX, positionY, positionZ, player.Yaw, player.Pitch, !isAirborne);
        }

        private void OnShotFired(in ShotFiredEvent shotFiredEvent)
        {
            List<float> shotTimes = shotFiredEvent.weaponIndex == 0 ? pistolShotTimes : rifleShotTimes;
            shotTimes.Add(elapsedSeconds);

            if (!areShotsHitting)
                return;

            IReadOnlyList<uint> playerNetworkIDs = PlayerRoster.PlayerNetworkIDs;

            for (int i = 0; i < playerNetworkIDs.Count; i++)
            {
                if (playerNetworkIDs[i] == shotFiredEvent.shooterNetworkID)
                    continue;

                EventBus.Raise<ShotHitEvent>(shotFiredEvent.shooterNetworkID, playerNetworkIDs[i], GameTables.WeaponAt(shotFiredEvent.weaponIndex).damage);
                return;
            }
        }

        private void OnPowerUpSpawnPointRequested(in PowerUpSpawnPointRequestedEvent powerUpSpawnPointRequestedEvent)
        {
            if (!NetworkAuthority.IsLocalAuthority(powerUpSpawnPointRequestedEvent.powerUpNetworkID) ||
                !PlayerRoster.TryGetPowerUp(out uint powerUpNetworkID, out PowerUpModel powerUp))
                return;

            powerUp.Activate(powerUpX, 0f, powerUpZ);
        }

        private void OnConsoleLog(in ConsoleLogEvent consoleLogEvent)
        {
            Console.WriteLine($"{logPrefix} LOG  {consoleLogEvent.message}");
        }

        private void OnConsoleWarning(in ConsoleWarningEvent consoleWarningEvent)
        {
            Console.WriteLine($"{logPrefix} WARN {consoleWarningEvent.message}");
        }

        private void OnConsoleError(in ConsoleErrorEvent consoleErrorEvent)
        {
            Console.WriteLine($"{logPrefix} ERR  {consoleErrorEvent.message}");
        }

        public void Dispose()
        {
            EventBus.UnSubscribe<ShotFiredEvent>(OnShotFired);
            EventBus.UnsubscribeOnlyMainThread<PowerUpSpawnPointRequestedEvent>(OnPowerUpSpawnPointRequested);
            EventBus.UnSubscribe<ConsoleLogEvent>(OnConsoleLog);
            EventBus.UnSubscribe<ConsoleWarningEvent>(OnConsoleWarning);
            EventBus.UnSubscribe<ConsoleErrorEvent>(OnConsoleError);
            gameplay.Dispose();
        }
    }
}
