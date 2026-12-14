# Matchmaker, servers and Steam

## Matchmaker (`Matchmaker/Matchmaker`)

Composition root `MatchmakerApp`; data in `Data/` next to the exe (`--data` to use another folder).

1. A client connects (TCP without checksums by default, column `Transport` of `Matchmaker.csv`; `--transport` overrides it) and sends `HandshakeClient(name, game authority, game transport, purpose)`. The matchmaker connection itself is always server-authoritative; the game authority travels as data (`NetworkStartSettings.ForMatchmaker`).
2. `MatchmakerHandshakePolicy` rejects empty names, banned names (`Banned`), names already connected or playing (`NameTaken`), and authority/transport pairs with no row in `Servers.csv`.
3. Both sides create the client's **ticket** root `100000 + clientID` (`MatchmakerTicket`, owner-only, every field on the ordered stream, `status` written last). The client side is `MatchmakerClient` in BaseDLL.
4. `MatchQueue` keys queues by **(authority, transport)**, so a server-authority UDP player is never paired with a client-authority or a Steam player.
5. Two players in one queue → `MatchLauncher` picks a free port (checked against the OS listeners, two ports per server for Steam's query port), starts the executable of that row with `ServerLaunchArguments` (`--port --transport --authority --match --player-names --map --data --reconnect-window --match-end-grace --player-wait-timeout`), and writes `MATCH_FOUND` + address/port/transport/map into both tickets.
6. Clients disconnect from the matchmaker and connect to the server with the transport the ticket says (strategy pattern: `TransportFactory` creates `UdpTransport`, `SteamTransport` or `TcpTransport`).

**Closing servers.** The matchmaker closes a server on `close <id>`, on `quit`/Ctrl+C (all of them), or when it runs past `Max Match Seconds`; `HasExited` is checked every tick and logged. Servers also exit by themselves after the match ends, or when nobody arrives within `Player Wait Timeout`.

**Console windows.** On Windows 10, clicking inside a console (QuickEdit) blocks the program at its next write; after 3 s every client would drop. `ConsoleWindow.TryDisableQuickEdit` (`NetBanana/Console`) turns it off when the matchmaker, the relays and the Unity server start.

**Network limits.** The matchmaker and relays bind `NetworkSettings` from `Data/Blueprints/Network.csv`. Each relay build includes the same file, so it can also be started by hand.

**Spectators.** Purpose `Spectate`: the ticket's `RequestRunningMatches()` RPC fills `runningMatches` with the matches of the client's authority; `RequestSpectate(matchID)` returns that match's address, port and **its transport**. The server admits the client as `Spectator` and pushes the full state.

**Database (O6).** With `Use Database`, `NetSystemDatabase` (LiteDB, `Data/NetBanana.db`) holds `bannedTerms`, `bannedUsers` and `replays`. Every access opens a short-lived direct connection and retries while another process holds the file, so the matchmaker and the servers share it safely. `BanRegistry` and the banned-terms filter use it through `ChatModerator.UseStorage` (with a database `BanRegistry` asks it directly; without one it keeps a dictionary that rereads `BannedUsers.txt` on every check, so the matchmaker sees bans written by the servers); `ReplayRecorder.SaveServerReplay` stores each server's replay. A client connects with purpose `BrowseReplays`: `RequestStoredReplays()` fills the ticket's `storedReplays` list and `RequestStoredReplay(id)` streams the file back in Base64 chunks through the `DeliverStoredReplayChunk` mirror, which goes **only** to the ticket's owner; `MatchmakerClient` reassembles it.

## Servers

| PDF deliverable | Executable |
|---|---|
| Authoritative UDP / Steam | the Unity dedicated server build (`Builds/Matchmaker/Servers/AuthoritativeServer`), transport from `--transport` |
| Non-authoritative UDP | `RelayServer.Udp.exe` |
| Non-authoritative Steam | `RelayServer.Steam.exe` |

`RelayServer.Core` hosts only the framework roots (registry, session, chat), runs `SessionController` and chat moderation, and `RelayForwarder` routes everything else by owner: messages for a root it is not the authority of go to that root's owner (requests) or to everyone else (the owner's state and mirrors).

## Steam (`NetBanana/Transport/SteamTransport.cs`)

Official Steamworks.NET standalone build (2025.165.0, Windows x64, MIT) in `BaseDLL_Standalone/lib/Steamworks`, `steam_appid.txt` = 480 (Spacewar) next to every Steam-capable exe.

- Server mode: `GameServer.Init` (no authentication, query port = game port + 1), dedicated, anonymous logon, `CreateListenSocketIP`, a poll group, `GameServer.RunCallbacks` in `Poll`. Works without the Steam client (tested).
- Client mode: `SteamAPI.Init` (needs Steam running and logged in), `ConnectByIPAddress`, `SteamAPI.RunCallbacks` in `Poll`. The initial timeout is `Server Connect Retry Seconds`, because Steam's default (about 10 s) could be shorter than a slow Unity start. If Steam is missing the client logs a clear error and raises `ConnectionLostEvent`.
- Both ends set `IP_AllowWithoutAuth = 2`. NetBanana keeps its own delivery tiers, so everything is sent unreliable-no-Nagle. The status-changed callback is kept in a field (otherwise it is garbage-collected).
- When the other side closes, Steam reports it before our code reads its last messages, and closing our side discards whatever is unread. `TakeLastMessages` therefore reads them first. Otherwise a voluntary quit looked like an abrupt disconnect, and a banned player never saw the notice.
- SteamID is never used as identity (two clients on one PC share an account).

**Not verified yet:** a Steam client connecting (needs Steam running on two PCs, also with the internet unplugged). See `PROGRESS.md` → Needs Ian.
