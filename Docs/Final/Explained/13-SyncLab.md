# SyncLab — how to prove each feature

SyncLab (`BaseDLL_Standalone/SyncLab`) is a console test lab. It replaces the missing test suite and doubles as a live demo at the defence. Every check prints `PASS` or `FAIL` and a `SUMMARY` line.

Run from `BaseDLL_Standalone/SyncLab/bin/Debug/net8.0` after `dotnet build Final.sln`.

## In-process suites (seconds)

```
SyncLab.exe --mode unit                       all suites
SyncLab.exe --mode unit --suite packet-format checksum: every single-bit flip and truncation rejected
SyncLab.exe --mode unit --suite delivery --seed 7   streams under 20 % loss, 10 % duplicates, reordering
SyncLab.exe --mode unit --suite encryption --seed 7 IV catch-up (5 after 3), kept IVs, direction and seed separation, tampering, half-encrypted streams under the same loss
SyncLab.exe --mode unit --suite shapes --seed 13    every [Net] shape, A3.1 shrink/regrow, 300 random rounds
```

`shapes` runs the real path: `RootSnapshot.Diff` → `PrimitiveMessageRegistry.Encode` → bytes → `TryDecode` → `ReplicationBinder.Apply`, then compares sender and receiver field by field (`DeepComparer`).

## Network scenarios (two or three processes on one PC)

| What | Commands (each in its own console) |
|---|---|
| Server authority: handshake, registry spawn, encrypted field, Sortable float, request RPC, mirrored RPC, chat, banned term | `SyncLab.exe --mode server --port 15501` · `SyncLab.exe --mode client --suite net-basic --port 15501 --name Ana` |
| Same over TCP (no checksums) | add `--transport tcp` to both |
| Client authority through the relay | `SyncLab.exe --mode server --authority client --players 2 --port 15502` · `... --mode client --authority client --suite relay-owner --port 15502 --name Bob` · `... --suite relay-observer --name Cara` |
| Client timeout (3 s) | start a server and `--suite timeout-client`, then kill the server |
| Server timeout (5 s) + winner | `--players 2`, two `timeout-client` clients, kill one |
| Replay | `net-basic` writes `--replay <file>`; then `SyncLab.exe --mode replay --suite replay --replay <file>` |
| Client started before its server | start the client, start the server 7 s later |

## The real game without Unity (`--mode gameplay`)

`LabGameplayNode` runs `ShooterGameplay`, the same class the Unity client uses. It replaces only Unity's work: it moves the local player, chooses the power-up point and turns shots into hits. `LabGameplayRunner` contains the scenarios. Start a relay first, for example `RelayServer.Udp.exe --port 16500 --player-names "Dex,Hana" --reconnect-window 60 --match-end-grace 2`. Then run each client with `--mode gameplay --authority client --port 16500 --name Dex|Hana --suite ...`:

| What it proves | Suites |
|---|---|
| Cadence (tapping the same weapon, swapping), reload and switch rules, quick clicks, ×1.5 for 10 s, 30–45 s respawn, first kill wins | `rules` + `opponent` |
| Client-authority reconnect: no second player, same HP and ammo, buff and power-up timers resume | `drop` (kill it when it creates the marker file) + `hold`, then `return` |
| The buff freezes during a pause | `drop-plain` (kill it) + `hold-buffed` |
| The returning player quits or crashes during the restore | `drop-plain` (kill it) + `hold-stall`, then `return-quit` or `return-crash` |
| A spectator gets both players even when one answers late | `opponent` + `stall`, then `spectate` |
| Expired important packets report a lost connection | `expire` + `opponent`, with a copy of the tables where `Important Give Up Seconds` is 1 (`--blueprints`); kill the relay when `expire` creates the marker |
| A missing matchmaker is reported within 6 s without freezing; cancelling is safe | `no-matchmaker`, `cancel-connect` (`--transport tcp` or `udp`; no relay needed) |
| The two players use different spawn points and know each other's name, role and connection | `spawn` on both clients |
| A goodbye ends the match at once and is not reported as an abrupt disconnect; a banned player is told why | `quit` or `banned`, + `remain`. Also over TCP (against the lab server below) and Steam (`RelayServer.Steam.exe`) |
| With no reconnect window, the opponent's timeout gives the win and the abrupt-disconnect message | relay with `--reconnect-window 0`, `opponent` + `survive`; kill `opponent` when the marker appears |

Suites that run together share `--marker <file>`. They use it to tell each other, or the person running them, when to act. `return-crash` needs a transport that reports a closed connection, so it runs over TCP against `SyncLab.exe --mode server --authority client --transport tcp --players 2 --reconnect-window 12`.

The lab server keeps its bans in `%TEMP%\synclab_banned_users_<port>.txt` and empties that file when it starts, so a ban from an earlier run never fails a later one.

## Bots against the Unity server (`--mode bot`)

`LabShooterBot` plays real matches against the built `AuthoritativeServer.exe` with the game's own engine-free code. Start the server by hand with the launch arguments in the user guide (`-batchmode -nographics -logFile <file>` first), or let the matchmaker start it. Then run two bots with `--mode bot --name Ana|Ben --suite ...`, plus `--port` of the server, or `--port` of the matchmaker with `--via-matchmaker true --transport tcp --game-transport udp|steam`:

| What it proves | Suites |
|---|---|
| A full match: 300 HP, the server moves the capsule from input, the power-up on a NavMesh point, reload and switch rules, hits, the first kill wins | `fps` on both |
| Spawn direction, cadence and quick clicks on the server | `server-rules` + `idle`, then the other way round: only the second player spawns facing 180° |
| A spectator gets the full state and the chat (through the matchmaker) | two `idle` bots, then `spectate` |
| Reconnect: the match pauses, the player comes back with the same client id and player, the match resumes | two `idle` bots, kill one, then `reconnect` with the same name |
| A player who reconnects does not fire, jump, reload or switch on its own (D16) | `idle` + `busy`; kill `busy` when it prints `READY`, then `busy-return` with the same name |

`idle` stays for `--duration` seconds. The server needs a reconnect window longer than the time between the kill and the return.

## Through the matchmaker

The matchmaker now listens over TCP by default (`Transport` in `Matchmaker.csv`). Use `--transport tcp` on the clients, or start the matchmaker with `--transport udp` for the commands below.

Point a data folder's `Blueprints/Servers.csv` at the executables to launch (see `Matchmaker/Matchmaker/Data/Blueprints/Servers.csv`), then:

```
Matchmaker.exe --port 15700 --data <folder>
SyncLab.exe --mode client --authority client --suite relay-owner    --port 15700 --via-matchmaker true --name Bob
SyncLab.exe --mode client --authority client --suite relay-observer --port 15700 --via-matchmaker true --name Cara
SyncLab.exe --mode client --suite mm-queued    --name Dan      stays queued: nobody with the same authority and transport
SyncLab.exe --mode client --suite mm-duplicate --name dan      rejected with NameTaken
SyncLab.exe --mode client --suite mm-banned    --name Mallory  rejected with Banned (name in BannedUsers.txt)
```

Type `list`, `close <match id>` or `quit` in the matchmaker console to see and close the servers it opened.
