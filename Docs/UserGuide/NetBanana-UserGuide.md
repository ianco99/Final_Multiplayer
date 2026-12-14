# NetBanana — User Guide

NetBanana is a networking framework for two-player games, written in C# without engine dependencies, plus **NetBanana Arena**, a first-person shooter built on it with Unity. This guide explains how to run the applications and how to use the framework in a game.

## 1. What ships

| Application | File | Role |
|---|---|---|
| Base library | `BaseDLL.dll` (+ `0Harmony.dll`, `LiteDB.dll`, `Steamworks.NET.dll`, `steam_api64.dll`) | the whole framework |
| Matchmaker | `Matchmaker.exe` | pairs players, opens and closes game servers |
| Authoritative server (UDP and Steam) | `AuthoritativeServer.exe` | Unity dedicated server; simulates the match |
| Non-authoritative server UDP | `RelayServer.Udp.exe` | relay for client-authority matches |
| Non-authoritative server Steam | `RelayServer.Steam.exe` | same relay over Steam networking |
| Client, server authority | `ClientServerAuthoritative/NetBananaArena.exe` | plays matches simulated by the server |
| Client, client authority | `ClientClientAuthoritative/NetBananaArena.exe` | each client simulates its own player |

Both clients can play over UDP or Steam; the transport is chosen in the menu and confirmed by the matchmaker.

## 2. Playing a LAN match

**On the matchmaker PC**

1. Unzip the matchmaker. Its `Servers/` folder holds the four servers; `Data/` holds the tables and moderation files.
2. Run `Matchmaker.exe`. It listens on **TCP port 12345** by default. To use UDP instead, start it with `--transport udp` and set `Matchmaker Transport` to `Udp` in each client's `Client.csv` (under `NetBananaArena_Data/StreamingAssets/Blueprints`). Both sides must use the same transport. Allow it through the Windows firewall the first time. Allow each server too, the first time it starts.
3. Note the PC's IPv4 address (`ipconfig`).

**On each player PC**

1. Run the client of the authority you want to play.
2. Enter a player name and the matchmaker address. Click **Game transport** to choose UDP or Steam (Steam needs the Steam client running and logged in).
3. Click **Play**. When a second player with the same authority and transport queues, the matchmaker starts a server and both clients load the arena.

**Other menu actions**

- **Spectate** lists the running matches of your client's authority; click one to watch it with a free camera (right mouse to look, WASD to fly, Q/E down/up). Spectators can chat.
- **Reconnect** returns you to a paused match after a crash or lost connection. Use the same player name. You have 120 s by default (`Reconnect Window`).
- **Watch** plays a replay file (`.nbreplay`); paste its full path in the field.
- **Replays** lists the replays the servers stored in the matchmaker's database; click one to download it to `Downloads\NetBanana` (its path is filled in for **Watch**).
- **Chat files**: type a file path under the chat and press **Send file**. A png or jpg is shown in the chat as soon as it arrives. Every received file is listed above the chat with **Save**; images also have **View** (to show an earlier one again) and mp3 files have **Play**.

## 3. Controls and rules

| Action | Key |
|---|---|
| Move / look | W A S D / mouse |
| Jump | Space |
| Fire | Left mouse button |
| Reload | R — **only while in the air** |
| Pistol / rifle | 1 / 2 — **only while on the ground** |
| Chat | Enter (or T), type, Enter to send |
| Release the mouse | Esc |

Each player has 300 HP, moves at 15 m/s and jumps at 5 m/s. The pistol holds 12 rounds, fires every 0.4 s and deals 20 damage; the rifle holds 2 rounds, fires every 1.5 s and deals 70. A banana power-up appears at a random reachable spot; it gives +50 % movement and jump speed for 10 s and comes back 30–45 s after being taken. Low covers can be jumped; tall covers only with the power-up. **The first kill wins.**

Writing a banned word in the chat disconnects you, tells you why, and bans your name permanently. If a player's connection is lost for more than 5 s, the match pauses and they have 120 s to come back; if they do not, the other player wins. With `Reconnect Window` set to 0, the other player wins after those 5 s. Quitting on purpose always gives the other player the win. At the end screen, **Download replay** saves your recording to `Downloads\NetBanana`.

## 4. Configuring the matchmaker

`Data/Blueprints/Servers.csv` — one row per (authority, transport):

| Column | Meaning |
|---|---|
| Authority | `ServerAuthoritative` or `ClientAuthoritative` |
| Transport | `Udp` or `Steam` |
| Executable | path to the server, relative to `Matchmaker.exe` |
| Extra Arguments | added before the launch arguments (for example `-logFile -` for Unity) |
| Show Window | `true` opens each server in its own console; `false` writes its output to `Data/Logs` |

`Data/Blueprints/Matchmaker.csv`: `Server Port Start` / `Server Port Count` (range for servers, two ports each), `Max Match Seconds`, `Player Wait Timeout`, `Reconnect Window` (default 120 = pause and wait; 0 = the remaining player wins), `Match End Grace`, `Map`, `Use Database`, `Transport` (default `Tcp`; the `--transport` flag overrides it). Restart the matchmaker after a change.

`Network.csv` holds the network limits: ping interval, the client's 3 s and the server's 5 s timeouts, sync rate, how long a client waits for a game server (30 s) or the matchmaker (5 s), resend timing, and chat file sizes. The matchmaker and relays read `Data/Blueprints/Network.csv`. The Unity server and clients read the copy in their own `StreamingAssets/Blueprints` folder, so change both.

With `Use Database` = `true` the matchmaker creates `Data/NetBanana.db` (LiteDB, one file, no server process), fills its banned terms from `Data/BannedTerms.txt` the first time, keeps bans there, and passes `--database` to every server: servers read the banned terms from it, write bans to it and store their replay in it at the end of each match. With `false`, the text files are used instead: `Data/BannedTerms.txt` (one term per line) and `Data/BannedUsers.txt`. Servers always also save their replay in `Data/Replays`.

Console commands: `list` (running matches with port and process id), `close <match id>`, `quit` (closes every server it started).

**Launch arguments** the matchmaker passes to every server (also usable by hand):

```
--port 15600 --transport udp|steam --authority server|client --match 1
--player-names "Ana,Ben" --map Arena --data <Data folder>
--reconnect-window 120 --match-end-grace 15 --player-wait-timeout 90 [--database <Data>/NetBanana.db]
```

## 5. Using NetBanana in a game

### 5.1 Lifecycle

```csharp
ServiceProvider.Instance.AddService<EventBus>(new EventBus());
ServiceProvider.Instance.AddService<TaskerScheduler>(new TaskerScheduler());
ServiceProvider.Instance.AddService<NetworkService>(new NetworkService(new NetworkSettings()));
NetworkService.Init();
NetworkFactory.RegisterAssembly(typeof(MyModel).Assembly);
NetworkService.LateInit();
NetworkService.StartClient(NetworkStartSettings.ForGameServer(TransportKind.Udp, "192.168.0.10", 15600, "Ana",
    NetworkAuthorityMode.ServerAuthoritative, HandshakePurpose.Play, 0));
```

To load the network limits from a `Network.csv` table, register `BlueprintFieldsCache`, `BlueprintRegistry` and `BlueprintBinder` (namespace `ianco99.ToolBox.Blueprints`) and call `NetworkService.Settings.LoadFromTable()` before `NetworkService.Init()`. Without that call, the default values are used.

Every frame, in this order: `NetworkService.PullNetwork()` → your logic → `EventBus.Tick(deltaTime)` → `NetworkService.PushNetwork(deltaTime)`.

### 5.2 Synced state: `[Net]`

```csharp
[NetworkObject(10)]
public sealed class PlayerModel
{
    [Net(0, PacketMetadata.Sortable)] private float positionX;
    [Net(10, PacketMetadata.ImportantSortable)] private int health;
    [Net(11)] private WeaponState[] weapons = new WeaponState[0];
    [Net(20, PacketMetadata.Critical)] private bool isDead;
}
```

- Ids are chosen by hand and must be unique in the type and its base classes. Any visibility works, base-class fields included.
- Supported: the 14 primitives (`sbyte` … `decimal`, `bool`, `char`, `string`), enums, classes with a parameterless constructor, structs, arrays of any rank, jagged arrays, `List<>`, `Queue<>`, `Stack<>`, `Dictionary<,>`, and any nesting of these.
- Not supported (startup error): `HashSet<>`, `object`, interfaces, abstract types, types that can contain themselves.
- Just change the field; NetBanana finds the change by comparing hashes and sends it.

**Delivery flags** (combine with `|`; a field inherits its parents' flags, the strongest wins):

| Flag | Meaning |
|---|---|
| `Simple` | sent once, may be lost (and refreshed periodically) |
| `Sortable` | sent once, an older value never overwrites a newer one |
| `Important` | resent until acknowledged |
| `ImportantSortable` | resent until acknowledged, applied in order |
| `Critical` | like ImportantSortable, sent immediately, kept forever |
| `Encrypted` | the payload is encrypted with the connection's key |

### 5.3 Remote calls: `[RPC]`

```csharp
[RPC(0, RPCTarget.Authority, PacketMetadata.Critical)]
[MethodImpl(MethodImplOptions.NoInlining)]
public void ReceiveDamage(int amount, int attackerClientID) { ... }
```

- `RPCTarget.Authority`: a request; it runs only on the object's authority. Call it from anywhere.
- `RPCTarget.Everyone`: runs on the authority and on every other peer.
- `void` methods of the network object's class (or its base classes) only; `NoInlining` is required.
- Parameters must be primitives (`sbyte` … `decimal`, `bool`, `char`, `string`); pass ids instead of objects; no `ref`/`out`.
- The delivery flags of 5.2 apply to the whole call; an RPC without flags is `ImportantSortable`.
- Inside the body, `NetworkAuthority.InvokingClientID` tells who called.

### 5.4 Spawning and authority

- The registry authority calls `NetworkFactory.Spawn(typeID, ownerClientID)`; a client-authority client calls `NetworkFactory.RequestSpawn(typeID)`.
- Listen to `NetworkObjectSpawnedEvent` / `NetworkObjectDespawnedEvent` to create and destroy views.
- Ask `NetworkAuthority.IsLocalAuthority(networkID)` before simulating an object; the same code then works in both authority modes. Mark input models with `[OwnerAuthority]` so their owner writes them even in server-authority matches.

### 5.5 Useful events

`HandshakeAcceptedEvent`, `HandshakeRejectedEvent`, `ConnectionLostEvent`, `DisconnectedByServerEvent`, `PeerAdmittedEvent`, `PeerDisconnectedEvent`, `MatchStartedEvent`, `MatchEndedEvent`, `MatchFinishedEvent`, `ChatMessagePublishedEvent`, `ReplayFinishedEvent`.

## 6. Transports

| Transport | Notes |
|---|---|
| UDP | default; two checksums (CRC-32 and rotate-xor) on every packet |
| TCP | matchmaker only, and its default; no checksums (TCP already guarantees integrity) |
| Steam | Steamworks.NET; servers run as anonymous Steam game servers (no Steam client needed); clients need Steam running and logged in; `steam_appid.txt` (480) must be next to the executable |

## 7. Testing with SyncLab

`SyncLab.exe --mode unit` runs the in-process checks (packet format, delivery under loss, every sync shape). Two- and three-process scenarios (`--mode server`, `--mode client --suite ...`, `--mode bot`) check handshake, timeouts, RPCs, relay, chat bans, replay, matchmaking, spectating and reconnecting against the real servers. `--mode gameplay` runs the game's own engine-free rules without Unity.

From the source code, `playtest.ps1 -Authority Server` (or `Client`) starts a matchmaker and two game windows on one PC, packaging the builds the first time. Run it with `-Repack` after a new build.

## 8. Troubleshooting

| Problem | Fix |
|---|---|
| "Starting server..." then lost connection | allow the server executable in the Windows firewall; check the port range is free |
| Steam option fails at once | start the Steam client and log in; keep `steam_appid.txt` next to the game |
| Rejected: NameTaken | that name is already queued or playing |
| Rejected: Banned | bans are permanent and stored by player name in `Data/NetBanana.db`, or in `Data/BannedUsers.txt` when `Use Database` is `false` |
| "Could not reach the matchmaker at ..." | check that the matchmaker is running, the address and port, the firewall, and that both sides use the same transport (shown at the end of the message) |
| Never paired | the other player chose a different authority or transport |
| Windows blocks a downloaded zip | right-click → Properties → Unblock before extracting |
