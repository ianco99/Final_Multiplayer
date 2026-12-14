# Acceptance checklist (PDF → status → evidence)

✅ verified by running it · 🟡 built and partly verified · 👀 needs Ian (two PCs, Steam accounts, or eyes on the screen)

Updated on 2026-12-03 (stage S5, code at `7596539`). The bugs behind the changed rows, with before and after results, are in `PROGRESS.md`. "Seen on screen" means seen in a running build on 30/11 or 1/12. Part of the visual check is still pending.

## Deliverables

| # | Deliverable | Status | Evidence |
|---|---|---|---|
| A1 | Base library (one engine-free DLL) | ✅ | `BaseDLL.dll` netstandard2.1; used by SyncLab, matchmaker, relays and Unity |
| A2 | Matchmaker that opens **and closes** servers | ✅ | launches per (authority, transport), `close <id>`, `quit`, exit logging (SyncLab runs); max match time is built but was not run; clicking its window or a server's no longer freezes it (C5) |
| A3 | Authoritative server UDP | ✅ | Unity dedicated server build; bots 14/14 direct, 17/17 via matchmaker |
| A4 | Non-authoritative server UDP | ✅ | `RelayServer.Udp.exe` via matchmaker with SyncLab and Unity clients |
| A5 | Authoritative server Steam | 🟡 👀 | **passed on one PC**: 5 of 5 full bot matches through the matchmaker (30/11), 3 of 3 on the current code (2/12, 17/17 for all six bots), and a killed client that reconnected (6 + 7). Two PCs and offline still to do |
| A6 | Non-authoritative server Steam | 🟡 👀 | **passed on one PC**: two clients (10/10), clients started 15 s before it (8/8), killed client and reconnect (15/15), quit and ban notices. Rerun on the current code (2/12): quit and ban notices, restore (7 + 8), a relay started 15 s late (4 + 4). Two PCs and offline still to do |
| A7 | Client-authority client | 🟡 👀 | 28/11: two Unity clients connected, but **both spawned on the same spot** (B6, fixed). 30/11: two Unity clients started at opposite ends and saw each other, seen on screen. Still to see: the two damaging each other, then a pause and a reconnect |
| A8 | Server-authority client | 🟡 👀 | A two-player server-authority match was seen on screen (30/11). Turning no longer lags (A3, seen on screen) and player 2 faces the arena (A6, bots). On 1/12, **Reconnect** from a Unity client brought back position, view and HP, but the ammo changed (D16, fixed: `busy-return` 6/6 on the Unity server). Still to see: Reconnect on the new build |
| — | Releases named after the list + PDF | 🟡 | `package-release.ps1` (the 28/11 package launched its own `Servers/` copies); the v0.9 zips still have to be built and tested |

## Game

| Requirement | Status | Evidence |
|---|---|---|
| 2 capsule players, first person | ✅ | `Player.prefab` (capsule + CharacterController + camera for the local player); seen on screen (30/11). The weapon is now dark grey, smaller and lower (D7), and a dead player's weapon is hidden (D10, not seen yet) |
| 300 HP, move 15, jump 5 | ✅ | `Player.csv`; bots: "both players start with 300 HP", "server moved my capsule" |
| Pistol 12 / 0.4 s / 20, rifle 2 / 1.5 s / 70 | ✅ | `Weapons.csv`; the cadence **could be skipped** by pressing a weapon key (A1, fixed). Now `rules` checks both cadences (headless), `server-rules` checks the pistol's on the Unity server, and bots fire, empty the magazine and kill. The firing limit was seen on screen (30/11) |
| Closed map with covers | ✅ | `Arena Blocks.csv` (walls, low and tall covers); seen on screen, tall covers included (30/11) |
| Power-up at a random reachable point; 30–45 s respawn; +50 % for 10 s | ✅ | bots: "power-up spawned at a NavMesh point inside the arena"; `rules` (headless) measures ×1.5, 10 s and the 30–45 s respawn. The power-up and its timers were seen on screen (30/11); it is now yellow (D11, seen) |
| Switch weapon only on the ground | ✅ | bots: "weapon switch in the air is rejected" |
| Reload only while jumping | ✅ | bots: "reload on the ground is rejected", "jumping and reloading refilled the magazine" |
| First kill wins | ✅ | bots: "first kill ended the match", winner + reason `KILL` |
| Chat | ✅ | messages tested (SyncLab, spectators) and seen on screen (30/11). Fixed and seen on screen: the box reopening after every message (D1) and Esc while typing (D8) |

## Framework

| Requirement | Status | Evidence |
|---|---|---|
| Only architectural + 14 primitive messages | ✅ | `PacketType` has handshake, ping/pong, disconnect notify/timeout, `RPC` (an architectural message, approved by the teacher), 14 `Replicate*`; nothing else |
| Important / Sortable / Simple / Encrypted / Critical | ✅ | SyncLab `delivery` under loss; encrypted `[Net]` string over UDP |
| Handshake carries UDP or Steam; no mixing | ✅ | `mm-queued` (different authorities never paired), ticket carries transport |
| Checksum | ✅ | `packet-format`: every single-bit flip and truncation rejected |
| Client drops after 3 s; server after 5 s, other wins | ✅ | kill tests. With `Reconnect Window` 0, the other player wins 5.1 s after the kill. The limits come from `Network.csv`. The abrupt-disconnect message is now sent for every abrupt loss (B5), and a voluntary quit over Steam no longer counts as abrupt (C6) |
| MVC; factory creates model **and** view | ✅ | `NetworkFactory` + `NetworkViewFactory` (chat and session views too) |
| `[Net]` on everything (collections, N-dim, nesting, visibility, base classes) | ✅ | `shapes` suite + 300 random rounds × 9 seeds |
| `[RPC]` with Harmony, any params, flags | ✅ | One `RPC` message per call; SyncLab `rpc` suite (every type, malformed payloads, forged caller); Unity server mirrored `AnnounceRejection` to bots |
| Reflection keeps only roots; hash registry | ✅ | `SnapshotTaker.rootByID`; `Node` hashes (`02-Sync-Graph.md`) |
| Steamworks.NET, one client for both transports (strategy) | 🟡 👀 | `ITransport` + `TransportFactory`. SyncLab clients passed over Steam on one PC (rerun on the current code, 2/12). One Unity client played two Steam matches in a row on one PC (30/11); not repeated on the current code. Two PCs still to do |
| Replay download + load | ✅ | SyncLab `replay`; replays seen on screen (30/11) |
| Banned terms → kick, notice, permanent ban | ✅ | `net-basic`, `mm-banned`, and the ban notice on UDP and Steam (over Steam it used to be lost: C6). The notice was seen on screen (30/11) |

## Optionals

| # | Status | Evidence |
|---|---|---|
| O1 TCP matchmaker, no checksum | ✅ | TCP is now the default; bots 17/17 in 20 UDP matches and 5 Steam matches. A missing matchmaker is reported within 6 s instead of crashing or freezing (C1) |
| O2 English PDF in the repo | ✅ | `Docs/NetBanana-UserGuide.pdf` (no screenshots yet) |
| O3 Reconnect 120 s, pause, notice | 🟡 👀 | server authority: bots, over UDP and Steam. Client authority: reconnecting **created another player and reset HP and ammo** (B1, fixed); the real game now passes 15/15 headless over UDP and over Steam, and also when the returning player leaves during the restore (B3). Seen on screen: the pause and a bot's reconnect (30/11), and **Reconnect** from a Unity client in server authority (1/12), where the ammo changed (D16, fixed: `busy-return` 6/6 on the Unity server). Still to see: two Unity clients in client authority, Reconnect on the new build, and the 120 s default in the package |
| O4 Spectator list | ✅ | `spectate` 10/10 on the Unity server; in client authority a spectator could miss a player (B4, fixed; 20 of 20 joins). Spectating seen on screen (30/11); right-click look and the spectator's pause message too (1/12) |
| O5 Files in chat | 🟡 👀 | transfer verified. Saving and viewing files seen on screen (30/11); a path with `\n` (D9) and a corrupt image (D15) seen on 1/12. Still to see: the darker file rows. **Play** (mp3) needs Ian: there was no mp3 encoder to make a test file |
| O6 Database for replays and terms | ✅ / 👀 | `storage` suite + match → list → download (bots, rerun on 2/12). The menu's **Replays** list was seen on screen (D12, 1/12); a download from it in a Unity client is not recorded |

## Before the exam (👀)

1. Play a match yourself in the builds and adjust the feel: camera, mouse sensitivity, colours, weapon position. The on-screen checks so far confirmed behaviour, not feel.
2. Two PCs on the same LAN: one matchmaker + one client per PC, all four combinations.
3. Steam: log in on both client PCs; play Auth-Steam and Relay-Steam, once with the internet unplugged (so far they have only passed on one PC, and online).
4. Run every executable once so Windows Firewall asks now, not during the demo.
5. Create the private exam repo and push the local `final` branch to it (`00-MasterPlan.md` §12.1, corrected). Never push it to the parciales repo. The course allows AI-assisted code as long as Ian owns what he delivers (Ian, 2/12; §14, item 12).
6. Finish the visual check and build the v0.9 package (`PROGRESS.md`, Pending).
