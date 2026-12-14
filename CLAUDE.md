# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

The Image Campus "Final Multiplayer 2026": a two-player first-person shooter on NetBanana, Ian's networking framework. The plan, decisions and explanations live in `Docs/Final/` (`00-MasterPlan.md`, §17 has Ian's answers). Progress is logged in `PROGRESS.md`.

## Repository layout

| Folder | What | Build |
|---|---|---|
| `BaseDLL_Standalone/BaseDLL/` | netstandard2.1 library, the whole engine-free framework (`NetBanana.*`) plus the embedded ToolBox (`ianco99.ToolBox.*`) | `dotnet build -c Release` also runs `deploy-basedll.bat`, which copies `BaseDLL.dll` into `Multijugador-2026/Assets/Plugins/` |
| `BaseDLL_Standalone/SyncLab/` | net8.0 console test lab: in-process suites and multi-process network scenarios, prints PASS/FAIL | `dotnet run -- --mode unit` |
| `BaseDLL_Standalone/lib/Steamworks/` | official Steamworks.NET standalone build (Windows x64) | — |
| `Matchmaker/Matchmaker/` | net8.0 matchmaker: queues by (authority, transport), launches and closes servers from `Data/Blueprints/Servers.csv` | `dotnet run -- --port 12345 --transport udp` |
| `RelayServer/RelayServer.Core` + `.Udp` + `.Steam` | client-authority relay; one logic, two executables that only pick the transport | launched by the matchmaker with `ServerLaunchArguments` |
| `Multijugador-2026/` | Unity 6000.3.11f1 project: `Assets/Shooter/Architecture` (engine-free), `Assets/Shooter/View`, `Assets/Shooter/Editor` | menu `Shooter/...` |

`Final.sln` at the root holds every .NET project. Console apps use a `ProjectReference` to BaseDLL; each executable also references `Steamworks.NET` directly because the SDK leaves a referenced project's raw DLL references out of `deps.json`.

## Build & run

```powershell
dotnet build Final.sln                                   # everything except Unity
dotnet build BaseDLL_Standalone/BaseDLL -c Release       # rebuild + deploy BaseDLL.dll to Unity
cd BaseDLL_Standalone/SyncLab; dotnet run -- --mode unit # 96 in-process checks
.\playtest.ps1 -Authority Server                         # matchmaker + two windowed clients (add -Repack after a new build)
```

Network scenarios (two or three processes) are listed in `PROGRESS.md` under "SyncLab results". `SyncLab --mode gameplay` runs the real `ShooterGameplay` without Unity; its suites are in `Docs/Final/Explained/13-SyncLab.md`. Use it to reproduce game-rule, reconnect and spectator bugs before changing code. The matchmaker listens over TCP by default, so pass transports explicitly in tests. Unity: run `Shooter/Set Up Everything` once (project settings, Steam plugin import, prefabs in `Assets/Resources/Prefabs`, scenes `Menu` and `Arena`), then `Shooter/Build/All Three`: it publishes the matchmaker into `Multijugador-2026/Builds/Matchmaker` and both relays into its `Servers/` folder, builds the authoritative server into `Builds/Matchmaker/Servers/AuthoritativeServer` and the two clients into `Builds/`, so `Builds/Matchmaker/Matchmaker.exe` runs as is. It stops if publishing changed `Assets/Plugins/BaseDLL.dll`; build again after Unity imports it. Batch mode: `Unity.exe -batchmode -projectPath Multijugador-2026 -executeMethod Shooter.Editor.ProjectSetup.SetUpEverythingFromCommandLine`.

## Framework rules that must not be broken

- **Never add a `PacketType`.** The only messages are the architectural ones (handshake, ping/pong, voluntary and abrupt disconnect, `RPC`) and the 14 primitive `Replicate*` messages. Gameplay data moves only through `[Net]` fields and `[RPC]` methods; each `[RPC]` call is one `RPC` message (path `[rootID, rpcID]`, call id, caller, request/mirror, type-tagged arguments).
- `[Net(id, flags)]` ids and `[RPC(id, target, flags)]` ids are chosen by hand, unique per type hierarchy. RPCs are `void`, live on root models, need `[MethodImpl(MethodImplOptions.NoInlining)]`, and validate on the authority using `NetworkAuthority.InvokingClientID`.
- Roots: 0 registry, 1 session, 2 chat (static, fixed order), 1000+ spawned through `NetworkFactory`, 100000 + clientID matchmaker tickets.
- Controllers are authority-agnostic: simulate a root only when `NetworkAuthority.IsLocalAuthority(rootID)`.
- Per-connection state (delivery streams, keys) dies with the connection. A client changes servers by disposing its `NetworkService` and creating a new one (one per Unity scene).

## Conventions to follow

- Service access: `private X X => ServiceProvider.Instance.GetService<X>();` at the top of the class. Don't pass services as constructor args. `GetService` throws for a missing service; guard with `ContainsService` where services may already be cleared.
- Application code reacts to the network through events (`NetworkObjectSpawnedEvent`, `ChatMessagePublishedEvent`, `MatchStartedEvent`...) and through synced models, never through new handlers in `NetworkService`.
- Tunable values come from CSV tables (`BlueprintRegistry` reads every `*.csv` of a folder; the file name is the table name).

## Coding rules (strict)

- **No LINQ.** Do not add `using System.Linq;`. Do not use LINQ extension methods (`.ToList()`, `.Where()`, `.Select()`, `.FirstOrDefault()`, etc.) anywhere. Snapshot a collection for safe iteration with `new List<T>(collection)`; search with an explicit `foreach`.
- **No code comments.** Do not add `//` line comments, `/* */` blocks, or XML doc comments in new or edited code. Names must carry the meaning. Existing `TODO:` comments in legacy code may stay unless the surrounding code is being rewritten.
