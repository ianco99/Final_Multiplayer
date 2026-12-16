# Final Multiplayer 2026 — Master Plan (FPS on NetBanana)

> Built overnight 2026-11-26/27 from: the final PDF, both parcial PDFs, `Apuntes0806.txt` (class notes), a full read of the BaseDLL/Matchmaker/relay source, a full audit of the Unity project, a survey of KuznickiToolbox, ArqDeSoftwareVJ, IA-2026, Parcial1/2-IA and Moviles TP1/TP2, and an independent design review whose corrections are merged below (it found, among others, that today's checksum accepts 63 % of single-bit corruptions and that per-type ordering cannot keep a synced graph consistent).

**How to read this (≈ 25 min):** §0 decisions → §1 requirement matrix → §8 schedule → §14 open questions. Reference: §2 audit (bugs with file:line), §3–4 framework design, §5 game, §6 optionals, §7 API contract, §9 guidelines, §10 tests/acceptance, §11 risks, §12 repo/release/demo, §13 defence Q&A, §15 docs, §16 external references.

**First hour on Day 1 (Fri 27/11):**
1. Answer §14 (defaults are marked; silence = default). Item 12 (AI attribution / course policy) matters before the first push.
2. Create the private repo and push the local `final` branch to it (§12.1, corrected).
3. Start S0: Claude does the cleanup branch and the Steam spike while you log Steam in on both PCs.

---

## 0. Context

**What:** Image Campus "Final Multiplayer 2026" (`Final Multiplayer 2026 (1).pdf`): LAN demo plus in-person code defence. A two-player first-person shooter on Ian's networking framework (NetBanana / BaseDLL), with a matchmaker, four servers (authoritative/relay × UDP/Steam) and two client builds.

**Why this plan exists:** 3 weeks (2026-11-27 → 2026-12-17) at 4–6 h/day. The framework exists from Parcial 1 and 2 (turn-based 4X game, tags `P1`, `P2`) but breaks the final's rules. Above all the final allows **no new message types**: only the architectural messages (Handshake, Ping, voluntary disconnect, abrupt disconnect) and the 14 primitive-type messages. Matchmaking answers, spawns, chat, inputs, RPCs, game start, winner and file transfer must all travel as primitive messages through the reflection sync graph or through RPCs encoded as primitive messages (class notes: "vamos a tener mensajes solo para los tipos fundamentales … en el header … la dirección dentro del grafo"). **Update 2026-12-11:** after checking with the teacher, an RPC is an architectural message: one `RPC` packet per call carrying the path, the caller and the arguments (`Explained/03-RPC.md`).

**Decisions taken with Ian (2026-11-26):**

| Topic | Decision |
|---|---|
| Optionals | All four groups, priority: 1) TCP matchmaker + English PDF docs, 2) Reconnect 120 s + spectator, 3) Chat file transfer, 4) Database |
| Physics | Unity physics (CharacterController + Physics.Raycast) in Unity-side controllers writing into engine-free models |
| Work split | Ian writes the netcode/sync core; Claude writes game, UI, tooling, builds, console apps, docs **and the mechanical parts of the core** (§8); Ian reviews everything he must defend |
| Time / Steam | 4–6 h/day; two PCs and two Steam accounts |

**PDF rules that shape everything:** techniques from class; no third-party libraries except where a point needs one (Harmony → RPC point, Steamworks.NET → Steam point, a DB engine → DB point); code quality graded; builds of every app as GitHub **Releases**; a **new private repo** only Ian can access, "de su autoría", not the parciales repo (`ianco99/Multiplayer-2026` has tags `P1`/`P2`, so it is the parciales repo).

---

## 1. Requirement matrix

**State** of current code: ✅ works · 🟡 partial/buggy · ❌ missing or broken · 🔁 exists but must be rebuilt for "primitives only". **Owner**: I = Ian writes, C = Claude writes and Ian reviews, I/C = Ian sets the rules and owns the core class, Claude writes the mechanical parts. **Size** (total effort): S ≤ 2 h · M 2–5 h · L 5–10 h · XL > 10 h. The hour budget lives in §8.

### 1.1 Deliverable apps

| # | Deliverable (PDF name) | State | Approach | Owner | Size |
|---|---|---|---|---|---|
| A1 | Librería base: one engine-free DLL | 🟡 | `BaseDLL` (netstandard2.1) holds **everything** base, including `SteamTransport` (PDF says "una dll … todas las funcionalidades base"); remove MathNet, `System.Numerics` spawn code, illegal messages | I/C | — |
| A2 | Matchmaker (console, opens **and closes** servers) | 🟡 | Rewrite around queues keyed by (authority, transport), process launch/kill, reconnect and spectator tables, bans | C | L |
| A3 | Servidor autoritativo UDP (Unity dedicated server) | 🟡 | `Windows Server` build profile, transport from launch args | C | M |
| A4 | Servidor no autoritativo UDP (console) | 🟡 | `RelayServer.Core` + `RelayServer.Udp` exe | C | M |
| A5 | Servidor autoritativo Steam (Unity + Steamworks.NET) | ❌ | Same server build, `SteamTransport` in GameServer mode | C | M |
| A6 | Servidor no autoritativo Steam (console + Steamworks.NET) | ❌ | `RelayServer.Steam` exe | C | S |
| A7 | Cliente autoritativo (client-authority build) | 🟡 | `Windows Client` profile + authority config | C | S |
| A8 | Cliente no autoritativo (server-authority build) | 🟡 | Same project, second config | C | S |

### 1.2 Mandatory game features

| # | Feature | State | Approach | Owner | Size |
|---|---|---|---|---|---|
| G1 | Two capsule players, first-person cameras | ❌ | `PlayerModel` + `PlayerView` prefab (capsule, CharacterController, camera for the local player) | C | M |
| G2 | 300 HP, move 15, jump 5 | ❌ | Table `Player` | C | S |
| G3 | Pistol 12 / 0.4 s / 20; rifle 2 / 1.5 s / 70 | ❌ | Table `Weapons`; `WeaponControllerArchitecture`; Unity hitscan | C | M |
| G4 | Closed map with covers | ❌ | Arena built at runtime from table `Arena Blocks`; runtime NavMesh | C | M |
| G5 | Power-up at a random **reachable** position at start | ❌ | NavMesh sampling + complete path from a spawn; NavMesh agent sized like the CharacterController | C | M |
| G6 | Respawn after random 30–45 s | ❌ | `PowerUpControllerArchitecture`, seeded RNG | C | S |
| G7 | +50 % move and jump speed for 10 s | ❌ | Multipliers in `PlayerModel`, table `PowerUps` | C | S |
| G8 | Switch weapon only on the ground | ❌ | Rule in `WeaponControllerArchitecture` | C | S |
| G9 | Reload only while jumping | ❌ | Same controller | C | S |
| G10 | First kill wins | ❌ | `MatchControllerArchitecture` → `NetworkSession.DeclareWinner` | C | S |
| G11 | Functional chat window | 🔁 | `NetworkChat` root, `Submit` → `Publish` RPCs, `ChatView` created by the factory | I/C | M |

### 1.3 Mandatory framework features

| # | Feature | State | Approach | Owner | Size |
|---|---|---|---|---|---|
| F1 | Architectural messages: Ping, voluntary disconnect, abrupt disconnect, Handshake | 🟡 | Keep `HandshakeClient/Server`, `Ping/Pong`, `DisconnectNotify`, `DisconnectTimeout`; new payloads and semantics (§4.1, §4.9) | I/C | M |
| F2 | Important / Sortable / Discardable / Encrypted / Critical | 🟡 | `DeliveryChannel` per connection: unreliable, reliable, ordered sequences; retry until ack or close (§4.4) | I | L |
| F3 | Private handshake to the matchmaker carries UDP-or-Steam | ❌ | Handshake v2 payload (name, authority, transport, purpose) | I/C | S |
| F4 | Matchmaker never mixes authorities or protocols | 🟡 | Queue key `(NetworkAuthorityMode, TransportKind)` | C | S |
| F5 | Checksum integrity | ❌ | Today's checksum accepts 63 % of single-bit flips (§2.14). Replace with two position-sensitive bitwise checksums (bitwise CRC-32 + rotate-xor) | I/C | S |
| F6 | Client drops after > 3 s without server ping | 🟡 | `PingMonitor`; only Ping/Pong reset timers | C | S |
| F7 | Server drops player after > 5 s, remaining player wins | 🟡 | `PingMonitor` → `SessionController` | I/C | S |
| F8 | Messages for the 14 primitive types | ✅🟡 | `NetReplicate*`; fix string length/null, `int[]` paths with reserved segments | C | S |
| F9 | MVC | 🟡 | Engine-free models; Unity views; `…ControllerArchitecture` + Unity `…ControllerView` | C | — |
| F10 | Network factory creates model **and** view of every synced object | 🔁 | `NetworkFactory` + registry root + `NetworkViewFactory` (also for chat/session views) | I | L |
| F11 | `[Net]` on primitives, classes, structs, collections; N-dim arrays, List, Queue, Stack, Dictionary, nesting; all visibilities and base classes | 🟡 | Sync graph v2 (§4.5) | I | XL |
| F12 | `[RPC]` via Harmony on void methods; any syncable params; no ref/out | 🔁 | RPC v2: Harmony prefix, one `RPC` message per call (§4.6) | I | L |
| F13 | Delivery flags on both attributes | 🟡 | OR along the path, priority table, structural promotion (§4.4) | I | S |
| F14 | Reflection only holds the graph root nodes | 🟡 | Roots with explicit ids; no stored shadows or instance caches below roots (§4.5) | I | — |
| F15 | Hash compare against a registry | ✅ | Per-leaf hash in `Node` | I | — |
| F16 | Steamworks.NET; client picks Steam or own transport at the matchmaker | ❌ | `ITransport` strategy: `UdpTransport`, `SteamTransport`, `TcpTransport` | I (interface) / C | L |
| F17 | Same client build for both transports | ❌ | Transport created at runtime from the matchmaker's answer | C | — |
| F18 | Replay of all messages in send order, loadable from a client | ❌ | `ReplayRecorder` on clients and servers + `ReplayPlayer` (§4.11) | I/C | L |
| F19 | Banned terms file loaded by the server; offender disconnected, notified, banned forever | ❌ | `BannedTermsFilter`, `BanRegistry`, matchmaker check (§4.10) | C | M |

### 1.4 Optionals (week 3, Ian's order)

| # | Feature | Approach | Owner | Size |
|---|---|---|---|---|
| O1 | TCP client↔matchmaker, no checksum | `TcpTransport` with `RequiresIntegrityCheck => false` | C | M |
| O2 | English end-user PDF **committed to the repo** | Markdown → HTML → headless-Chrome PDF, English screenshots | C | M |
| O3 | Reconnect within 120 s via the matchmaker, full resync, pause, notice | Session reconnect window + "authority suspended while restoring" (§6) | I/C | L |
| O4 | Spectator | Running-match list by authority; full-state request; chat only (§6) | C | M |
| O5 | Files in chat: png/jpg shown, mp3 playable, any file downloadable, ≤ 128-byte chunks Important+Sortable | `SubmitFile`/`SubmitFileChunk` → `PublishFile`/`PublishFileChunk` (§6) | C | L |
| O6 | Replays and banned terms in a DB; replays browsable from any client; servers read terms from the DB | LiteDB, direct short-lived connections (§6) | C | M |

---

## 2. Current framework audit (what must be fixed)

Paths are relative to `BaseDLL_Standalone/BaseDLL/Source/NetBanana/` unless stated.

### 2.1 Illegal message types
`Packets/NetworkPacket.cs:21-81` defines 41 values (incl. the `CorruptedMessage` sentinel and the `ReplicateField`/`ReplicateEnd` range markers).

| Keep | Remove |
|---|---|
| `HandshakeClient` 0, `HandshakeServer` 1, `Ping` 40, `Pong` 41, `DisconnectNotify` 50 (voluntary), `DisconnectTimeout` 51 (abrupt), `RPC` 60 (one `[RPC]` call; added 2026-12-11, approved by the teacher), `ReplicateSByte…ReplicateString` 201–214, `CorruptedMessage` -1 (never sent) | `AddClient`, `ConsoleLog`, `MatchWinner`, `MatchRequest`, `MatchFound`, `MatchRequestRejected`, `ServerRedirect`, `GameplayTest`, `GameStart`, `SpawnRequest`, `SpawnApproval`, `DespawnRequest`, `Despawn`, `CommandRequest`, `CommandRejected`, `MouseGridInput`, `RPCInvoke`, `Chat` |

The DLL itself emits several of them: `HandShakeHandler` sends `GameStart` on the second handshake (also inside the matchmaker), `ServerManager.Tick` sends `MatchWinner`, `SpawnRequestHandler` sends `SpawnApproval`/`CommandRejected`, `ChatHandler` relays `Chat`. Delete with them: their classes in `Messages/ArchitecturalTypes/` and `Messages/Handlers/`, `Packets/PacketFactory.cs:120-246`, `NetworkService.cs:438-806`, `RPCArgumentSerializer.cs`, `Entity/**`, `Utils/BitConverterExtensions.cs`.

### 2.2 Reliability bugs (`Packets/Metadata/`)
1. **Important packets are never resent**: stored, then deleted after `lastPingElapsed * 3` (≈ 0, `ImportantPacketHandler.cs:114`); `ImportantSortable` stores and deletes on ack without resending.
2. **Sequence ids are global per type** (`PacketFactory.NextIdFor`, `PacketFactory.cs:46`): targeted sends leave gaps and ordered receivers wait forever.
3. **Ordered streams whose sender gives up stall forever**: `CriticalPacketHandler` stops after 8 resends (`:16-17, 141-146`). This is root cause A in the repo's own `TEST_ANALYSIS_SpawnRequest_Drop.md`.
4. Duplicates are not re-acked (`ImportantSortablePacketHandler.HandleReceive`).
5. Pending drains execute everything buffered, not the contiguous run (`ImportantSortablePacketHandler.cs:135`, `CriticalPacketHandler.cs:244`).
6. A stream starts at whatever id arrives first (`newEntry`), so a lost id 0 breaks ordering.
7. `ImportantPacketHandler.receivedPackets` grows forever with O(n) `Contains`.
8. Handlers are keyed by `packet.clientId` (the author), not by the connection the bytes came from (`ImportantPacketHandler.cs:43-52`, `CriticalPacketHandler.cs:178`).
9. Handlers subscribe on every connection start without teardown → duplicate stateful subscriptions after a redirect (root cause B in `TEST_ANALYSIS_SpawnRequest_Drop.md`).
10. "Critical kept after ack" (`savedPackets`, `:30, 261-271`) is never read and grows without bound.
11. `PacketHandler.HandlePacket` tests `HasFlag(Simple)` first (`PacketHandler.cs:131-134`), so a raw OR such as Simple+Important is treated as Simple.

### 2.3 Encryption bugs (`Security/NetworkRandomRegistry.cs`)
1. Only `BaseMessage` subclasses register their types, so primitives cannot be encrypted (`KeyNotFoundException`).
2. Key order depends on message construction order per peer.
3. Keys are looked up by `packet.clientId` (`:149, 203`); through the relay, B has no keys for A, and the relay double-encrypts (it forwards before decrypting).
4. Every client gets the same keys (each generator seeded with the same `_seed`, `:56-62`), and the seed is `DateTime.UtcNow.Millisecond` (0–999, `NetworkService.cs:112`).
5. IV memo dictionaries grow forever (`:153-166`).
6. Byte-by-byte `NetBananaConsole.Error` dumps (`NetworkPacket.cs:156-168`, `PacketHandler.cs:193-206`); dead `NetworkPacket.EncryptBytes` writes `byte[]` through a `StreamWriter` (the text "System.Byte[]").

### 2.4 Sync graph bugs (`Reflection/SyncFields/SnapshotTaker.cs`, `Reflection/Node.cs`)
1. **Structs are not written back** on receive (`SnapshotTaker.cs:757-831`, `:873-888`), including newly created objects stored into a boxed parent (`:811-815`).
2. Shrinking a collection is never sent (`:354-360`); nulling a class is never sent.
3. Queue and Stack cannot receive values (`SetElementAt`, `:283-310`; `CreateMissingElement` casts to `IList`).
4. Dictionary keys must convert to `int` (`:128`, `:370`).
5. Flags are not OR-ed along the path (`:114`).
6. Root ids come from a static counter starting at `int.MinValue` (`:26`, `:37`): peers agree only if they register roots in the same order. Roots are never unregistered.
7. `GetCustomAttribute`/`GetAllFields` run every frame; duplicate `[Net]` ids across a hierarchy go undetected; static fields are included.
8. Shared references, cycles and references to other roots are silently sent as null (`:92-97`, `:178-182`).
9. `Tick` diffs every frame (`elapsed >= 0`); values are applied inside the receive path instead of the class loop pull → logic → push.
10. RPC instance lookup searches the whole graph per call (`:428-501`).
11. `NetAttribute` has no `[AttributeUsage]`: `[Net]` on a property compiles and is ignored.

### 2.5 RPC bugs (`Reflection/RPCMethods/`)
Uses the illegal `RPCInvoke` type with a custom blob; postfix runs the body locally then sends; non-authority calls are dropped (`RPCUtility.cs:34`), which is why the 4X game needed `CommandRequest`/`MouseGridInput`; RPCs are mapped only for root types and ids are global; a global `SuppressSend` flag would also swallow RPCs called inside a mirrored body; attributes are read on every call.

### 2.6 Connection layer
1. `IPEndPoint` runs through every event and dictionary; Steam has none.
2. `NetworkService` is an 859-line god class.
3. `CheckLatency` removes nobody (`NetworkService.cs:238-241`); `MAX_TIMEOUT_SECONDS = 3000`.
4. Client timeout is reset by **any** packet (`:684-688`); the server never pings clients.
5. **Server-side voluntary disconnect is a no-op**: `RemoveClient` checks `NetworkService._ipToId`, which is never filled (`:717-731`); the server's own notify uses `int MyID = 0` (`:848`).
6. Parcial 1's AFK 30 s rule still runs (`ServerManager.Tick`).
7. `UdpConnection.Close` calls `Thread.Abort` (throws on .NET 8); the receive loop is `async void`.
8. "Manager" classes, `partial`, global namespace, public mutable fields; `PacketHandler` is a static class; `NetArrayUtility` (a "Utility"); `ReferenceComparer.Instance` (singleton); auto-properties in `Node` (`:152-154`).
9. `NetworkPacket` is a struct pooled through `ConcurrentPool`: copied on `Get`, boxed on `Release` — the pool saves nothing.

### 2.7 Strings and handshake serialization
`NetReplicateString` writes the char count then UTF-8 bytes (non-ASCII corrupts; null throws); `NetHandshakeAcknowledge` has the same bug for names; `NetPing.LoadData` ignores its payload.

### 2.8 Repository hygiene
224 tracked files under `bin/` (full Unity server builds inside the matchmaker's bin) plus `BaseDLL_Standalone.zip`; `*.sln` is git-ignored while stale generated Unity `.csproj` files are tracked; `BaseDLL.csproj` references MathNet (unused, also shipped in every Unity build); `deploy-basedll.bat` runs after any configuration so the **Debug** DLL ships everywhere; `BuildTools` writes the server to `…\net8.0\ServerBuild` while the matchmaker looks for `AuthoritativeServer\AuthoritativeServer.exe`; exe paths resolve against the working directory; the relay copy next to the matchmaker carries an older BaseDLL; `gh` CLI is not installed.

### 2.9 Third-party code in the Unity project
`Assets/ParrelSync` (+ `Assets/Plugins/ParrelSync`) and the `com.unity.multiplayer.center` package. ParrelSync is a third-party editor tool; keep it out of the graded repo (§14 item 13).

### 2.10 Windows UDP reset kills receive loops
After a send to a closed port Windows reports a reset; `ReceiveAsync` throws `SocketException (10054)` and `StartReceiveLoop` hits `catch (Exception) { break; }` (`UdpConnection.cs:87-94`). The **server** then stops receiving from everyone (exactly during the abrupt-disconnect demo), and a **client** started before its Unity server finishes booting dies on its first send. Fix in `UdpTransport` for both modes: `socket.IOControl((IOControlCode)SIO_UDP_CONNRESET, new byte[] { 0, 0, 0, 0 }, null)` with `SIO_UDP_CONNRESET = -1744830452`; never `break` on a per-datagram error.

### 2.11 Other DLL issues
`NetworkEntityDestroyedEvent.Assign` stores `parameters.Length` as the id; `PacketHandler.GetMessage` reuses one message instance per type; `NetworkConsole` is only created on the server, so client DLL logs are lost; the matchmaker never closes servers (`Process.Close()` from a finalizer only releases the handle) and the Unity server never quits.

### 2.12 The ToolBox copy inside BaseDLL is stale

| Feature | KuznickiToolbox (current) | BaseDLL embedded |
|---|---|---|
| `SubscribeOnlyMainThread` / `EventBus.Tick` main-thread queue | yes | missing |
| Thread-safe subscriber lists (lock + snapshot) | yes | no — `Raise` iterates the live list |
| `ConcurrentPool.Get` | `GetOrAdd` + `TryPop` | check-then-act race |
| Scheduler | `TaskScheduler` | `TaskerScheduler` |
| Blueprints | yes (NPOI `.xlsx`) | missing |

Do not load `KuznickiToolbox.dll` next to BaseDLL (CS0433 duplicate `ianco99.ToolBox.*` types; `KuznickiToolbox.csproj` even references `BaseDLL.dll`). Port the newer `EventBus`/`ConcurrentPool` into the embedded copy, keep the `TaskerScheduler` name.

### 2.13 Unity project: reuse and delete
- **Reuse with edits:** `Editor/BuildTools.cs` + both build profiles (`Assets/Settings/Build Profiles/Windows Client.asset`, `Windows Server.asset`); `Network/NetworkViewFactory.cs` + `NetworkPrefabRegistry.cs`; `Network/NetworkConsole.cs`; `Game/Net/ChatUI.cs`; `UI/LogOverlay.cs`; `NetworkStartup` ideas; `Models/blaster-a.fbx`, `bullet-foam*.fbx`; `InputSystem_Actions.inputactions` (`Player` map: Move, Look, Attack, Jump, Previous, Next).
- **Delete:** `Assets/Code/`, `Assets/EntryPoint.cs`, `Scripts/Console.cs`, `Forwarder.cs`, `RacerNumberTracker.cs`, `Scripts/Gameplay/*`, `Scripts/Utils/` (singleton, "Utils"), `Network/NetworkTesting.cs`, `UI/ChatScreen.cs`, `Game/Net/ServerChatRelay.cs`, the turn-based game (`Scripts/Game/**`), every scene except a new `Main.unity`, `Assets/Prefabs/`, race assets, `New Terrain.asset`, TutorialInfo + `Readme.asset`, `Plugins/MathNet.Numerics.dll`, `Plugins/BaseDLL.deps.json`, stale root `BaseDLL.csproj`/`NetworkAssembly.csproj`/`TollBox.csproj`/`Multijugador-2026.slnx`, `Matchmaker/…/bin/**`.
- **Settings already right:** Mono scripting backend (Harmony needs it), .NET Standard 2.1, `runInBackground: 1`, Dedicated Server module installed, multiplayer roles enabled. To fix: `productName: MyTest`, no `targetFrameRate` on the server.

### 2.14 The checksum is blind
`NetworkPacket.ProcessChecksum` (`NetworkPacket.cs:369-406`) shifts a byte left by `data[i]` bits; any shift ≥ 8 clears it, so each checksum byte is roughly the last data byte in its slot. Replaying the exact algorithm on a 44-byte `ReplicateInt` packet with the receiver's full check: **182 of 288 single-bit flips (63 %) were accepted**. Replace with two position-sensitive bitwise checksums (bitwise CRC-32: shift, xor, branch on the low bit; plus a rotate-left-5 xor), keeping "two checksums" and the README's "no arithmetic except loop counters" idea. CRC-32 detects every single-bit error, so demo M11 becomes reliable.

### 2.15 What stays
The packet header shape with two checksums; the metadata flag model; the graph walker idea (roots → nodes → leaves with hashes); `ArrayDimensionView`; Harmony 2.3.6 (works on Unity Mono and .NET 8); the post-build deploy script; the ToolBox service/event backbone.

---

## 3. Target architecture

```
                        ┌──────────────────────────── Matchmaker (net8.0 console) ───────────────────────────┐
  Client ── UDP/TCP ──► │ NetworkService(Udp|Tcp) · per-connection MatchmakerTicket roots (owner-only)       │
  (handshake: name,     │ queues by (authority, transport) · RunningMatch table · launches AND closes servers │
   authority,           └───────────────┬───────────────────────────────┬────────────────────────────────────┘
   transport, purpose)                  │ Process.Start / Kill          │
                     ┌──────────────────┴──────────┐        ┌───────────┴────────────────────┐
                     │ AuthServer (Unity dedicated)│        │ RelayServer (net8.0 console)    │
                     │ Udp or Steam transport      │        │ RelayServer.Udp / .Steam        │
                     │ hosts ALL roots, runs game  │        │ hosts framework roots only,     │
                     │ controllers + Unity physics │        │ routes game messages by owner   │
                     └──────────────▲──────────────┘        └───────────────▲─────────────────┘
                        server-authority clients            client-authority clients
                        (input roots + RPC requests)         (own their objects, push state)
```

```
Transport (ITransport: Udp | Steam | Tcp)  — the ONLY place threads meet (ConcurrentQueue)       ← strategy
  └─ PacketReceiver: deserialize → checksum → decrypt (per connection) → DeliveryChannel (per Peer)
       ├─ Architectural handlers: Handshake, Ping/Pong, DisconnectNotify, DisconnectTimeout, RPC (→ ReplicationInbox)
       └─ Primitive messages → ReplicationInbox → ReplicationBinder (graph apply); RPC calls → ReplicationInbox → RPCMapper
             └─ Roots from NetworkFactory: 0 Registry · 1 Session · 2 Chat · 100+ objects · 1000+clientID tickets
                  └─ Game: Model (engine-free [Net]/[RPC]) · ControllerArchitecture · Unity ControllerView · View
  PacketSender: RootSnapshot (diff) → flags → channel → sequence → encrypt → checksum → transport
```

Frame order on every peer (class notes: pull → logic → push), all on the main thread:
1. **Pull:** `Transport.Poll` → receiver → delivery channels → architectural handlers; primitive messages and RPC calls applied in arrival order (authority-checked) → reconcile factory (spawn/despawn) → flush pending messages of new roots → `EventBus.Tick`.
2. **Logic:** architecture controllers, Unity controllers (physics), `TaskerScheduler`.
3. **Push** (at `Sync Tick Rate`): diff every root this peer is authority of, one message per changed leaf; queued RPC messages; resends; pings. Critical messages are sent immediately when created.

---

## 4. Framework design (BaseDLL v2)

### 4.1 Message set and header

| Value | Type | Direction | Tier | Payload |
|---|---|---|---|---|
| -1 | `CorruptedMessage` | never sent | — | sentinel |
| 0 | `HandshakeClient` | client → server or matchmaker | Critical | `string name, int authority, int transport, int purpose, int matchID, int protocolVersion` |
| 1 | `HandshakeServer` | server → client | Critical | `bool accepted, int rejectReason, int clientID, int role, long connectionSeed` (full range, one per connection) |
| 40 | `Ping` | both ways, every `Ping Interval` | Simple | `long sentTicks` |
| 41 | `Pong` | echo of Ping | Simple | `long echoedTicks` → RTT |
| 50 | `DisconnectNotify` (voluntary) | either side | Critical (wait ≤ 0.5 s for the ack before closing) | `int reason (Quit, Banned, MatchEnded, ServerShutdown, Rejected, TimedOut), string text` |
| 51 | `DisconnectTimeout` (abrupt) | server → remaining peers | Critical | `int timedOutClientID` |
| 201–214 | `ReplicateSByte … ReplicateString` | any | resolved from `[Net]`/`[RPC]` | `int pathLength, int[] path, value` |

Header `[type][metadata][packetId][clientId][payload][checksum1][checksum2]`:

| Field | Meaning | Written by | Used for |
|---|---|---|---|
| `packetId` | sequence per **(connection, channel)** — channels: unreliable, reliable, ordered | `PacketSender` of each hop | acks, dedupe, ordering, IV |
| `clientId` | author of the content (−1 = server/relay) | author; **overwritten on arrival** at a server/relay with the connection's real clientID; kept when forwarding | ownership checks, the RPC caller check, `InvokingClientID`, replay attribution |
| `metadata` | the **resolved** tier + `Encrypted` (+ `Acknowledge` for acks) | sender | channel selection |

Nothing below the execute stage is keyed by `clientId`. Acks reuse the acked packet's type with the `Acknowledge` flag. A server/relay acks, executes, then forwards; acks are never forwarded ("acked by the relay" means the relay has it).

### 4.2 Splitting `NetworkService`
`NetworkService` stays as the facade (§7 API). Names follow Ian's rules (no Manager/Helper/Utility):

| New type | Replaces | Responsibility |
|---|---|---|
| `ITransport`, `TransportKind`, `TransportEvent`, `[Transport]`, `TransportFactory` | `UdpConnection`, `IReceiveData` | strategy, discovery by attribute (scan BaseDLL only) |
| `UdpTransport`, `TcpTransport`, `SteamTransport` | `UdpConnection` | sockets; background receive into a `ConcurrentQueue` |
| `Peer`, `PeerRole`, `PeerRegistry` | `Client`, `ClientManager`, `ServerManager`, both `_ipToId` | clientID ↔ connectionID ↔ peer; a peer exists only after a valid `HandshakeClient`; all per-connection state dies on `Disconnected` |
| `DeliveryChannel` (+ `DeliveryTier`, `ReceiveWindow`) | 5 `MetadataHandler`s, 19 metadata events, `PacketRegistry` | plain class per peer: `RegisterSent`, `Receive(packet, readyToExecute)`, `CollectResends` — testable in-process, no subscriptions |
| `PacketSender`, `PacketReceiver` | `PacketFactory`, static `PacketHandler`, `SendTo…`/`Broadcast…` | build/serialize/encrypt/checksum; receive pipeline |
| `HandshakeProtocol` | `ServerManager.AddClient`, handshake handlers' logic | accept/reject, ids, seeds, purposes |
| `PingMonitor` | `ClientManager.PingCallback/Tick`, `ServerManager.Tick`, `CheckLatency` | ping/pong, RTT, 3 s / 5 s timeouts → events |
| `ReplicationInbox`, `RootSnapshot`, `ReplicationBinder`, `NetFieldsCache` | `SnapshotTaker` internals | pure graph classes (diff/flatten, apply) |
| `NetworkAuthority` | `CanOriginateSync/CanApplySync` | the authority table (§4.7) |

Packet pooling is dropped (struct copies); the project `CLAUDE.md` rule "never `new NetworkPacket`, use `PacketFactory`" becomes "packets are built only by `PacketSender`".

### 4.3 Transport strategy (PDF: "patrón strategy … se crea una instancia de la clase necesaria")

```csharp
public interface ITransport
{
    TransportKind Kind { get; }
    bool RequiresIntegrityCheck { get; }
    void StartServer(int port);
    void Connect(string address, int port);
    void Send(int connectionID, byte[] data);
    void Disconnect(int connectionID);
    void Poll(List<TransportEvent> receivedEvents);
    void Close();
}
```

- `TransportEvent` = `(TransportEventKind kind, int connectionID, byte[] data)`, kinds `Connected`, `Data`, `Disconnected`.
- `TransportFactory` scans **BaseDLL** for `ITransport` types marked `[Transport(TransportKind.X)]`.
- `UdpTransport`: reset fix (§2.10) in both modes; blocking receive on a background thread; closing the socket stops it.
- `TcpTransport` (O1): accept thread + reader thread per connection, frames `[int length][packet]`, no checksum.
- `SteamTransport` (§4.13) lives **in BaseDLL** (one base DLL). `Steamworks.NET.dll` + `steam_api64.dll` ship next to every app; the native DLL loads only when Steam is used.
- `LossyTransport` lives in SyncLab only (drop %, duplicate %, reorder window, byte corruption).
- Reconnecting to a different server (matchmaker → game server) must create a fresh transport and fresh per-connection state; nothing survives a `Disconnected`.

### 4.4 Delivery channels and tiers

| Tier (PDF word) | Channel | Sender | Receiver |
|---|---|---|---|
| Simple (descartable) | unreliable | send once | execute; no order, no dedupe |
| Sortable (ordenable) | unreliable | send once | execute only if newer: for primitives judged **per sync path** (`lastAppliedPacketIDByPath`), for `RPC` calls per (caller, root, rpc) by call id, for the other architectural types per type |
| Important (importante) | reliable | resend every `max(2 × RTT, 100 ms)` **until acked**; unacked after `Reliable Give Up Seconds` → the connection is dead → close it (abrupt path) | ack every copy, duplicates too; execute once (window = highest contiguous id + set above) |
| Important + Sortable | ordered | as Important | ack every copy; execute in sequence; buffer gaps; drain only the contiguous run |
| Critical (crítico) | ordered | as Important, but sent immediately at creation (not at the push tick), first in its batch, resent every RTT | as Important + Sortable |
| + Encrypted | same channel | AES with a key per (direction, primitive type, channel) from the connection seed; IVs taken in sequence from that cipher's generator, skipping to the packetId; one cached `Aes` per connection | skip to the packetId; keep skipped IVs on reliable channels until decrypted or passed by the window; decrypt before the channel |

- **Resolution** (class notes): OR the flags from root to leaf; tier priority Critical > Important+Sortable > Important > Sortable > Simple; Encrypted kept if any node has it. The **resolved** tier goes on the wire. Add `Discardable = Simple` to the enum so the PDF word exists in code.
- **Structural promotion:** `COUNT`, `NULL` and `DIMENSION` messages always use the ordered channel; reliable leaves whose path crosses a reference or a collection are promoted to Important+Sortable. Without this, the A3.1 case below corrupts replicas permanently.
- **No periodic refresh** (Ian, 2026-12-16): unreliable leaves are sent once, when they change. A lost last update (a player who stopped moving) stays until the value changes again; that is what Simple and Sortable mean. Until 2026-12-16 they were re-sent every `Simple Refresh Seconds`.
- **Checksum:** §2.14. Encryption seeds travel in clear inside the handshake: this is obfuscation as taught in class — say so at the defence.

A3.1, the case that forces ordered structure: sender list `[a,b,c]` → `RemoveRange(1,2)` sends `COUNT=1` (int #7); next tick `Add("x"), Add("y")` sends `COUNT=3` (int #8), `"x"` (string #20), `"y"` (string #21); int #7 is lost and resent. With per-type streams the receiver ends with `[a, null, null]` while every sender hash says "in sync". With one ordered sequence per connection it ends with `[a, x, y]`.

### 4.5 Sync graph v2 (`SnapshotTaker` facade, `RootSnapshot`, `ReplicationBinder`, `NetFieldsCache`, `Node`)

**Attribute** `[Net(int id, PacketMetadata metadata = PacketMetadata.Important)]` on fields of any visibility, own or base class. Ids are chosen by the programmer (class notes), ≥ 0, unique across the hierarchy. `NetFieldsCache` scans each type once, caches `FieldInfo`s and throws `DuplicateNetworkIDException`, `UnsupportedNetworkTypeException`, `MissingParameterlessConstructorException` naming type and field. Statics ignored. Rejected types: `Nullable<T>`, `HashSet<>`, interface-typed fields, `object`, abstract types, class or nullable dictionary keys; metadata containing `Acknowledge`.

**Path grammar** (header of every primitive message):
```
path      := rootID segment*                       (all int; network ids are int everywhere)
segment   := fieldID ≥ 0 | elementIndex ≥ 0
           | COUNT_SEGMENT (-1)          int:  count of List / Queue / Stack / Dictionary
           | NULL_SEGMENT (-2)           bool: reference at this path is null
           | DIMENSION_SEGMENT (-3) d    int:  length of dimension d of any array (1-D included)
Dictionary entry i:  … dict i 0 <key>   … dict i 1 <value>
```
Constants live on `Node`. Reserved roots: 0 registry, 1 session, 2 chat, 100+ factory objects, 1000 + clientID matchmaker tickets.

**Supported:** 14 primitives, enums (as their underlying primitive), string (null flag in the node, never hash null), classes with a parameterless constructor, structs, arrays of any rank, jagged arrays (array of nullable arrays: `NULL` + `DIMENSION` per row), `List<>`, `Queue<>`, `Stack<>`, `Dictionary<,>` with primitive/enum/string/struct keys, and any nesting.

**Push** (`RootSnapshot`, pure): walk cached fields; null-state change → `NULL` (send `NULL=false` explicitly, then the subtree); count/shape change → `COUNT`/`DIMENSION` (a rectangular array that changes shape rebuilds its nodes and resends whole); leaf hash ≠ stored hash → one message; resolve flags (§4.4). Runs per root with `ParallelConfig.For(rootCount, body)` (sequential under 64 roots); **no logging or event raising inside the parallel part** — collect, then send and log on the main thread.

**Apply** (`ReplicationBinder`, pure): authority check per root (§4.7); unknown root → pending for 10 s; despawned root → drop; walk with a stack of `(container, accessor)`, create on demand, set, **write back up the stack while containers are value types** (also after creations); enum conversion (`Enum.ToObject`); store the new hash so it is not echoed. Queue/Stack/Dictionary: build a **temporary** element list during the pull, apply index changes, rebuild once per pull (`Clear` + `Enqueue` in order, `Push` in **reverse** order, `dict[key] = value` through the indexer — never `Add`, which throws on transient duplicate keys) and discard the list. No shadows or instance caches are stored below roots ("solo tiene referencia a los nodos de inicio").

**References:** shared references, cycles and references to other roots are an error at scan or a logged skip at runtime — never sent as null. Cross-root references are `int networkID` fields by convention.

**Full state:** `PushFullState(rootIDs, audience)` sends every `NULL`/`COUNT`/`DIMENSION`/leaf of the roots on the ordered channel. **Visibility:** roots may be `OwnerOnly`; their messages go only to the owner's connection.

**Accepted limitations** to state at the defence: hash collisions (e.g. `long` 0 and 4294967297 both hash to 0; doubles, decimals, strings can collide) — the PDF mandates hash comparison.

### 4.6 RPC v2 (Harmony prefix, one RPC message per call)

`[RPC(int id, RPCTarget target, PacketMetadata metadata = PacketMetadata.Important)]` on `void` methods of **root types** (`[NetworkObject]` models and framework roots). No static RPCs, no RPCs on nested objects (not required by the PDF; the relay could not run them anyway). Scan-time checks: void return, no `ref`/`out`/`in`, no generic methods or generic declaring types, parameters syncable and never `[NetworkObject]` types (pass ids), no `Acknowledge` flag, `[MethodImpl(MethodImplOptions.NoInlining)]` present.

| `RPCTarget` | Called on the authority | Called elsewhere |
|---|---|---|
| `Authority` (request) | runs locally only | forwarded to the authority, local body skipped |
| `Everyone` (mirror) | runs locally, then mirrored to the root's audience | forwarded to the authority, which runs it and mirrors to everyone (requester included) |

This is Ian's Request → Accepted pattern: `NetworkChat.Submit(text)` (`Authority`) validates and calls `NetworkChat.Publish(senderClientID, text)` (`Everyone`).

- **Patch:** one Harmony prefix per RPC (PDF: "los métodos sobrescriben su definición"). It asks `RPCMapper.OnLocalInvocation(instance, method, args)` whether the body runs. Harmony needs static patch methods: `RPCHarmonyPatch` is the only new static class and only forwards (§14 item 3).
- **Re-entry:** received calls run through a **one-shot invocation token** `(instance, method, RunAsMirror or RunAndMirror)` consumed by the prefix only when instance and method match — so RPCs called inside a mirrored body (victim's `ReceiveDamage` → `DeclareWinner`) still go out. No global suppress flag.
- **Identity:** `NetworkAuthority.InvokingClientID` = author of the call being executed (or `LocalClientID` for local calls). Identity parameters are validated against it (e.g. `ReceiveDamage(amount, attackerClientID)` from a remote caller requires `attackerClientID == InvokingClientID`); `RequestPickup()` and `Submit(text)` take no identity argument.
- **Encoding:** one `RPC` packet per call (`NetRPC`): path `[rootID, rpcID]`, `callID` (one counter per sender), `callerClientID` (must equal the header's client id; a server has already overwritten that with the connection's client), kind (Request / Mirror), then each argument as a type tag (its primitive type 201–214) and the bytes that type's `Replicate*` message writes. The packet uses the RPC's tier and `Encrypted` flag. A Sortable call runs only if its `callID` is newer than the last executed one for (caller, root, rpc); a Simple call is one packet, so it arrives whole or not at all.
- **Receiver:** `RPCHandler` loads the message, drops malformed ones and forged callers, and queues an `RPCCall` in the `ReplicationInbox`, so calls and field writes run in delivery order. `RPCMapper` checks kind against authority and the arguments against the parameter types, then invokes. Lookup of a model's root id is O(1) through `networkIDByModel` (reference comparer).
- **Receive checks:** an `Authority` call reaching a non-authority → drop + log; an `Everyone` mirror whose author is not the authority → drop; spectators may only call `NetworkChat` RPCs.

### 4.7 Authority (`NetworkAuthority`)

| Root / role | Server-authoritative match | Client-authoritative match (relay) |
|---|---|---|
| Registry, Session, Chat | server | relay |
| Game objects (player, power-up) | server (Unity simulates) | owner client |
| `[OwnerAuthority]` roots (inputs) | owner client | owner client |
| Matchmaker ticket | matchmaker (writes only from that connection) | — |
| Spectator | applies everything; may only call chat RPCs | same |
| Replay viewer | applies everything; sends nothing | same |
| Restoring client (O3) | — | no local authority until restore ends |

- **Writes from a non-authority are requests** (class notes: "el servidor te responde con tu dato viejo si te lo rechaza"): by default the authority rejects by re-sending that leaf's current value to the requester. `[OwnerAuthority]` means "accept writes from the owner", so input roots are a special case of the taught model.
- **Controllers are authority-agnostic, checked per root:** a controller simulates root R only if `IsLocalAuthority(R)`. The Unity server runs the motor for both players; a client-authority client runs it only for its own player. Same game code everywhere — the key idea for the defence.

### 4.8 Network factory and registry

- `[NetworkObject(int typeID)]` on model classes; `NetworkFactory` scans the game assembly (and BaseDLL) once.
- `NetworkObjectRegistry` (root 0) syncs `List<NetworkObjectRecord>`; each record is **all `int`**: `networkID`, `typeID`, `ownerClientID`, and `state` (Spawning, Alive, Dead) with the **highest `[Net]` id so it is written last**; sent on the ordered channel. Records are tombstoned (`Dead`), never removed, so indices never shift.
- Authority API: `int Spawn(int typeID, int ownerClientID)`, `Despawn(int networkID)`; client-authority clients call `NetworkObjectRegistry.RequestSpawn(typeID)` (`Authority` RPC; the relay owns the registry, owner = `InvokingClientID`).
- After each pull the factory reconciles records with live instances: create model (`Activator`), register root, raise `NetworkObjectSpawnedEvent`; `Dead` → unregister, `NetworkObjectDespawnedEvent`. A new root's full state is pushed **after** its record on the ordered channel.
- Unknown `typeID`: relay → skip (it has no game assembly); client/server → throw (configuration error).
- Framework roots (registry, session, chat) are created by the same factory with reserved ids, and chat/session get typeIDs and prefab rows so `NetworkViewFactory` instantiates `ChatView` and `SessionView` — model **and** view through the factory. The registry has no view (document why: it is the factory's own bookkeeping).
- Matchmaker tickets are **not** in the registry (an owner-only root cannot be filtered out of an index-synced list): both sides create root `1000 + clientID` through `NetworkFactory` at handshake time.
- Unity side: `NetworkViewFactory` (main thread) instantiates the prefab mapped to `typeID` in `Network Prefabs View`; views read their model via `TryGetModel(networkID, out object model)`.

### 4.9 Session, ping, disconnects, winner

`NetworkSession` (root 1, authority server/relay): `List<SessionPeer> peers` (clientID, name, role, isConnected), `int phase` (WaitingForPlayers, Playing, Paused, Ended), `int winnerClientID`, `int endReason`, `int pausedForClientID`, `int reconnectSecondsLeft` (whole seconds), `int matchSeed`, `int powerUpHostClientID`, `int restoringClientID`, `int fullStateRequestedForClientID`.
- RPCs: `DeclareWinner(int winnerClientID, int reason)` (`Authority`; in client authority accepted only if `InvokingClientID != winnerClientID` — the loser concedes), `Forfeit()`, `ConfirmStateSent()` (O3/O4).
- `SessionController` (BaseDLL, on the Unity server and the relay): both expected players connected → `Playing` + seed; a player's ping timeout (> 5 s) → best-effort `DisconnectNotify(TimedOut)` to them, `DisconnectTimeout` to the others, then winner = remaining player, or with O3 (`Reconnect Window > 0`) `Paused` with a 120 s countdown; voluntary quit → remaining player wins; spectators never affect the winner; `Ended` → grace (`Match End Grace`) → `MatchFinishedEvent` → process exits. `Reconnect Window = 0` in data shows the mandatory behaviour; 120 shows O3.
- `PingMonitor`: every peer pings each connection every second; only Ping/Pong reset timers ("mensaje de ping"). Client > 3 s → local disconnect + "Lost connection". Server > 5 s → path above. The HUD shows the local RTT.

### 4.10 Chat, banned terms, bans
- `NetworkChat` (root 2, authority server/relay): `Submit(string text)` (`Authority`, Important+Sortable) → `BannedTermsFilter.TryFindBannedTerm(text, out string term)`. Hit → `BanRegistry.Ban(name)` (`Data/BannedUsers.txt`, or the DB with O6), `DisconnectNotify(Banned, "Banned for using: …")` to the author, peer removed, nothing published. Else `Publish(InvokingClientID, text)` (`Everyone`) → `ChatMessagePublishedEvent`.
- `BannedTermsFilter` loads `BannedTerms.txt` (path from launch args) at server/relay start; case-insensitive on normalized text.
- The matchmaker rejects banned names at handshake (`HandshakeServer(accepted = false, Banned)`). Chat is framework code, so it runs the same in the Unity server and the relay.

### 4.11 Replay
- `ReplayRecorder` runs on clients **and** on the Unity server and the relay; it appends every primitive message and mirrored `RPC` call **sent** (before encryption) and **executed** (after decryption and ordering) with `secondsSinceMatchStart`, direction, author, type, path and value.
- `ReplayFile` (`*.nbreplay`, `BinaryWriter`): magic `NBRP`, version, header (authority, transport, players, date), records.
- Mandatory **Download replay** on the end screen saves the client's own recording to `%USERPROFILE%\Downloads\NetBanana\`; O6 uploads the server recordings to the DB ("todos los mensajes que fueron enviados" is literally the server's stream).
- **Watch replay:** `ReplayPlayer` (a service, not a transport — recorded per-hop ids have gaps that would stall ordered channels) feeds the replication inbox at the recorded times. Filter: apply field writes from both directions (in client authority the local player's state was only ever sent); apply RPCs only when they were mirrors (Everyone calls received from the authority, or sent by this client while it was the authority); never replay requests (chat lines and damage would double); skip architectural messages. Role `ReplayViewer`: accepts everything, sends nothing.

### 4.12 Matchmaker protocol
1. Client connects (UDP; TCP with O1) and sends `HandshakeClient(name, authority, transport, purpose)`; purposes `Play`, `Spectate` (O4), `Reconnect` (O3), `BrowseReplays` (O6).
2. Duplicate names (queued or playing) and banned names are rejected; otherwise both sides create the ticket root `1000 + clientID` (`OwnerOnly`, writes only from that connection): `[Net] int status, string serverAddress, int serverPort, int transport, int matchID, List<RunningMatchInfo> runningMatches, List<ReplayInfo> replays`; RPCs (`Authority`): `RequestRunningMatches()`, `RequestSpectate(int matchID)`, `RequestReplayList()`, `RequestReplayDownload(int replayID)`.
3. Queues keyed by `(NetworkAuthorityMode, TransportKind)`; two players → `RunningMatch`: test-bind a free port (never reuse one held by a live process), start the exe from the `Servers` table (paths relative to the matchmaker exe) with `-port P -transport udp|steam -authority server|client -match ID -players NameA,NameB -data <DataFolder> -reconnectWindow 120 -logFile <path>`. The server accepts `Play` handshakes only from the two expected names.
4. Ticket `MatchFound` + address/port/transport → the client builds that transport (strategy) and handshakes the game server, retrying for `Server Connect Retry Seconds` (30) while showing "Starting server…"; Steam's `ConnectByIPAddress` times out on its own (~10 s), so the retry is at the transport level.
5. **Closing on demand:** `RunningMatch.Close()` = `Process.Kill(true)`: on Ctrl+C, on the console command `close <matchID>`, when nobody joins within `Server Boot Timeout`, past `Max Match Seconds`. Servers also exit by themselves after `Ended` + grace. Every launch/close is logged with match id, exe and port.
6. Each tick: `Process.HasExited` cleanup; `playerName → RunningMatch` for reconnects; running matches filtered by the requester's authority for spectators.

### 4.13 Steam transport (inside BaseDLL)
- References the official Steamworks.NET standalone Windows-x64 build in `BaseDLL_Standalone/lib/` (check its target framework in S0; never mix with the UPM package or the community AnyCPU NuGet). In Unity, `Steamworks.NET.dll` + `steam_api64.dll` go in `Assets/Plugins/`; Ian sets their import settings in the Inspector (`.meta` files are not hand-edited). `steam_appid.txt` (480) next to every Steam-capable exe and in the Unity project root.
- Server mode (Unity auth server, relay Steam): `GameServer.Init(0, gamePort, queryPort, EServerMode.eServerModeNoAuthentication, version)` with **query port ≠ game port**, `SteamGameServer.SetDedicatedServer(true)`, `LogOnAnonymous()`, `SteamGameServerNetworkingSockets.CreateListenSocketIP`, a poll group, `GameServer.RunCallbacks()` in `Poll`. Ship `steamclient64.dll`, `tier0_s64.dll`, `vstdlib_s64.dll` (present in `C:\Program Files (x86)\Steam\`) with server builds.
- Client mode: `SteamAPI.Init()` (clear UI error if Steam is not running), `SteamNetworkingSockets.ConnectByIPAddress`, `SteamAPI.RunCallbacks()` in `Poll`.
- Keep the `Callback<SteamNetConnectionStatusChangedCallback_t>` object in a **field** (otherwise it is garbage-collected and stops firing). Set `k_ESteamNetworkingConfig_IP_AllowWithoutAuth = 2` on both ends before creating sockets (a GameNetworkingSockets issue also mentions `k_ESteamNetworkingConfig_Unencrypted`); the S0 spike proves the exact settings, including **with the internet unplugged**.
- Send `k_nSteamNetworkingSend_UnreliableNoNagle` (NetBanana keeps its own tiers); receive via `Marshal.Copy` from `m_pData`, then `Release`. Connection handles map to connectionIDs; never use SteamID as identity (two clients on one PC share an account).

### 4.14 Relay server
`RelayServer.Core` root: `NetworkService` with the exe's transport, framework roots (registry, session, chat), `SessionController`, `BannedTermsFilter`, `BanRegistry`, `ReplayRecorder`, `RelayForwarder`. **Routing by owner** (the relay never loads the game assembly and knows owners from the registry): RPC-segment messages from the owner → everyone else; RPC-segment messages from a non-owner → the owner only; non-RPC writes from a non-owner → drop (except during O3 restore, §6). Forwarded packets are re-sequenced and re-encrypted per outgoing connection. Main loop with a `Stopwatch` delta. `RelayServer.Udp` / `RelayServer.Steam` are tiny exes picking the transport — two applications, one logic.

---

## 5. Game design (Unity FPS)

### 5.1 Assemblies
| asmdef | Refs | Contents |
|---|---|---|
| `Shooter.Architecture` | `noEngineReferences: true`, precompiled `BaseDLL.dll` | models, `…ControllerArchitecture`, events, data structs, `Gameplay` root |
| `Shooter.View` | Unity, Input System, TMP, AI Navigation | `GameplayView`, views, Unity `…ControllerView`s, UI, `NetworkViewFactory`, `PrefabsRegistryView`, launch settings |
| `Shooter.Editor` | Editor | `BuildTools`, prefab/UI builder tools |

### 5.2 Models (only these are synced)
| Model | typeID | Authority | Synced fields (flags) | RPCs |
|---|---|---|---|---|
| `PlayerModel` | 10 | server / owner | `positionX/Y/Z`, `yaw`, `pitch` (Sortable); `isGrounded`, `currentWeaponIndex`, `speedMultiplier`, `jumpMultiplier`, `buffSecondsLeft` (Important); `health` (Important+Sortable); `WeaponState[] weapons` (struct `ammoInMagazine`, `cooldownLeft`; Important); `isDead` (Critical); `displayName` (Important) | `ReceiveDamage(int amount, int attackerClientID)` Authority; `ApplySpeedBuff()` Authority; `PlayShotEffects(float…)` Everyone + Simple |
| `PlayerInputModel` | 11 | owner (`[OwnerAuthority]`) | `moveX`, `moveZ`, `yaw`, `pitch` (Sortable); `isFireHeld`, `jumpSequence`, `reloadSequence`, `switchSequence`, `requestedWeaponIndex` (Important) | — |
| `PowerUpModel` | 20 | server / power-up host client | `isActive` (Important+Sortable), `positionX/Y/Z` (Important), `respawnSecondsLeft` (Simple) | `RequestPickup()` Authority (picker = `InvokingClientID`) |

`WeaponState[]` deliberately exercises struct + array sync in the real game.

### 5.3 Rules (engine-free, per root with local authority)
- `WeaponControllerArchitecture`: fire while held, cooldown ≤ 0, ammo > 0, alive, `Playing` → ammo −1, cooldown = cadence, `ShotFiredEvent`; `reloadSequence` changed → reload only if **not grounded**, else `ReloadRequestRejectedEvent("Reload only while jumping")` (and `return`); `switchSequence` changed → switch only if **grounded**, else `WeaponSwitchRequestRejectedEvent`.
- `DamageControllerArchitecture`: on `ShotHitEvent(shooterClientID, victimNetworkID)` → `victim.ReceiveDamage(...)` (local on the server; `Authority` RPC to the victim's owner in client authority); `isDead` → `PlayerDiedEvent`.
- `MatchControllerArchitecture`: at `Playing` spawn players/inputs/power-up (server authority: the server spawns all, inputs owned by each client; client authority: each client `RequestSpawn`s its player and input, the `powerUpHostClientID` client spawns the power-up); `PlayerDiedEvent` → `DeclareWinner`; nothing simulates while `Paused`.
- `PowerUpControllerArchitecture`: spawn point request at start; `RequestPickup` while active → inactive, respawn after `Random(30, 45)` from `System.Random(matchSeed)`, `picker.ApplySpeedBuff()`; new random point each respawn.
- `BuffControllerArchitecture`: multipliers 1.5/1.5 for 10 s, then reset.

### 5.4 Unity controllers (physics, per root with local authority)
- `PlayerInputControllerView`: Input System → local `PlayerInputModel`; mouse look applied to the local camera at once.
- `PlayerMotorControllerView`: `CharacterController.Move` (15 × multiplier), jump 5 × multiplier when grounded, gravity; writes position, yaw, pitch, grounded.
- `HitscanControllerView`: on `ShotFiredEvent` → `Physics.SyncTransforms()` (remote capsules are moved by views) → `Physics.Raycast` from eye height → `NetworkObjectView.networkID` → `ShotHitEvent`.
- `PowerUpSpawnPointControllerView`: random XZ in bounds → `NavMesh.SamplePosition` → `NavMesh.CalculatePath` from a spawn must be complete; NavMesh agent radius/height/step **match the CharacterController**, and the NavMesh is built from physics colliders (works in the server build). Fallback: table `Power Up Spawn Points`.
- `PowerUpTriggerControllerView`: overlap by a locally-authoritative player → `powerUp.RequestPickup()`.

### 5.5 Views
`PlayerView` (capsule, weapon mesh, remote interpolation, local camera + hidden body), `PowerUpView`, `HUDView` (health, ammo, weapon, buff, RTT, phase, rejection toasts), `ChatView` and `SessionView` (created by the factory), `EndScreenView` (winner, Download replay, back), `MenuView` (name, matchmaker address, UDP/Steam, Play, Spectate, Watch replay, Replays), `ConnectionStatusView`, `ReconnectOverlayView` (O3).

### 5.6 Composition and frame order
**One scene, `Main.unity`, for every Unity build**; the arena is built from `Arena Blocks` when the match starts and destroyed at the end (no scene loads, no stale services). The dedicated server disables the UI root.

```csharp
gameplay.PullNetwork();
playerInputControllerView.Tick(deltaTime);
playerMotorControllerView.Tick(deltaTime);
gameplay.TickLogic(deltaTime);
hitscanControllerView.Tick(deltaTime);
gameplay.PushNetwork(deltaTime);
```

`GameplayView` builds `Gameplay` in `Awake`, `Init`/`LateInit` in `Start`, the order above in `Update`, `Dispose` (ending with `ClearAllNonPersistanceServices()`) in `OnDisable`. Server launch settings from args; the two client builds read `ClientAuthority=Client|Server` from StreamingAssets. Server: `Application.targetFrameRate = 60`.

### 5.7 Data (no tunable values in code)
| Table | Content |
|---|---|
| `Player` | Health 300, Move Speed 15, Jump Speed 5, Eye Height, Gravity, Capsule Radius/Height, Step Offset |
| `Weapons` | Pistol 12 / 0.4 / 20 / Range; Rifle 2 / 1.5 / 70 / Range |
| `PowerUps` | Speed ×1.5, Jump ×1.5, Duration 10, Respawn Min 30, Respawn Max 45 |
| `Network` | Ping Interval 1, Client Timeout 3, Server Timeout 5, Sync Tick Rate 30, Unreliable Refresh Seconds, Reliable Give Up Seconds, Reconnect Window 120, Match End Grace 15, Server Connect Retry Seconds 30, Server Boot Timeout, Max Match Seconds, Chat Chunk Bytes 96, Max File Messages Per Tick, Matchmaker Port, Matchmaker Transport, Server Port Start |
| `Network Prefabs View` | typeID → prefab path |
| `Arena Blocks` | id → position, size, kind (wall, low cover, tall cover, spawn) |
| `Servers` (matchmaker) | (authority, transport) → exe path relative to the matchmaker |

### 5.8 Arena and builds
- ~60 × 60 m closed box; low covers < 1.2 m; tall covers ≈ 2.5 m reachable only buffed (jump 5 m/s ≈ 1.27 m, buffed 7.5 m/s ≈ 2.9 m); two spawns; `NavMeshSurface.BuildNavMesh()` at runtime.
- `Windows Client` built twice (authority config) and `Windows Server` built twice (transport config); `productName` set; `BuildTools` copies into the release layout (§12.2). Managed stripping off for Mono or a `link.xml` covering reflected collection methods.

### 5.9 Mode flows
```
Server authority:  input → PlayerInputModel (owner) ─primitives→ Unity server → motor/weapons/damage/power-up
                   on every player → PlayerModel/PowerUpModel ─primitives→ both clients → views
Client authority:  each client simulates its own PlayerModel; a hit → ReceiveDamage (Authority RPC) → relay
                   → victim's owner applies → health syncs; power-up host owns PowerUpModel; the victim's client
                   → DeclareWinner (Authority RPC) → relay → everyone
```

### 5.10 Flow state machines (guarded enums)
**Client `ClientFlowControllerArchitecture`:** `Menu` → `ConnectingToMatchmaker` → `Queued` → `ConnectingToServer` ("Starting server…", 30 s retries) → `InMatch` (`WaitingForPlayers`/`Playing`/`Paused`) → `Ended` → `Menu`; side states `Rejected`, `Banned`, `LostConnection` (→ `Reconnect` purpose with O3), `BrowsingMatches`/`BrowsingReplays` (O4/O6), `WatchingReplay`.
**Server `SessionController`:** `Booting` → `WaitingForPlayers` (self-exit or matchmaker kill if nobody arrives) → `Playing` ↔ `Paused` → `Ended` → grace → exit.

---

## 6. Optionals

**O1 TCP (Claude, Ian reviews):** `TcpTransport` (§4.3); matchmaker and clients select it via `Matchmaker Transport = Tcp`; game servers stay UDP/Steam.

**O2 English PDF (Claude drafts, Ian reviews):** `Docs/Framework/*.md` → HTML → `chrome --headless --print-to-pdf` (Chrome is installed) → **`Docs/NetBanana-UserGuide.pdf` committed to the repo** (PDF: "subida al repositorio") and attached to the release. Chapters: overview and builds; quick start (server, client, relay); transports and the strategy; message types and tiers; `[Net]` and shapes; `[RPC]` and targets; factory and views; authority modes; matchmaker and arguments; replays; chat moderation; data tables; troubleshooting (Steam, firewall, ports). English screenshots only.

**O3 Reconnect 120 s:**
- Timeout in `Playing` → `Paused`, `pausedForClientID`, `reconnectSecondsLeft` counting down; the remaining player's overlay shows it; expiry → remaining player wins.
- Client "Reconnect" → matchmaker `purpose = Reconnect` → the live `RunningMatch` containing that name → same address/port/transport.
- Server accepts `Reconnect` only for the paused name and returns the **same clientID** (ownership intact).
- Server authority: `PushFullState(all roots → that connection)`.
- Client authority, **"authority suspended while restoring"**: relay sets `restoringClientID = X` (X has no local authority and pushes nothing); the relay accepts the remaining player's writes to X's roots; the remaining player pushes full state of every root it holds, then calls `ConfirmStateSent()` on the ordered channel; the relay forwards it (ordered relay→X hop, so it arrives after the state), then sets `restoringClientID = -1` and `Playing`.

**O4 Spectator:** `purpose = Spectate` → `RequestRunningMatches()` (matches with the client's authority) → `RequestSpectate(matchID)` → ticket gets address/port/**that match's transport** → `Spectate` handshake → role `Spectator`; server authority: the server pushes full state; client authority: the relay sets `fullStateRequestedForClientID`, owners push full state, framework roots come from the relay. Pings normally, chat only, owns nothing, free camera.

**O5 Files in chat:** `SubmitFile(int transferID, string fileName, int totalBytes, int chunkCount)` + `SubmitFileChunk(int transferID, int chunkIndex, string base64Chunk)` (`Authority`, Important+Sortable) → server reassembles → `PublishFile`/`PublishFileChunk` (`Everyone`, Important+Sortable). 96 raw bytes → 128 Base64 chars per chunk (≤ 128 bytes of file data per message); the whole packet is ~180 bytes, so keep `Chat Chunk Bytes` in data with a prepared 64-byte setting for the reading "whole message ≤ 128 B"; the PDF's "128 bytes (⅛ de MB)" is self-contradictory (⅛ MB = 128 KB). Rate-limit file messages per tick. png/jpg → `Texture2D.LoadImage` → `RawImage`; mp3 → temp file → `UnityWebRequestMultimedia.GetAudioClip("file://…", AudioType.MPEG)` (spike it in a Windows build first; forum workaround `DownloadHandlerAudioClip` with `compressed = true`; if it fails, ship png/jpg + download and report mp3 as not done); every file → **Download** to `Downloads\NetBanana\`; file picker = path field + `GetOpenFileName` P/Invoke (`comdlg32.dll`).

**O6 Database:** LiteDB (MIT, managed, netstandard2.0) file `Data/NetBanana.db` on the matchmaker PC; collections `bannedTerms`, `bannedUsers`, replay bytes in `FileStorage` with metadata. Servers (same PC) read terms at start and upload their recording at the end; the matchmaker seeds terms from `BannedTerms.txt` and checks bans; clients browse/download through their ticket (`BrowseReplays`, chunked `Everyone` RPC on the owner-only ticket). **Direct, short-lived connections** in every process (open → one operation → dispose, retry while locked): LiteDB's shared mode needs system-wide named mutexes, which a Unity user found unsupported.

---

## 7. BaseDLL v2 public API contract (fixed on Day 2)

Ian ships a **local-only** `NetworkFactory`/`NetworkAuthority` stub on Day 2 (everything local authority, no sync) so Claude's game track never waits; the real sync drops in behind the same API.

```csharp
[AttributeUsage(AttributeTargets.Field)]  public sealed class NetAttribute : Attribute            // (int id, PacketMetadata metadata = PacketMetadata.Important)
[AttributeUsage(AttributeTargets.Method)] public sealed class RPCAttribute : Attribute            // (int id, RPCTarget target, PacketMetadata metadata = PacketMetadata.Important)
[AttributeUsage(AttributeTargets.Class)]  public sealed class NetworkObjectAttribute : Attribute  // (int typeID)
[AttributeUsage(AttributeTargets.Class)]  public sealed class OwnerAuthorityAttribute : Attribute
public enum RPCTarget { Authority, Everyone }
public enum TransportKind { Udp, Steam, Tcp }
public enum PeerRole { Player, Spectator, ReplayViewer }
public enum HandshakePurpose { Play, Spectate, Reconnect, BrowseReplays }
public enum DisconnectReason { Quit, Banned, MatchEnded, ServerShutdown, Rejected, TimedOut }

public sealed class NetworkService : IService, IInitable, ITickable, IDisposable
    void StartServer(NetworkStartSettings settings);
    void StartClient(NetworkStartSettings settings);
    void PullNetwork();
    void PushNetwork(float deltaTime);
    void Disconnect(DisconnectReason reason);

public sealed class NetworkFactory : IService
    int Spawn(int typeID, int ownerClientID);
    void Despawn(int networkID);
    void RequestSpawn(int typeID);
    bool TryGetModel(int networkID, out object model);
    bool TryGetRecord(int networkID, out NetworkObjectRecord record);
    bool TryGetNetworkID(object model, out int networkID);

public sealed class NetworkAuthority : IService
    bool IsServer { get; }
    int LocalClientID { get; }
    PeerRole LocalRole { get; }
    NetworkAuthorityMode Mode { get; }
    int InvokingClientID { get; }
    bool IsLocalAuthority(int networkID);

public sealed class ReplayPlayer : IService
    void Start(string replayFilePath);
    void Tick(float deltaTime);

// Events (structs, IEvent, ids and copied values only):
NetworkObjectSpawnedEvent(int networkID, int typeID, int ownerClientID)
NetworkObjectDespawnedEvent(int networkID)
ConnectionStateChangedEvent(int state, int reason)
HandshakeRejectedEvent(int reason)
SessionPhaseChangedEvent(int phase)
MatchWinnerDeclaredEvent(int winnerClientID, int reason)
PeerTimedOutEvent(int clientID)
ChatMessagePublishedEvent(int senderClientID, string senderName, string text)
ReplayFinishedEvent()
```

`NetworkStartSettings`: `TransportKind transport, string address, int port, string playerName, NetworkAuthorityMode authority, HandshakePurpose purpose, int matchID`.

---

## 8. Schedule and budget

### 8.1 Stages (Day 1 = Fri 27/11, Day 21 = Thu 17/12)

| Stage | Days | Ian | Claude (parallel) | Exit criteria |
|---|---|---|---|---|
| **S0 Setup & spikes** [4 h] | D1 Fri 27/11 | §14 answers; private repo (§12.1); Steam login on both PCs; run the spikes | Repo hygiene + `Final.sln` + ProjectReferences; `Docs/` + new `CLAUDE.md`; ToolBox upgrade proposal (EventBus, ConcurrentPool, `ParallelConfig`); CSV Blueprint port; `SteamSpike` (console GameServer + client, online **and** offline) + Unity editor Steam init; Harmony prefix in a dedicated-server build | Clean clone builds; Steam spike passes on both PCs; Harmony prefix fires in a server build |
| **S1 Transport, peers, delivery, pipeline** [20 h] | D2–D5 Sat 28/11–Tue 1/12 | Steps 1, 3 (interface + factory), 5, 6, 7, 11 of §8.4 | Steps 2, 3 (`UdpTransport`), 4 (CRC), 8, 9, 10; SyncLab harness + `LossyTransport`; Unity restructure (asmdefs, deletions, `Main.unity`, `Gameplay` skeleton); offline FPS on the stub (arena, NavMesh, motor, camera, weapons, power-up, buff, HUD); data tables | SyncLab `delivery`, `primitives`, `handshake`, `timeouts`, `disconnect`, `redirect` pass; offline FPS satisfies G1–G10 |
| **S2 Encryption & relay stage** [4 h] | D6 Wed 2/12 | Step 13 (relay forwarding); review step 12 | Step 12 (encryption per connection); matchmaker v2 skeleton; relay split; `BuildTools` for 4 builds; `package-release.ps1`; self-contained publish | `primitives --encrypted` and `relay-basic` pass; matchmaker launches the right exe per queue |
| **S3 Sync graph, authority, factory** [24 h] | D7–D11 Thu 3/12–Mon 7/12 | Steps 14, 17–24; step 25 gate on D11 | Steps 15, 16; SyncLab `shapes-*`, `late-join`, `factory`; `NetworkViewFactory`, `NetworkObjectView`, `PrefabsRegistryView`; menu/HUD/chat/end views; `SteamTransport` | **Vertical slice (Mon 7/12):** server authority over UDP, two Unity clients, spawn and move through the real sync for 5 min without desync |
| **S4 RPC, session, chat** [12 h] | D12–D13 Tue 8/12–Wed 9/12 | Steps 26–29; rules for 30–31 | Steps 30, 31, 32 (`ReplayRecorder`, `ReplayFile`, `ReplayPlayer`); controllers on `IsLocalAuthority`; Unity server bootstrap; chat/ban/disconnect screens | SyncLab `rpc`, `relay`, `session`, `chat`, `replay` pass |
| **S5 Mandatory integration** [10 h] | D14–D15 Thu 10/12–Fri 11/12 | Test the 4 combos on 2 PCs, triage | Fix list | §10.3 mandatory rows green ×4 combos; Release `v0.9-mandatory` |
| **S6 Optionals** [5 h + reviews] | D16–D19 Sat 12/12–Tue 15/12 | O3 rules; review O1–O6 | D16 O1 + O2; D17 O3; D18 O4 + O5; D19 O5 + O6 | Each optional's §10 rows green, else cut |
| **S7 Freeze & defence** [8 h] | D20–D21 Wed 16/12–Thu 17/12 | §13 drill; rehearsal on 2–3 PCs | `/style-pass`, dead code, PDF committed, Release `v1.0`, clean-machine check | Release `v1.0` from a clean PC runs end-to-end |

Plus **14 h of guided walkthroughs**: ~40 min every day Ian reads aloud what Claude produced since the last session (defence practice and review in one).

### 8.2 Budget (Ian-hours)

| Bucket | Hours |
|---|---|
| S0 4 · S1 20 · S2 4 · S3 24 · S4 12 · S5 10 · S6 5 · S7 8 | 87 |
| Daily walkthroughs of Claude's output | 14 |
| **Total** | **≈ 101** |

Available: 84–126 h. The same scope with Ian writing everything was estimated at 148–168 h, which is why the mechanical parts moved to Claude. Mandatory scope ≈ 90 h; optionals are the buffer.

**Cut lines in order:** (1) free: RPCs on roots only, no static RPCs, dictionary keys limited to primitive/enum/string/struct, sequential diff — already in this plan; (2) optionals from the end: O6 → O5 → O4 → O3; (3) if S3 slips more than a day, Claude drafts O3's session work and Ian keeps 1 h for its rules. Never cut a mandatory row; never start an optional before `v0.9-mandatory`.

### 8.3 Claude track (Ian checks the last column)

| # | Stage | Task | Ian checks |
|---|---|---|---|
| C1 | S0 | Repo hygiene, `.gitignore` (track `*.sln`; ignore `bin/obj`, generated csproj/slnx, `Assets/ParrelSync`), `Final.sln`, ProjectReferences, console csproj settings (LangVersion 9, no implicit usings/nullable) | clean clone builds |
| C2 | S0 | `Docs/Final/*` from this plan; new project `CLAUDE.md` | reads it |
| C3 | S0 | ToolBox upgrade in BaseDLL (proposal) | diff review |
| C4 | S0 | CSV Blueprint API (`BlueprintRegistry`, `BlueprintBinder`, `BlueprintFieldsCache`, `[BlueprintParameter]`) | binds a sample table |
| C5 | S0 | `SteamSpike` + Unity Steam init; Harmony-in-server check | runs on both PCs |
| C6 | S1 | Core steps 2, 3 (UDP), 4, 8, 9, 10 (§8.4) | reviews each diff |
| C7 | S1 | SyncLab harness (in-process + two-process runner, PASS/FAIL) + `LossyTransport` | runs a scenario |
| C8 | S1 | Unity restructure; tables; models; rules; Unity controllers; views; editor tools for prefabs/UI; offline mode with a dummy opponent | M1–M6 offline |
| C9 | S2 | Core step 12; matchmaker v2; relay split; `BuildTools`; release script | pairing test with 3 clients |
| C10 | S3 | Core steps 15, 16; SyncLab shape suites; `NetworkViewFactory`; UI views; `SteamTransport` | `steam` suite on 2 PCs |
| C11 | S4 | Core steps 30–32; authority wiring; server bootstrap; chat/ban screens | M7, M20, M21 |
| C12 | S5 | Integration fixes | acceptance rows |
| C13 | S6 | O1, O2, O3 (matchmaker/UI), O4, O5, O6 | O-rows |
| C14 | S7 | `/style-pass`, cleanup, PDF, Release `v1.0` | final review |

### 8.4 Core checklist (Ian owns; "C" = Claude writes, Ian reviews)
Paths under `BaseDLL_Standalone/BaseDLL/Source/NetBanana/`. C = create, M = modify, D = delete.

| # | Step (owner) | Files | Done when |
|---|---|---|---|
| 1 | API contract + local-only stubs (I) | C `Factory/NetworkObjectAttribute`, `Factory/NetworkFactory` (stub), `Factory/Events/NetworkObject{Spawned,Despawned}Event`, `Authority/NetworkAuthority` (stub), `Authority/OwnerAuthorityAttribute`, `RPCMethods/RPCTarget`, `NetworkStartSettings`, `Transport/TransportKind`, `Handshake/HandshakePurpose`, `DisconnectReason`; M `RPCAttribute`; rename `NetworkedAttribute.cs` → `NetAttribute.cs` + `[AttributeUsage(Field)]` | `Shooter.Architecture` compiles against the Release DLL; offline prototype spawns through the stub |
| 2 | Delete illegal types (C) | D the §2.1 classes/handlers, `Entity/**`, `Utils/BitConverterExtensions`, `Messages/NetVector3`, `RPCArgumentSerializer`, `Reflection/Events/InvokeRPCEvent`; M `PacketType`, `NetworkService`, `BaseDLL.csproj` (no MathNet) | builds; no removed type name remains |
| 3 | Transport strategy (I: interface + factory; C: UDP) | C `Transport/ITransport`, `TransportEvent`, `TransportEventKind`, `TransportAttribute`, `TransportFactory`, `UdpTransport`; D `UdpConnection`, `Interfaces/IRecieveData` | `transport-echo`: 10k datagrams; killing client B does not stop C; a client started 5 s before its server connects |
| 4 | Packet format + checksum (I; C writes the CRC) | M `Packets/NetworkPacket` (`PacketType`/`PacketMetadata` to own files, `Serialize(bool includeChecksum)`, length check, new checksums, no crypto/logging/dead statics, `Tier` getter) | `packet-format`: 20 types round-trip; **100 %** single-bit flips and truncations → `CorruptedMessage` |
| 5 | Peers (I) | C `Connections/Peer`, `PeerRole`, `PeerRegistry`, `Connections/Events/Peer{Connected,Disconnected}Event`; D `Client/Client`, `Client/ClientManager`, `ServerManager` | in-process lookups by clientID and connectionID |
| 6 | Delivery channels (I) | C `Packets/Delivery/DeliveryChannel`, `DeliveryTier`, `ReceiveWindow`; D `Abstracts/MetadataHandler`, `Packets/Metadata/**`, `PacketRegistry`, `PacketMetadataHandler` | `delivery`, seeds 1–20, 20 % loss, 10 % dup, reorder 5, 10k msgs: invariants per tier, no stalls, empty pending after settling |
| 7 | Send/receive pipeline (I) | C `Packets/PacketSender`, `PacketReceiver`; M `IMessageHandler` → `Handle(IMessage, Peer)`; D `PacketHandler`, `PacketFactory` | `primitives` (2 processes, lossy, no encryption): 14 types × 5 tiers |
| 8 | Handshake v2 (C, I rules) | M `NetHandShake`, `NetHandshakeAcknowledge` (UTF-8 byte lengths), both handlers; C `Handshake/HandshakeProtocol`, `HandshakeRejectReason`, events | `handshake`: ids 0/1; duplicate name rejected with reason; completes under 50 % loss and when started before the server |
| 9 | Ping + timeouts (C) | M `NetPing`, `NetPong`, handlers; C `Ping/PingMonitor`, `ConnectionLostEvent`, `PeerTimedOutEvent` | `timeouts`: server event in 5.0–6.0 s, client in 3.0–4.0 s; RTT logged |
| 10 | Disconnects (C) | M `NetDisconnectNotify` (reason, text), `NetDisconnectTimeout`, handlers | `disconnect`: quit seen < 200 ms; ban kick delivered before close; abrupt drop broadcasts |
| 11 | `NetworkService` facade (I) | M `NetworkService` (§7 API, service order in `Init`, teardown in `Dispose`) | `redirect`: client → A, then B with a fresh transport; streams restart at 0; no handler runs twice |
| 12 | Encryption per connection (C) | M `Security/NetworkRandomRegistry` (fixed type list: primitives 201–214, then `RPC`, per-connection seed, IV on demand, cached `Aes`), `Messages/IMessage`; D `CreatedPacketTypeClassEvent` | `primitives --encrypted` under loss; tampered ciphertext dropped without exception |
| 13 | Relay forwarding (I) | C `Relay/RelayForwarder` | `relay-basic` (3 processes): 1k encrypted Important+Sortable ints A→B in order under loss; never double-encrypted |
| 14 | Flag resolution + promotion (I) | M `Reflection/Node`, `NetworkPacket.Tier` | table of 25 flag combinations → expected tier/encryption |
| 15 | `NetFieldsCache` (C) | C `SyncFields/NetFieldsCache`, `NetFieldKind`, the three exceptions | `validate`: base/derived duplicate names both fields; bad types throw; statics ignored; private base fields found |
| 16 | Paths + messages (C) | M `Node` (segment constants, fields + getters), `NetReplicate*` (`int[]` path, string byte length, −1 null); D `SetValueNodeEvent`, `StartRootEvent` | every message round-trips incl. reserved segments, null and non-ASCII strings |
| 17 | Push for values (I) | C `SyncFields/RootSnapshot`, `ReplicationMessage`; M `SnapshotTaker` (explicit roots, data rate, `ParallelConfig.For`) | `shapes-values`: primitives, enums, nested class/struct, null transitions, private base fields |
| 18 | Apply (I) | C `SyncFields/ReplicationBinder` (stack walk, create on demand, struct write-back, enums, hashes) | + struct in struct in array; field of a `List<struct>` element |
| 19 | Collections (I) | M `RootSnapshot`, `ReplicationBinder`; fold in and delete `NetArrayUtility` | `shapes-collections` incl. the A3.1 shrink/regrow under simulated cross-type reorder |
| 20 | Queue, Stack, Dictionary (I) | same files (temporary lists, rebuild once per pull, index entries) | `Queue<struct>` cycles; `Dictionary<string, List<struct>>` remove/re-add; `Dictionary<enum, int>`; Stack order preserved |
| 21 | Inbox + frame order (I) | C `SyncFields/ReplicationInbox`; M `NetworkService` Pull/Push | `shapes` (2 processes, lossy): equal after settling; pending roots apply after spawn or expire at 10 s |
| 22 | Full state, refresh, visibility (I) | M `SnapshotTaker` | `late-join` at 30 s ends equal; dropped last Sortable converges |
| 23 | Real `NetworkAuthority` (I) | M `Authority/NetworkAuthority` (modes, roles, restoring, `CanAcceptWrite`, `InvokingClientID`, write-as-request) | truth table: 2 modes × root kinds × senders × roles |
| 24 | Factory + registry (I) | C `Factory/NetworkObjectRegistry`, `NetworkObjectRecord` (all int, state last); M `NetworkFactory` | `factory`: 3 spawns in order with right types/owners under loss; never a half-filled record; despawn event |
| 25 | **Vertical slice gate** (I + C) | — | server authority over UDP, 2 Unity clients, 5 min, no desync |
| 26 | RPC scan + patch (I) | M `RPCMapper`; C `RPCHarmonyPatch` (static, §14 item 3), `RPCMethodInlinableException`, `UnsupportedRPCSignatureException`; D `RPCUtility` | bad signatures throw at `Init`; prefix fires in a server build |
| 27 | Sending RPCs (I) | M `RPCMapper` (run/forward/mirror, `callID`, flattening, marker last) | in-process: each argument shape → expected messages and count |
| 28 | Receiving RPCs (I) | C `RPCMethods/RPCInvocationAssembler` (replaced on 2026-12-11 by the `RPC` message: `NetRPC`, `RPCHandler`, `RPCCall`) | `rpc`: both targets × caller is/isn't authority × every shape; requester gets the mirror once; nested RPC inside a mirrored body is sent; spectator requests dropped |
| 29 | Relay routing by owner (I) | M `Relay/RelayForwarder` | `relay` (relay + 3 processes): spoofed write not delivered; request only to the owner; mirror to everyone |
| 30 | Session (C drafts, I rules) | C `Session/NetworkSession`, `SessionPeer`, `SessionPhase`, `SessionController`, events | `session`: Playing at 2 players; killed player loses in 5–6 s (or pauses with window 120); quit → immediate winner; spectator timeout ignored |
| 31 | Chat + bans (C) | C `Chat/NetworkChat`, `BannedTermsFilter`, `BanRegistry`, events | `chat` via auth server and via relay; banned term → kick + ban entry + not published |
| 32 | Recorder hooks (I hooks, C recorder/player) | C `Packets/Events/PacketSentEvent`, `PacketExecutedEvent`, `Replay/ReplayRecorder`, `ReplayFile`, `ReplayPlayer` | `replay`: playback reaches the same final state |
| 33 | Freeze (I) | remove stubs; project `CLAUDE.md` gains "never add a PacketType" (`RPC` was later added as an architectural type, approved by the teacher) | game compiles without stubs; API matches §7 |

---

## 9. Guidelines (Ian and every Claude session)

### 9.1 Precedence
1. The new repo's `CLAUDE.md` (rewritten in S0). 2. `~/.claude/CLAUDE.md` + `rules/csharp-style.md` + `rules/toolbox-architecture.md`. 3. The code already in the folder.

### 9.2 C# checklist
- C# 9 max; net8.0 console projects use `LangVersion 9.0`, `Nullable disable`, `ImplicitUsings disable` (HeadlessRunner settings).
- No comments (only `//TODO:`), no LINQ, no `var`, no target-typed `new()`, no `async`/`await`, no coroutines in logic, no extension methods, no `#region`/`partial`/`dynamic`, no bare `T`.
- No Helper/Utility/Manager/Extensions classes, no singletons beyond `ServiceProvider`. Allowed statics: `NetBananaConsole`, `TableNames`, `StringCast`, `ParallelConfig`, `RPCHarmonyPatch` (pending Ian's OK).
- camelCase fields without underscores, `UPPER_SNAKE_CASE` constants, `ID` in new names, `<value>By<Key>` dictionaries, `is/has/can` booleans, role suffixes; private field + expression-bodied getter; `sealed` by default; Allman braces; brace-less single-statement guards; braced loops.
- Events: structs implementing `IEvent`, camelCase fields, `Assign`/`Reset`, `<Subject><PastVerb>Event`, one file each in `Events/`, positional `Raise<>` args kept in sync, handlers `On<What>(in XEvent xEvent)`.
- Errors: broken data at startup → dedicated `sealed` exception naming the table/type/field; runtime → `NetBananaConsole.Error` + early return; no try/catch hiding failures.
- Existing public typos stay (`IsPersistance`, `TaskerScheduler`, `UnSubscribe`).

### 9.3 Architecture patterns
- One composition root per app (`Gameplay`, `MatchmakerApp`, `RelayServer`), constructor registers services in order, lifecycle one line per service, `Dispose` ends with `ClearAllNonPersistanceServices()`.
- Services via `private X X => ServiceProvider.Instance.GetService<X>();`, never cached or injected.
- Controllers: plain `IDisposable`; Request → Accepted/Rejected with a reason; **always `return` after Rejected**; owner/authority filter first.
- Reflection + attributes for discovery; scan once (only BaseDLL and the game assembly — scanning everything in Unity is slow and can throw `ReflectionTypeLoadException`), cache, validate, throw.
- Threading: the transport `ConcurrentQueue` is the only place threads meet; everything else runs on the main thread in §3's order; `ParallelConfig.For` for per-root diffs with no logging or events inside.
- Engine-free first: models and rules in `Shooter.Architecture`; Unity draws, reads input and runs physics.

### 9.4 Data
Tables, not literals (§5.7); paths computed on the View/app side. KuznickiToolbox Blueprints read `.xlsx` through NPOI and 16 other third-party DLLs — port the same API to CSV (one file per table in `StreamingAssets/Blueprints/` and `Data/Blueprints/` next to console exes, loaded from `AppContext.BaseDirectory`), and fix the `BlueprintFieldsCache.GetFields` base-type quirk while porting. Replays with `BinaryWriter`/`BinaryReader`.

### 9.5 Console apps
HeadlessRunner template: `using (X app = new X(arguments)) { app.Run(); }`, an `…Arguments` class of `--flag value` pairs with `const` flags and `DEFAULT_*` values, `Console.CancelKeyPress` → `volatile bool isStopRequested`, a console view on `Console{Log,Warning,Error}Event`, `Stopwatch` delta, self-contained publish.

### 9.6 Unity
Never hand-edit `.unity`/`.prefab`/`.asset`/`.meta` or generated project files; Claude writes editor menu tools (precedent: TP2 `Editor/UiFactory.cs`) or `[SerializeField]` code plus a wiring list. Prefabs through `PrefabsRegistryView` from a table; scene UI via `[SerializeField]`. HUD with `TMP_Text.SetText("Ammo {0}", ammo)`; chat log as one `TMP_Text` in a bottom-sticking `ScrollRect` (TP2 patterns). Input through `InputSystem_Actions` `Player` map. Mono stripping disabled or `link.xml`.

### 9.7 Networking rules (enforced in reviews)
- **Never add a `PacketType`** beyond the architectural ones (now including `RPC`) and the 14 primitives. Gameplay data moves only through `[Net]` and `[RPC]`.
- Only models are synced; RPCs only on root types; every RPC is `void` with `NoInlining` and validates on the authority using `InvokingClientID`.
- Sortable (unreliable) only for continuously rewritten values; one-shot values Important or stronger; never assume atomicity across fields.
- Events carry ids and copied values; authority questions go through `NetworkAuthority` only.

### 9.8 Process
- Contract first (§7), then parallel tracks; Ian owns the core classes listed in §8.4; Claude edits the core only on steps marked C or when asked.
- Daily 40-minute walkthrough of Claude's new code, read aloud by Ian (defence practice) + `/style-pass`.
- BaseDLL change → Release build → `deploy-basedll.bat` (Release only) → Unity reimport; console apps use ProjectReferences.
- Networking bugs are reproduced in SyncLab before touching Unity.
- Commits only when Ian asks; subject style per §14 item 10; attribution per §14 item 12.
- Claude states what it compiled/ran and what it could not verify (two PCs, Steam accounts).

---

## 10. Verification and acceptance

### 10.1 SyncLab (`BaseDLL_Standalone/SyncLab`, net8.0 console)
`ServiceProvider` is process-wide, so two `NetworkService` peers cannot share a process; the pure classes can.

| Kind | Suites |
|---|---|
| In-process (pure classes, hundreds of seeded cases in seconds) | `packet-format`, `delivery`, `flags`, `validate`, `shapes-values`, `shapes-collections`, `rpc-encode` |
| Two/three processes (sockets, timing, relay) | `transport-echo`, `primitives` (± `--encrypted`), `handshake`, `timeouts`, `disconnect`, `redirect`, `relay-basic`, `relay`, `shapes`, `late-join`, `factory`, `rpc`, `session`, `chat`, `replay`, `steam` (two PCs) |

`rpc` also runs against a **Release** build calling RPCs from tiny methods (inlining check).

### 10.2 Unity local loop
Two client builds on one PC (ParrelSync stays out of the graded repo); matchmaker + spawned servers on the same PC; `runInBackground` already on.

### 10.3 Acceptance checklist (2 PCs × 4 combos: Auth-UDP, Auth-Steam, Relay-UDP, Relay-Steam)

| # | Check | Demo |
|---|---|---|
| M1 | Two capsule FPS players, 300 HP, speed 15, jump 5 | HUD + table on screen |
| M2 | Pistol 12/0.4/20, rifle 2/1.5/70, selectable | fire both, count ammo, cadence |
| M3 | Closed map with covers | walk it |
| M4 | Power-up random reachable at start; respawn 30–45 s; +50 % for 10 s | two restarts → different points; buff timer; tall cover only while buffed |
| M5 | Switch only grounded; reload only airborne | try both, see toasts |
| M6 | First kill wins | end screen on both |
| M7 | Chat | both ways |
| M8 | Handshake, Ping, voluntary, abrupt disconnect messages | server log lines per type |
| M9 | Important/Sortable/Discardable/Encrypted/Critical | SyncLab `primitives` live with loss |
| M10 | Matchmaker handshake carries UDP-or-Steam; never mixes authority/transport | 3 clients: two match, one doesn't |
| M11 | Checksum | `LossyTransport` corrupts bytes → "Corrupted packet received and declined" every time |
| M12 | Client drops after 3 s without server ping | kill the server |
| M13 | Server drops player after 5 s; other wins | kill one client (window 0) |
| M14 | One message per fundamental type | the 14 types + `shapes` |
| M15 | MVC; factory creates model + view (chat/session included) | walk `NetworkFactory` → `NetworkViewFactory` |
| M16 | `[Net]` on all shapes/visibilities/base classes | `shapes` |
| M17 | `[RPC]` via Harmony with params and flags | `rpc` + chat + damage |
| M18 | Only root nodes referenced; hash registry | roots dictionary, `Node` hash |
| M19 | Same client build picks Steam or UDP; strategy | join a UDP match, then a Steam match |
| M20 | Replay download + load | end screen → Download → Watch |
| M21 | Banned term → kicked, notified, cannot join again | ban screen → queue again → rejected |
| O1–O6 | TCP without checksum; PDF in repo; reconnect + pause + notice; spectator list + transport; chat files; DB replays + terms | one scripted step each |

---

## 11. Risks and mitigations

| Risk | Mitigation |
|---|---|
| Sync graph v2 overruns (biggest item) | in-process suites first; values before collections; vertical slice gate D11; cut lines §8.2 |
| Cross-type reordering / stalled ordered streams corrupt replicas | one ordered sequence per connection, structural promotion, retry until ack or close (§4.4) |
| Checksum blind | step 4 before any rehearsal |
| Harmony cannot patch inlined methods | `NoInlining` required and validated; Release-build `rpc` suite |
| Steam IP connections refused without backend certs / exam LAN offline | S0 spike online and offline; `IP_AllowWithoutAuth = 2` both ends; Steam logged in on both client PCs before the exam |
| Wrong/duplicate Steamworks.NET binary | one official standalone x64 build everywhere |
| Steam server DLLs missing on a PC without Steam | ship `steamclient64.dll`, `tier0_s64.dll`, `vstdlib_s64.dll` |
| Firewall prompts; SmartScreen / Mark-of-the-Web on downloaded zips | run every exe once the day before; `Unblock-File` the zips before extracting |
| Lab Wi-Fi isolation or no Steam on lab PCs | bring your own PCs and a switch |
| No .NET 8 runtime on demo PCs | self-contained publish |
| Unity server boots slowly; client socket dies on resets | reset fix in client sockets; 30 s connect retries with "Starting server…" |
| Unity stripping removes reflected methods | Mono stripping disabled or `link.xml` |
| Events raised from worker threads | nothing raised or logged inside parallel code |
| Remote capsules stale at hitscan | `Physics.SyncTransforms()` before raycasts |
| Stack rebuilt reversed | push in reverse; covered by step 20 |
| Claude cannot author scenes/prefabs | single `Main.unity`, runtime arena, editor builder tools, wiring list (~3 h Ian) |
| NPOI (third-party) via Blueprints | CSV port (§9.4) |
| MP3 runtime decoding | 15-min spike before O5 |
| LiteDB shared mode | direct short-lived connections |
| Repo access/authorship rules | §12.1 + §14 item 12 before the first push |
| Review time eats week 3 | daily 40-min walkthroughs budgeted (14 h) |

---

## 12. Repository, release, demo day

### 12.1 New private repository
1. Create an empty **private** repo (suggested `Multiplayer-Final-2026`), no collaborators; limit GitHub Apps to selected repositories (an app with "all repositories" access is someone else with access).
2. **Correction (2026-11-30): do not use the flow below.** The branch `final` was never pushed, so a copy made from GitHub would leave out all of the final's work. From the local repository instead: `git remote add exam <new-url>` → `git push exam final:main` → `git push exam P1 P2 v0.9-mandatory`. Never push `final` to `origin` (the parciales repo). The original flow was: `git clone --bare https://github.com/ianco99/Multiplayer-2026.git` → `cd Multiplayer-2026.git` → `git push --mirror <new-url>` (keeps history and tags; `--mirror` clones break on hidden `refs/pull/*`; the largest blob in history is 35 MB, under GitHub's limit).
3. First commits: hygiene (§2.8), ParrelSync and `com.unity.multiplayer.center` out, `Final.sln`, `Docs/`, new `CLAUDE.md`.

### 12.2 Release assets (named after the PDF list)
| Asset | Contents |
|---|---|
| `1-LibreriaBase.zip` | `BaseDLL.dll`, `0Harmony.dll`, `Steamworks.NET.dll`, `steam_api64.dll` |
| `2-Matchmaker.zip` | self-contained `Matchmaker.exe`, `Data/` (`Blueprints/*.csv`, `BannedTerms.txt`, `BannedUsers.txt`, `NetBanana.db` with O6), `Servers/` holding assets 3–6 |
| `3-ServidorAutoritativoUDP.zip` | Unity dedicated server (UDP config) |
| `4-ServidorNoAutoritativoUDP.zip` | `RelayServer.Udp.exe` |
| `5-ServidorAutoritativoSteam.zip` | Unity dedicated server (Steam config) + `steam_appid.txt` + Steam server DLLs |
| `6-ServidorNoAutoritativoSteam.zip` | `RelayServer.Steam.exe` + Steam DLLs + `steam_appid.txt` |
| `7-ClienteAutoritativo.zip` | Unity client, client-authority config, `steam_appid.txt` |
| `8-ClienteNoAutoritativo.zip` | Unity client, server-authority config, `steam_appid.txt` |
| `NetBanana-UserGuide.pdf` | also committed under `Docs/` |

`gh` is not installed: create releases on github.com or `winget install GitHub.cli`.

### 12.3 Demo day
- Day before: download the release on the demo PCs, `Unblock-File`, run every exe once (firewall), log Steam in on both client PCs, note IPv4s.
- PC A: matchmaker (+ spawned servers); PC B/C: clients.
- Script: Auth-UDP → chat + banned word → replay download/watch; Relay-Steam → power-up, weapon rules, kill; kill a client (window 0, then 120 for O3); kill the server; TCP matchmaker; spectator; chat image/mp3; DB replay browser.
- Keep SyncLab ready (tiers under loss, checksum rejection, shape suite).

---

## 13. Defence preparation

| Question | Answer lives in |
|---|---|
| How do you detect a change? | leaf hash vs stored hash in `RootSnapshot` (§4.5) |
| What does reflection reference? | only roots; everything else is walked from cached `FieldInfo`s; temporary lists die each pull |
| What is in a primitive message header? | the path: root id + field/element ids + reserved segments |
| How are resizes, nulls and array shapes sent? | `COUNT`, `NULL`, `DIMENSION`, always on the ordered channel — and why (A3.1) |
| Struct inside a list updated remotely? | write-back stack in `ReplicationBinder` |
| Parent and leaf flags differ? | OR along the path, priority table, structural promotion |
| What do the five tiers mean exactly? | §4.4 table: three channels per connection; retry until ack or close |
| RPC without an RPC message type? | first: arguments as primitive messages under `RPC_SEGMENT` + invoke marker with the count; since 2026-12-11 (the teacher's answer): `RPC` is an architectural message, one packet per call with path, caller and type-tagged arguments |
| What does Harmony do? | prefix: run, forward or mirror; invocation token for re-entry |
| Server vs client authority in code? | `NetworkAuthority` only; controllers per local-authority root; same game code everywhere |
| Who spawns and how do others learn? | registry root (all-int records, state last) → factory → `NetworkObjectSpawnedEvent` → `NetworkViewFactory` |
| Where is the strategy pattern? | `ITransport` + `[Transport]` discovery; transport from the matchmaker's answer |
| How is the relay non-authoritative? | hosts framework roots only; routes game messages by owner; never runs game code |
| Per hop vs end-to-end? | sequences, acks, ordering, encryption per connection; `clientId` author end-to-end |
| How does the replay work? | recorders on clients and servers; `ReplayPlayer` re-applies writes and mirrors only |
| How is a ban permanent? | `BanRegistry` (file/DB) checked by the matchmaker at handshake |
| Is the encryption secure? | obfuscation as taught: per-connection seed sent in clear in the handshake |
| Known limits? | hash collisions; a lost last Simple or Sortable update stays until the value changes again |

---

## 14. Open questions for Ian (silence = **bold** default)

1. Repo name and history (**duplicate with history**, §12.1).
2. Folder names (**keep `BaseDLL_Standalone`, `Matchmaker`, `Multijugador-2026`; rename `Server/` → `RelayServer/`**).
3. One static class for Harmony patch methods, `RPCHarmonyPatch`, only forwarding to `RPCMapper` (**yes**).
4. New checksum: bitwise CRC-32 + rotate-xor, "no arithmetic except loop counters" (**yes**).
5. Chat chunk: 96 raw bytes = 128 Base64 chars (**yes**), with a 64-byte setting ready.
6. Drop Parcial 1's AFK 30 s rule (**drop**).
7. Ban identity (**name; also SteamID on Steam**).
8. DB (**LiteDB, direct connections**) or hosted.
9. Blueprints (**CSV port**) or `.xlsx` + NPOI.
10. Commit subjects (**plain, global rule**) or the old `feat:` prefix.
11. One Unity scene with a runtime arena (**yes**).
12. **AI attribution:** the exam requires a repo "de su autoría". Check whether AI-assisted code is allowed in this course, and decide whether commits carry the `Co-Authored-By: Claude` trailer (Claude Code adds it by default unless you say otherwise).
13. ParrelSync (third-party editor tool): **keep it out of the graded repo** (git-ignored; local only) or delete it.
14. Steam inside BaseDLL as one base DLL (**yes**, per PDF wording) or a separate `NetBanana.Steam.dll`.
15. Drop packet pooling (**yes**; the struct pool saves nothing).

---

## 15. Documents created in S0 (kept current)

| File | Content |
|---|---|
| `CLAUDE.md` | layout, build/deploy commands, SyncLab, "never add a PacketType" (architectural + `RPC` + 14 primitives), ownership split |
| `Docs/Final/00-Overview.md` | §0–1 with a live status column |
| `Docs/Final/01-Framework-Audit.md` | §2 with fix status per bug |
| `Docs/Final/02-Architecture.md` | §3–4, §7 |
| `Docs/Final/03-Game-Design.md` | §5 |
| `Docs/Final/04-Optionals.md` | §6 |
| `Docs/Final/05-Schedule.md` | §8 + daily log of hours spent vs estimated |
| `Docs/Final/06-Guidelines.md` | §9 |
| `Docs/Final/07-Verification.md` | §10 with results per combo |
| `Docs/Final/08-Release-Demo-Defence.md` | §11–13 |
| `Docs/Framework/*.md` → `Docs/NetBanana-UserGuide.pdf` | O2 |

---

## 16. External references checked

- Steamworks.NET installation/standalone: https://steamworks.github.io/installation · https://github.com/rlabrecque/Steamworks.NET/blob/master/com.rlabrecque.steamworks.net/README.md · DLL mix-up issue https://www.Github.com/rlabrecque/Steamworks.NET/issues/574 · community package (not used) https://www.nuget.org/packages/Steamworks.NET.AnyCPU/
- Steam networking: https://partner.steamgames.com/doc/api/ISteamNetworkingSockets · https://partner.steamgames.com/doc/api/steamnetworkingtypes · AllowWithoutAuth discussion https://www.github.com/ValveSoftware/GameNetworkingSockets/issues/259
- Unity audio: https://docs.unity3d.com/ScriptReference/AudioType.html · https://docs.unity3d.com/ScriptReference/Networking.UnityWebRequestMultimedia.GetAudioClip.html · MP3 length issue https://discussions.unity.com/t/audioclip-length-is-incorrect-when-loading-from-webrequest-getaudioclip/834321
- Harmony: https://github.com/pardeike/Harmony/wiki/Patching · JIT no-inline reasons https://learn.microsoft.com/id-id/archive/blogs/clrcodegeneration/jit-etw-inlining-event-fail-reasons
- LiteDB: https://www.litedb.org/docs/connection-string/ · https://github.com/mbdavid/LiteDB/wiki/Concurrency · Unity shared-mode failure https://discourse.snowplow.io/t/snowplow-unity-tracker-0-6-1-error/8296 · https://www.nuget.org/packages/LiteDB/5.0.12

---

## 17. Answers to `Reply.txt` (2026-11-28) — these override earlier sections where they differ

### Decisions taken (Q&A 2026-11-28)
- Claude implements **everything**, including the core; Ian reviews and studies it afterwards. Every subsystem gets an explanation file in `Docs/Final/Explained/` written for the defence.
- Work on local branch **`final`** (from `main`), commit per milestone, plain subjects, **no `Co-Authored-By` trailer**, never push.
- Spectator (O4) follows the **PDF list** flow.
- Client flow state lives in **persistent services** (`IsPersistance => true`), e.g. `ClientSession`, read by menu, connection and match classes.
- ParrelSync and `com.unity.multiplayer.center` stay (not shipped).
- **Separate scenes:** `Menu` and one scene per map (`Arena`); the map id travels as matchmaker data (ticket field `mapID` → scene name from the `Maps` table) and as a server launch arg.
- Framework session is **generic**: phases and end reasons are plain `int`s defined by the game (`ShooterPhases`, `ShooterEndReasons` constants); nothing power-up related in BaseDLL.
- **Criticals are saved and never deleted** (kept per connection; that is the README decision and it stays).
- When Important and Simple are both set, **Important wins** (tier resolution order fixed; Simple is no longer tested first).
- Static roots are registered in an **explicit, fixed order** in each composition root (like `Gameplay.RegisterSystems` in IA-P2); dynamically spawned objects get ids from the **`NetworkRegistry`** (renamed from `NetworkObjectRegistry`).
- `[Net]` and `[RPC]` ids are **`uint`**. Path segments are `uint`; reserved markers sit at the top of the range: `COUNT = uint.MaxValue`, `NULL = uint.MaxValue − 1`, `DIMENSION = uint.MaxValue − 2`; root ids and network ids are `uint` too.
- **Circular / shared references throw** at scan time (`CircularNetworkReferenceException`) and are logged-and-skipped if they appear at runtime.
- `CorruptedMessage` is deleted: deserialization becomes `bool TryDeserialize(byte[] data, out NetworkPacket packet)`.
- Packet layout keeps its structure and gains an **`isEncrypted` byte at position 0**: `[isEncrypted][type][metadata][packetId][clientId][payload][checksum1][checksum2]`; the `Encrypted` metadata flag still drives the sender, the first byte tells the receiver before anything else is parsed.
- Delivery naming uses the class words: **Simple stream**, **Important stream**, **Important-Sortable stream** (no "reliable/unreliable" in code or docs).
- No NavMesh agents. NavMesh is only queried (`SamplePosition`, `CalculatePath`) to prove a power-up point is reachable; locomotion is the CharacterController.
- Replay = **store every message, then send them again**: the recorder stores messages; the player re-injects them into the receive pipeline at their recorded times.

### Explanations requested

**F2 — Delivery streams.** Each connection (`Peer`) owns one `DeliveryChannel` with three independent packet-id counters, one per stream. *Simple stream* (Simple, Sortable): sent once; Simple executes always; Sortable executes only if newer than the last one applied to the same sync path. *Important stream* (Important): the sender keeps the packet and resends it every `2 × RTT` until the ack arrives; the receiver acks every copy and executes each id once. *Important-Sortable stream* (Important+Sortable, Critical): like Important, but the receiver executes strictly in id order, holding later ids until the missing one arrives. Critical = Important-Sortable + sent immediately (not at the sync tick) + saved forever. Ids are per stream and per connection, so a message to client A never leaves a gap in client B's stream (the stall from `TEST_ANALYSIS_SpawnRequest_Drop.md`). If an Important packet is not acked for `Important Give Up Seconds`, the connection is considered dead and closed through the abrupt-disconnect path; a message is never silently dropped while the connection lives.

**F5 — Checksum.** Keep two checksums and Ian's bitwise style, but make each byte position matter. Checksum 1: bitwise CRC-32 (for each bit: shift right, and xor with the polynomial when the low bit is 1). Checksum 2: rotate-left-5 then xor each byte. Checksum 1 covers `[isEncrypted … payload]`, checksum 2 covers the same plus checksum 1 (as today). CRC-32 catches every single-bit error; the test proves 100 % rejection of single-bit flips.

**F10 — NetworkRegistry.** Yes. `NetworkRegistry` is a synced root (id 0) holding one record per spawned object (`networkID`, `typeID`, `ownerClientID`, `state`); the factory reads it to create models and views on every peer.

**F12 — RPCs.** `[RPC(id, RPCTarget, flags)]` on void methods of root models. Harmony patches each with a *prefix* that decides: run here and mirror to everyone, run here only, or forward to the authority and skip the local body. A call travels as one architectural `RPC` message: the path `[root, rpcID]`, a call id, the calling client, whether it is a request or a mirror, and each argument with its type tag. The receiver checks the caller and the authority and calls the method by reflection.

**F13 — Flags.** Every `[Net]`/`[RPC]` carries `PacketMetadata` flags. A leaf's effective flags = OR of its own flags and every ancestor's flags (class notes). The strongest tier wins (Critical > Important+Sortable > Important > Sortable > Simple); Encrypted is kept if anyone set it. Count/null/dimension messages always ride the Important-Sortable stream because a resize must never overtake the elements it governs.

**F18 — Replay.** Exactly Ian's idea: `ReplayRecorder` stores every message sent and executed with its time; `ReplayPlayer` sends them again into the local receive pipeline in the same order and timing. Only two filters: requests are not re-sent (the authority's mirror already contains the effect, so chat/damage don't double) and architectural messages (ping, handshake) are skipped.

**F19 — Banned terms.** Yes, a file: `Data/BannedTerms.txt`, one term per line, loaded by the server at start (path in launch args). With O6 the same terms also live in the DB.

**O1 — Checksum on TCP.** The PDF says matchmaker traffic over TCP "ya no implementa algoritmos de checksum": `TcpTransport.RequiresIntegrityCheck` is false and `NetworkPacket` is serialized without the two checksums on that connection. Game servers stay on UDP/Steam with checksums.

**O3 — Reconnect.** Agreed: reconnect window (120 s, game paused, opponent notified) + a snapshot of the important sync vars: on reconnect the authority pushes every Important/Critical leaf of every root to the returning client.

**O5 — Files in chat.** The sender splits the file into 96-byte pieces, each encoded as a 128-character Base64 string (≤ 128 bytes of file data per message). It calls `NetworkChat.SubmitFile(transferID, fileName, totalBytes, chunkCount)` once and `SubmitFileChunk(transferID, chunkIndex, base64Chunk)` per piece, Important+Sortable. The server reassembles, then republishes to everyone with `PublishFile`/`PublishFileChunk`. When a client has all chunks: png/jpg → texture in the chat; mp3 → audio clip with a play button; any file → Download button.

**O6 — Database.** LiteDB is a single DLL embedded NoSQL database (one file, no server process). The matchmaker PC holds `Data/NetBanana.db` with `bannedTerms`, `bannedUsers` and the replay files. Servers open it for a moment at start (read banned terms) and at the end (store their replay). Clients never touch the file: they ask the matchmaker for the replay list and the matchmaker sends the chosen file in chunks.

**2.2 #10 / #11** — applied (decisions above).

**2.3 #2 (key order)** — a bug: keys are generated in the order message classes happen to be constructed; two peers that construct them in a different order derive different keys and cannot decrypt. Fix: a fixed list of the 20 legal types. **#4 (same keys)** — partly a feature (a shared seed is how both ends agree), but every client receiving the same keys and a seed of only 1000 possible values (`DateTime.UtcNow.Millisecond`) means one client can decrypt another's traffic. Fix: one full-range random seed per connection, sent in that connection's handshake. **#5 (IV memo)** — `generatedIvs` stores one IV per packet id forever; a 10-minute match adds tens of thousands of entries. Fix: compute the IV when needed from (key, stream, packetId) instead of remembering all of them.

**2.4 #6** — applied (explicit registration order for static roots, `NetworkRegistry` ids for spawned ones). **#8** — circular references throw at scan. **#10 (RPC lookup)** — RPCs live only on root models, and the RPC system keeps a `networkIDByModel` dictionary (filled when the factory registers a root) so finding the root of `this` is one lookup instead of a graph search.

**2.5 (RPC fix)** — the F12 design: prefix instead of postfix, primitives instead of `RPCInvoke`, targets (Authority/Everyone) so clients can send requests to a server-owned object, invocation token instead of the global suppress flag.

**2.6 #1 (IPEndPoint everywhere)** — transports assign an `int connectionID` per remote end (UDP maps `IPEndPoint → id`, Steam maps the connection handle → id) and everything above the transport uses `Peer`/connectionID only. **#2 (god class)** — `NetworkService` becomes a thin facade; its jobs move to `PeerRegistry`, `HandshakeProtocol`, `PingMonitor`, `PacketSender`, `PacketReceiver`, `DeliveryChannel`, `SnapshotTaker`, `RPCMapper` (§4.2 table).

**3 — Overview terms.**
- *Push via sync vars:* yes — state is never "sent" explicitly; the snapshot diff finds changed `[Net]` fields and sends them.
- *Roots:* the top objects of each synced class graph (a `PlayerModel`, the `NetworkSession` …). The sync system only holds references to roots; everything else is reached by walking fields from them. Each root has a `uint` id that is the first segment of every path.
- *Root snapshot diff* (`RootSnapshot`): walks a root's fields, compares each leaf's current hash with the hash stored at the last send, and outputs one message per changed leaf (plus count/null messages for collections and references).
- *Replication inbox* (`ReplicationInbox`): the received primitive messages waiting for the next pull, in arrival order.
- *Replication binder* (`ReplicationBinder`): applies one message: follows the path from the root, creates missing objects/collections, writes the value, writes structs back to their parents, updates the stored hash so the value is not echoed.
- *RPC message* (`NetRPC`, `PacketType.RPC`): one `[RPC]` call — path `[root, rpcID]`, call id, caller, request or mirror, type-tagged arguments.
- *Game MVC:* Model = engine-free classes with `[Net]` fields (`PlayerModel`); Controller = engine-free rule classes (`WeaponControllerArchitecture`) plus Unity classes that need physics/input (`PlayerMotorControllerView`); View = Unity MonoBehaviours that only draw the model (`PlayerView`). Only models are synced; both model and view are created by the network factory.

**4.2 — `NetFieldsCache`.** Reads the `[Net]` fields of a type once (own and base classes, any visibility), checks ids are unique and types supported, and stores the `FieldInfo`s so the diff never calls reflection lookups per frame. **`NetworkAuthority` table** — one service answering "may this peer change root R?" and "may I accept this write from sender S?": server-authority match → the server owns all roots except input roots (owner); client-authority match → the client that spawned a root owns it, the relay owns the framework roots; spectators and replay viewers own nothing.

**4.3 — `LossyTransport`** is a test-only wrapper around a real transport that randomly drops, duplicates, reorders or corrupts packets, to prove each delivery stream and the checksum behave as claimed. **SyncLab** is a small console program (test lab) that runs scenarios against BaseDLL — some inside one process, some as two or three processes talking over UDP — and prints PASS/FAIL. It replaces the missing test suite and is a good live demo at the defence.

**4.5** — `uint` ids: yes (decision above). Circular references: throw (decision above).

**4.9** — applied: session holds `int phase`, `int endReason`, `uint winnerClientID` etc. with values defined by the game; the framework only knows `WaitingForPlayers`, `Playing`, `Ended` as reserved values.

**5.2 — Why is the power-up its own model?** It is a separate networked object: it is spawned and positioned on its own, it has a different authority in client-authority matches (one client hosts it while each client owns only its player), and it respawns. As its own root it gets its own owner and its own RPC (`RequestPickup`). It could be a field inside a game-level `MatchModel` if Ian prefers fewer roots; the current choice keeps one root per thing with its own owner.

**5.4** — no NavMesh agents (decision above).

**5.6 / 5.10** — scenes and persistent services (decisions above).

---

## 18. Autonomous run (from 2026-11-28, ~18 h) — order of work and progress tracking

Progress is logged in **`PROGRESS.md`** at the repo root: a milestone table with ✅/🟡/⬜ plus a timestamped one-line log, updated after every milestone; each milestone ends with a commit on `final`.

| # | Milestone | Verification |
|---|---|---|
| M0 | Branch `final`; `PROGRESS.md`; repo hygiene (`.gitignore`, untrack `bin/` + zip + stale csproj, root `Final.sln`, console csproj settings); `Docs/Final/` split; new `CLAUDE.md` | `dotnet build Final.sln` |
| M1 | BaseDLL transport + packet layer: `ITransport`, `UdpTransport` (reset fix), `TcpTransport`, packet with `isEncrypted` byte + CRC checksums + `TryDeserialize`, `Peer`/`PeerRegistry`, `DeliveryChannel` (3 streams, criticals saved), `PacketSender`/`PacketReceiver`, encryption per connection, handshake v2, `PingMonitor`, disconnects; illegal types deleted; ToolBox `EventBus`/`ConcurrentPool` upgrade | SyncLab: packet-format, delivery (lossy), primitives, handshake, timeouts |
| M2 | Sync graph v2: `NetFieldsCache`, uint paths + markers, `RootSnapshot`, `ReplicationBinder`, collections incl. Queue/Stack/Dictionary/N-dim, struct write-back, `ReplicationInbox`, explicit root order, `NetworkRegistry` + `NetworkFactory`, `NetworkAuthority`, full-state push | SyncLab: shapes in-process + over UDP |
| M3 | RPC v2 (prefix, targets, assembler, token), `NetworkSession` (generic), `NetworkChat` + `BannedTermsFilter` + `BanRegistry`, `ReplayRecorder`/`ReplayFile`/`ReplayPlayer`, relay forwarding by owner | SyncLab: rpc, session, chat, relay, replay |
| M4 | Matchmaker v2 (tickets, queues by authority+transport, launch/close, spectator list, maps) + `RelayServer.Core/.Udp/.Steam` + CSV Blueprints | 3-process local run with stub servers |
| M5 | Steamworks.NET: fetch the official standalone release into `lib/` if reachable; `SteamTransport`. If the download fails, the code is written against the documented API and marked unverified | build only (Steam needs Ian's PCs) |
| M6 | Unity: asmdefs, old game removed, models/rules/controllers/views/UI code, `NetworkViewFactory`, editor tools that build scenes/prefabs/UI, `BuildTools`; Unity batch-mode compile and tool run if the editor is closed | Unity batch-mode compile log |
| M7 | `Docs/Final/Explained/*.md` per subsystem, updated acceptance checklist with what was verified and what needs Ian's two PCs | — |

Rules during the run: Ian's style rules (§9) apply to every file; nothing is reported as working unless it compiled or a SyncLab scenario passed; anything that needs Steam accounts, two PCs or the Unity editor GUI is listed in `PROGRESS.md` under "Needs Ian".
