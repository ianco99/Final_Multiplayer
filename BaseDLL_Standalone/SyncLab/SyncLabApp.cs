using System;
using System.Collections.Generic;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Services;
using NetBanana.Messages.FundamentalTypes;
using NetBanana.Sync;
using SyncLab.Network;
using SyncLab.Suites;

namespace SyncLab
{
    public sealed class SyncLabApp : IDisposable
    {
        private const string UNIT_MODE = "unit";
        private const string ALL_SUITES = "all";
        private const string SERVER_MODE = "server";
        private const string CLIENT_MODE = "client";
        private const string REPLAY_MODE = "replay";
        private const string BOT_MODE = "bot";
        private const string GAMEPLAY_MODE = "gameplay";

        private readonly SyncLabArguments arguments;
        private readonly SyncLabReport report;

        public SyncLabApp(SyncLabArguments arguments)
        {
            this.arguments = arguments;
            report = new SyncLabReport();
        }

        public int Run()
        {
            if (arguments.Mode == UNIT_MODE)
                RunUnitSuites();
            else if (arguments.Mode == SERVER_MODE)
                new LabServerHost(arguments).Run();
            else if (arguments.Mode == CLIENT_MODE)
                new LabClientRunner(arguments, report).Run();
            else if (arguments.Mode == REPLAY_MODE)
                new LabReplayRunner(arguments, report).Run();
            else if (arguments.Mode == BOT_MODE)
                new LabShooterBot(arguments, report).Run();
            else if (arguments.Mode == GAMEPLAY_MODE)
                new LabGameplayRunner(arguments, report).Run();
            else
                Console.WriteLine($"Unknown mode {arguments.Mode}");

            report.PrintSummary();
            return report.FailedCount == 0 ? 0 : 1;
        }

        public void Dispose()
        {
        }

        private void RunUnitSuites()
        {
            ServiceProvider.Instance.AddService<EventBus>(new EventBus());
            ServiceProvider.Instance.AddService<NetFieldsCache>(new NetFieldsCache());
            ServiceProvider.Instance.AddService<NetMethodsCache>(new NetMethodsCache());
            ServiceProvider.Instance.AddService<PrimitiveMessageRegistry>(new PrimitiveMessageRegistry());
            ServiceProvider.Instance.AddService<ReplicationInbox>(new ReplicationInbox());

            List<ISyncLabSuite> suites = new List<ISyncLabSuite>
            {
                new PacketFormatSuite(),
                new DeliverySuite(arguments.Seed),
                new EncryptionSuite(arguments.Seed),
                new ShapesSuite(arguments.Seed),
                new RPCSuite(),
                new StorageSuite(),
            };

            for (int i = 0; i < suites.Count; i++)
            {
                if (arguments.Suite != ALL_SUITES && arguments.Suite != suites[i].Name)
                    continue;

                suites[i].Run(report);
            }
        }
    }
}
