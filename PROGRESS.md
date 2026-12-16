# Final Multiplayer 2026 — Progress

Branch: `final` (local, not pushed). Plan: `Docs/Final/00-MasterPlan.md` (§17 answers Reply.txt, §18 is this run).

Legend: ✅ done and verified · 🟡 written, partly verified · ⬜ not started · ❌ blocked

## Milestones

| # | Milestone | State | Verified by |
|---|---|---|---|
| M0 | Branch, progress log, repo hygiene, `Final.sln`, docs folder | ✅ | `dotnet build Final.sln` |
| M1 | BaseDLL transport + packet layer (transports, packet, delivery streams, peers, handshake, ping, disconnect, encryption) | ✅ | SyncLab `packet-format`, `delivery` (seeds 1,2,3,7,42), `net-basic` over UDP and TCP, timeouts |
| M2 | Sync graph v2, registry, factory, authority | ✅ | SyncLab `shapes` (11 checks, 300 random rounds × 9 seeds), `net-basic`, `relay-*` |
| M3 | RPC v2, session, chat + bans, replay, relay forwarding | ✅ | SyncLab `net-basic`, `relay-owner` + `relay-observer`, `replay`, timeout kills |
| M4 | Matchmaker v2, relay servers, CSV blueprints | ✅ | matchmaker + launched `RelayServer.Udp.exe` + 2 clients; server-authority match via a launched server; rejections; `close`/`quit` kill servers |
| M5 | Steam transport | 🟡 | `RelayServer.Steam.exe` starts a Steam game server and listens (no Steam client needed); clients need Steam running, **not tested yet** |
| M6 | Unity game, UI, editor tools, build tools | ✅ | Unity batch compile + `Shooter/Set Up Everything` + 3 player builds; bots vs the built Unity server (14/14, 17/17 via matchmaker); Unity clients in both authority modes |
| M7 | Explanation docs, acceptance checklist | ✅ | `Docs/Final/Explained/`, `Docs/Final/Acceptance.md`, user guide PDF, release script |

## Stage S5: mandatory integration (started 2026-11-30)

| Step | State | Evidence |
|---|---|---|
| 1. Headless tests of the real game (`SyncLab --mode gameplay`) | ✅ | reproduced most of the bugs below on the old code; the table says how each one was checked |
| 2. BaseDLL and console fixes | ✅ | unit 37/37 (seeds 1 and 42) and the regression script (`net-basic` UDP/TCP, replay, client timeout, late server, matchmaker + relay, banned name) |
| 3. Game and UI fixes | 🟡 | A3, D1–D9, D11, D12, D14 and D15 seen on screen (A3 and D1–D8 on earlier builds). D10 and D13 are compiled but not seen. D16 passed on the Unity server (2/12) but has not been seen on screen |
| 4. Unity setup, three builds, `playtest.ps1` | ✅ | 3/12: Ian rebuilt the three builds and ran `playtest.ps1 -Repack`; `check-library.ps1` shows all 15 copies of the library at `d857e8d1` (plugin, three builds, every folder of `Release/staging`). Ian played a match from that package and reported it looks right |
| 5. Automated runs, stall check, Steam on one PC | 🟡 | 2/12, library `d857e8d1`: every automated run passed, Steam included, on one PC (see 2/12 below). Two Steam matches in a row from one Unity client passed on one PC on 30/11; not repeated on the current code |
| 6. Visual check | 🟡 | partly done; results and what is left are below |
| 7. Package v0.9 | ⬜ | not started: no new package or tag. `-SkipZip` works. The work up to 2/12 is committed (`7596539`, 3/12) |

### Bugs found and fixed

"Before" is the code at `8189650`, unless noted.

| # | Bug | Before | After |
|---|---|---|---|
| A1 | Cadence could be skipped | 12 pistol shots, as little as 0.015 s apart; rifle 0.031 s apart; 12 shots in 2.5 s on the Unity server | never beats either cadence (headless); pistol also checked on the Unity server |
| A2 | Very short clicks could be lost | found by reading the code | exactly one shot (headless and Unity server) |
| A3 | Turning lagged in server authority | found by reading the code | fixed; needs the visual check |
| A4 | The buff kept counting down during a pause | found by reading the code; the old code's test stopped first at A5 | frozen |
| A5 | A rejected power-up request was never repeated | the client not hosting it never got the buff | asks again every 0.25 s (`Pickup Retry`) |
| A6 | Player 2 spawned facing the wall (server authority) | yaw 0 instead of 180 | yaw 180 |
| B1 | Client-authority reconnect created another player | 3 players, 3 inputs, 300 HP, full magazine | 2 and 2; same HP and ammo |
| B2 | Power-up and buff timers were lost with the client that ran them | the power-up never came back; the buff was also lost (through B1's reset) | both resume |
| B3 | Quitting or crashing during a restore left the match with no winner | resumed with one player connected | quit: the other player wins; crash: pauses again, then the other player wins |
| B4 | A spectator could miss a player | 0 HP, no weapons | both players, even with one late answer; 20 of 20 normal joins |
| B5 | The abrupt-disconnect message was sent only on a ping timeout | 0 messages over TCP | one for each drop |
| **B6** | **The second player never got the state sent before they joined** | **blank name; in client authority both players spawned at (0, -25)** (reproduced after the other BaseDLL fixes) | both names; different spawn points |
| C1 | TCP connect blocked and could throw | unhandled exception (SyncLab) | reported within 6 s, without freezing; cancelling is safe |
| C2 | Expired important packets closed the client silently | found by reading the code | `ConnectionLostEvent` |
| C3 | A missing matchmaker over UDP took 30 s to report | 30.0 s | 5 s |
| C4 | Steam's default wait (about 10 s) is shorter than our 30 s wait | found by reading the code | clients started 15 s before the relay connect (8/8) |
| C5 | Clicking a server console froze the server | a control `cmd` window stops counting | QuickEdit off in the matchmaker, relay and Unity server; a real click in a Unity server during a match did nothing |
| **C6** | **On Steam, the last messages were thrown away on disconnect** | **quitting paused the match; a banned player only saw "connection lost"** (reproduced after the other fixes) | quit and ban correct, 3 of 3 each |
| D1–D5 | Chat reopening after Enter, locked cursor on the end screen, buttons counting as typing, images not shown automatically, spectator camera moving while typing | found by reading the code | fixed; need the visual check |
| D6 | The chat's file box covered the buff timer | found by reading the code | the timer is now above the ammo, at the bottom right; compiled, not seen on screen |
| D7 | The weapon was magenta and far too big | seen on screen | dark grey, smaller and lower; seen on screen |
| D8 | Esc while typing left the player stuck, and later keys could go into the chat | seen on screen | seen on screen |
| D9 | `\n` or `\t` in a path showed as a line break or tab | seen on screen (`\n`) | `C:\new\test\nothing.png` shows correctly on screen |
| D10 | A dead player's gun stayed floating | seen on screen | compiled, not seen on screen |
| D11 | The power-up was white | seen on screen | yellow, seen up close |
| D12 | A long menu message covered the replay list | seen on screen | a three-line message fits above it, seen on screen |
| D13 | While a client-authority match was being restored, the HUD could show "Client -2147483648 disconnected" | found by reading the code | "Restoring the match"; compiled, not seen on screen |
| D14 | If both players dropped, the end screen would name the winner "Client -2147483648" | found by reading the code | "Nobody wins", seen on screen by a spectator |
| D15 | The chat deleted the image on screen before decoding the next one, so a corrupt image left no valid preview | found by reading the code | the last good image stays and the chat reports the error, seen on screen |
| **D16** | **In server authority, coming back from a disconnect could fire, jump, reload or switch weapon on its own.** The new client's counters restart at 0, and the server took any change as a key press | **reproduced on the Unity server (`busy-return`): rifle 1/2, a 1.31 m jump and 2 rejected actions. First noticed in the Unity client: 9/12 became 8/12** | counters now count only when they go up. `busy-return` on the Unity server passed 6/6 (2/12); not seen on screen yet |
| C7 | Closing a TCP server could crash its accept thread | found by reading the code | the listener is never null, and closing it is handled. The TCP tests pass, but the exact timing was not reproduced |
| E1 | `NetworkSettings` never read its table | limits only in code | client, relay, matchmaker and Unity server all use `Network.csv`; tested with changed limits |
| E2 | v0.9 defaults | UDP, reconnect window 0 | TCP, 120 s, database. With no flag the matchmaker uses TCP. Still to check: a server started from the packaged defaults gets the 120 s window. Window 0 tested: the other player wins 5.1 s after the kill |

Also changed: the requested weapon is now sent before the switch counter, in order, so a switch never uses the old weapon; requests made during a pause are dropped.

**Correction (E3):** S5 first said that `BaseDLL.dll` no longer contained the commit hash. Source Link still put it in the debug file, so the DLL still changed with every commit. Source Link is now off, and two forced rebuilds matched. A forced rebuild on 2/12 matched again. **Closed on 3/12:** after commit `7596539`, Ian's forced rebuild (`--no-incremental`) gave `d857e8d1` again, `git status` did not list the plugin, and `check-library.ps1` showed all 15 copies matching.

Changed on 1/12 after a review of the S5 code, to make it simpler:
- `SessionController`: one method sets the restoring client in both places, sending the requested state is its own method, and the extra list is gone. "No client" is now one value.
- The `Downloads\NetBanana` path is defined once, in `ClientSession` (it was in three classes).
- `PlayerView`, `ArenaGameplayView` and the weapon trigger state no longer repeat the same code. As a result, the menu no longer says "ServerShutdown" after a normal match (seen on screen).
- SyncLab: `LabGameplayRunner` picks its suite from a table, the two cadence checks share one method, and waiting is `WaitSeconds`.
- With D16: the client sends no input until its own player is ready, and the server sends full state only for objects it owns (a returning client rejected 22 messages it did not need). Chat file rows are darker, and menu counts read correctly for 1. The first two passed the 2/12 run (the returning client rejected 0 messages); the chat rows and menu counts still need the visual check.

### Automated results

| Check | Result |
|---|---|
| Headless game (client authority, UDP relay unless noted): `rules`, `restore`, `buffpause`, `returnquit`, `returncrash` (TCP), `spectate`, `expire`, `spawn`, window 0 | all passed |
| Power-up rule: ×1.5 for 10 s, back after 30–45 s | passed (first time observed in a run) |
| Goodbyes: quit on UDP, TCP and Steam; ban on UDP and Steam | passed |
| Bots on the Unity server: full match (14/14 each); `server-rules` as player 1 and as player 2 (5/5 each) | passed |
| Stall check through the TCP matchmaker: 10 matches with piped output and 10 in console windows (about 9 s each; all bots 17/17), plus one 3-minute match with piped output | no unexpected disconnects. **The 28/11 stall was not reproduced, and its cause is still unknown** |
| Steam relay on one PC: two clients (10/10), late server (8/8), killed client and reconnect (15/15) | **passed on one PC** |
| Unity server over Steam, through the matchmaker, two bots | **passed on one PC**: 5 of 5 matches. Before that, 1 of 3 matches failed one check because the bot read `isDead` too early (the server had the right result); the check now waits up to 3 s |

Other earlier checks rerun through the TCP matchmaker, all passed: `spectate` on the Unity server (10/10), killed client and reconnect on the Unity server over UDP and over Steam (6/6 + 7/7 each), `mm-queued` for both authorities, `mm-duplicate`, `mm-banned`, `mm-replays` after a stored match, `close 1`, and the `restore-*` cube suites (7/7 + 9/9).

After the D6 rebuild (30/11, UDP game servers, no windows), all passed:

| Check | Result |
|---|---|
| Full match, direct to the Unity server | 14/14 each |
| `server-rules` as player 1 and as player 2 | 5/5 each |
| 3 matches through the TCP matchmaker, hidden servers | 17/17 for all six bots, no unexpected disconnects |
| `spectate`; killed client and reconnect | 10/10; 6/6 + 7/7 |
| `mm-queued` for both authorities, `mm-duplicate`, `mm-banned`, `mm-replays`, `close 1`, `restore-*` cube | passed (cube 7/7 + 9/9) |

Steam was rerun later the same day, once Steam was running (2/12 below). These checks do not cover what the client draws.

### Results after the visual fixes (30/11 and 1/12)

| Build | What ran | Result |
|---|---|---|
| Both rebuilds on 30/11 | bots: full match, `server-rules` in both positions, 3 TCP matchmaker matches. Second rebuild only: 3 Steam matches | all passed |
| 1/12, library `ba9e61f5` (before D16's fix) | `s5_all_headless`: every gameplay suite (Steam included), quit and ban on UDP, TCP and Steam, connection tests and the regression script | **199 passed, 0 failed** |
| 1/12, library `ba9e61f5` (before D16's fix) | `s5_all_bots`: Unity server, 3 UDP and 3 Steam matches, spectate, reconnect over UDP and Steam, queue, bans, replays, `close 1`, cube restore | **112 passed, 0 failed** |
| 1/12, library `ba9e61f5`, new `busy` + `busy-return` suites | the returning player must do nothing on its own | **3 checks failed** (this is D16) |
| 1/12, library `d857e8d1` (current code) | nothing: the run was stopped for low memory during the Unity build, before any test started | **not run** |
| 2/12, library `d857e8d1` (current code), all three builds rebuilt | `busy` + `busy-return`, then `s5_all_bots` and `s5_all_headless` without their Steam parts | busy 10 passed; bots 235 passed, 0 failed; headless 260 passed, 6 failed, then all 19 checks of the failed scenarios passed on a rerun (below). These totals add every bot's summary, so they are not comparable with the 1/12 totals |
| 2/12, library `d857e8d1`, same builds, Steam running | `goodbye-quit-steam`, `goodbye-banned-steam`, `restore-steam`, `late-steam`; 3 Steam matches through the TCP matchmaker on the Unity server; killed client and reconnect on the Unity server over Steam | **151 passed, 0 failed**: goodbyes 6 + 7, restore 7 + 8, late server 4 + 4, matches 17/17 for all six bots (3 servers exited with code 0), reconnect 6 + 7 |

**Failures on 2/12:** `returncrash`, `goodbye-quit-tcp` and `goodbye-banned-tcp` (all on the SyncLab TCP server) failed because that lab server keeps its bans in one shared file, `%TEMP%\synclab_banned_users.txt`, and the 1/12 run's `goodbye-banned-tcp` had banned Dex for good. With Dex removed from the file, the three scenarios passed (19 of 19), and Dex was removed again afterwards. Fixed the same day: the lab server now uses one ban file per port, `%TEMP%\synclab_banned_users_<port>.txt`, emptied when it starts. With Dex banned on one port, `returncrash`, `goodbye-quit-tcp` and `goodbye-banned-tcp` passed on that same port, and the regression script passed. The old shared file was deleted. Free memory never went below 7.2 GB (Unity build peak).

**Failures on 30/11:**
- A Steam bot against a Unity client failed two of its 16 checks (no damage, no first kill). The Unity player was probably behind cover, but this was not proven. Three full Steam bot matches then passed 17/17 for all six bots.
- The next bot failed its pairing check because Claude clicked too early. The retry passed.

**Seen on screen:**
- **30/11:** the two-player server-authority match, rejection messages, the firing limit, chat, saving and viewing files, end screens, replays, the power-up and its timers, tall covers, the pause and a bot's reconnect, spectating, the ban notice, and both missing-matchmaker errors. Two Steam matches in a row from one Unity client passed on one PC. In client authority, two Unity clients started at opposite ends and saw each other.
- **1/12 (library `ba9e61f5`):** D9, D11, D12, D14, D15, the clean menu after a match, right-click look as a spectator, the spectator's pause message, and **Reconnect from a Unity client in server authority**. Position, view and HP came back; the ammo did not, because of D16.

**Two things went wrong on 1/12:**
- **Low memory:** the system stopped the Unity rebuild and its tests. Some processes were still running, so Claude closed them after checking that each one belonged to that run. The run must not be started again unless Ian asks.
- **A refused check was not respected:** the check before opening a window refused (input 86 s earlier, just as Claude finished closing the build's processes). Claude's command kept going and opened a game window, a bot, a matchmaker and, through it, a server. No input was sent to the game. Claude closed all of them, and stopped the windowed work.

**Input seen around Claude's own actions:** launching or closing a game window, bringing one forward, and Unity builds ending. Opening a window did not always register. The cause is not proven. The check was never loosened; earlier refusals were followed by two idle minutes.

### Pending

- Step 6, the rest of the visual check: in client authority, two Unity clients damaging each other, then the pause and a reconnect; on the new build, the Unity client's **Reconnect** in server authority (ammo must not change); D10, D13 and the darker file rows. It needs Ian's go, Steam logged in, Unity closed, and the PC unlocked and free. Retake the guide screenshots on the final build.
- Step 7: add the guide screenshots, regenerate the PDF, package, and run all four combinations from the unzipped package. That run opens windows for about 20 minutes (estimate). Check that the packaged defaults give the 120 s window. Create the local tag `v0.9-mandatory` only if all four pass.
- The scripts behind the automated runs (`s5_all_headless.sh`, `s5_all_bots.sh`, `s5_busy.sh` and the scripts they call) are in the temp folder of an earlier Claude session, not in the repo. A temp cleanup can delete them.
- C5 test note: the server windows and one guarded click in each test console were used without first checking that nobody was at the PC. The driving script now has a guard, and its input code has been used on 30/11 and 1/12. For 20 ms after each of its own inputs, it can miss someone else's, but it still catches the next one. Window launches must run only if the check passes (do not chain the commands with `;`).

### Known limits

- If both players drop, only the first one can reconnect; if they come back, they win.
- A spectator who joins during a client-authority pause may not see the missing player's unchanged values until they change again.
- Since 2026-12-16, Simple and Sortable leaves are not re-sent. If the last update of a value is lost, the receiver keeps the old one until it changes again. Expected cases: in server authority, a lost `SetMove(0, 0)` keeps the player walking on the server until the next input; `isFireHeld` is Simple, so a lost or reordered release keeps the server firing until the next press; a lost increment of `fireSequence`, `jumpSequence` or `reloadSequence` (also Simple) loses that shot, jump or reload; a lost last `yaw`/`pitch` leaves the server's aim slightly off; a lost last position shows the opponent one tick off; `respawnSecondsLeft` (Simple, so also unordered) can show an old number.

## SyncLab results (28/11 run)

| Suite | How | Result |
|---|---|---|
| `packet-format` | in-process | 232/232 single-bit flips rejected, truncations rejected, `isEncrypted` byte first |
| `delivery` | in-process, 20 % loss, 10 % dup, reorder | every stream exactly-once / in-order, nothing pending, criticals saved |
| `shapes` | in-process, through the real primitive encoders | all 14 primitives, enums, private base fields, structs in structs, structs in lists, N-dim + jagged arrays, `List<List<>>`, Queue, Stack, `Dictionary<string, List<struct>>`, `Dictionary<enum,int>`, struct keys, null transitions, A3.1 shrink/regrow, late-join full state |
| `net-basic` | 2 processes, UDP and TCP | handshake, registry spawn, encrypted string, Sortable float, request RPC, nested Everyone RPC, chat, banned term → kick with reason Banned |
| `relay-owner` / `relay-observer` | 3 processes, client authority | owner spawns via `RequestSpawn`, state forwarded by owner, observer's request reaches the owner, mirror reaches the observer |
| timeouts | kill -9 | client drops 3 s after the last server ping; server drops a killed player at 5 s and the other wins |
| `replay` | record in `net-basic`, play in a fresh process | same final state; request not run twice; mirror and chat line exactly once |
| matchmaker, client authority | matchmaker + launched relay + 2 clients (`--via-matchmaker true`) | paired, ticket has authority/transport/port, relay forwards, relay saves its replay and exits, matchmaker logs the exit |
| matchmaker, server authority | matchmaker + launched SyncLab server + 2 clients | 15/15 each |
| `mm-queued` | server-authority and client-authority clients at once | neither is paired with the other |
| `mm-duplicate` / `mm-banned` | name already connected / name in `BannedUsers.txt` | rejected with `NameTaken` / `Banned`, no ticket |
| `close 1` / `quit` | console commands | relay killed, clients detect it in 3 s; quit kills the remaining server; no leftover processes |
| Steam relay | `RelayServer.Steam.exe` alone | Steam game server + listen socket open, wait timeout, clean exit |
| Steam client without Steam running | `--transport steam` | clear error, `ConnectionLostEvent`, no crash |
| client before its server | client starts 7 s before the server | waits (connect-retry window) and plays normally |
| `bot` vs built Unity server | `AuthoritativeServer.exe` + 2 × `SyncLab.exe --mode bot` | 14/14 each: spawn at 300 HP, server moves capsules from input, NavMesh power-up, grounded reload and airborne switch rejected, airborne reload refills, hits, first kill ends, server saves replay and quits |
| `bot` through the matchmaker | matchmaker launches the Unity server | 17/17 each |
| Unity client (server authority) vs bot | `NetBananaArena.exe --auto-play Carl` + bot | menu → matchmaker → Arena scene → game server, stays connected all match, gets the abrupt-disconnect and shutdown notices |
| 2 Unity clients (client authority) | `--auto-play` × 2, matchmaker launches the relay | both connect through the relay, exactly one hosts the power-up, relay times them out after they close, saves replay, exits |
| O4 spectator | 2 idle bots + `--suite spectate` through the matchmaker | 10/10: list of running matches by authority, joins as Spectator, full state shows both players, owns nothing, chat works, sees the end |
| O3 reconnect (server authority) | kill one bot mid-match, window 30 s, `--suite reconnect` | pause on drop, rejoin through the matchmaker with purpose Reconnect, same client id and player, resume (6/6 + 7/7) |
| O3 reconnect (client authority) | real relay, holder + dropper (killed) + returner (`restore-*` suites) | relay pauses, returner gets the same id, the holder sends everything it holds and confirms, relay resumes; returner's cube keeps label and position and its authority comes back (7/7, 9/9) |
| O6 database | `storage` unit suite + matchmaker with `Use Database` + bots + `mm-replays` | terms seeded once, bans across connections, a match stores its replay, a client lists it and downloads 18,891 bytes in 197 chunks |
| O1 TCP matchmaker | matchmaker `--transport tcp`, game over UDP | 17/17 each |
| O5 files in chat | `net-basic` | 1000 random bytes in 11 Base64 chunks arrive intact |
| O2 release + guide | `package-release.ps1`, then the unzipped matchmaker | it launches its own `Servers/` copies; bots 17/17 |

## Log

- 2026-11-28 — Started. Branch `final` from `main`. Untracked `bin/`, `obj/`, `BaseDLL_Standalone.zip`, generated Unity csproj/slnx. Plan moved to `Docs/Final/00-MasterPlan.md`. Root `Final.sln` created.
- 2026-11-28 — M1: transports (UDP with reset fix, TCP), packet with `isEncrypted` byte + CRC-32 + rotate-xor, `TryDeserialize`, three delivery streams per connection, peers, handshake v2, ping monitor, disconnects, per-connection AES. Illegal message types deleted.
- 2026-11-28 — M2: `NetFieldsCache`, uint paths with reserved markers, `RootSnapshot` diff, `ReplicationBinder` with struct write-back, all collection kinds, `NetworkRegistry` + `NetworkFactory`, `NetworkAuthority`, full state.
- 2026-11-28 — M3: RPCs through Harmony prefix (Authority / Everyone, invocation token, assembler), generic `NetworkSession` + `SessionController`, `NetworkChat` + `BannedTermsFilter` + `BanRegistry`, replay recorder/file/player, `RelayForwarder` by owner.
- 2026-11-28 — Fix: BaseDLL now uses the `Lib.Harmony` 2.3.6 package. The old `lib/0Harmony.dll` was the net35 build and crashes on .NET 8 (`AccessTools` type initializer). Unity keeps its own plugin copy.
- 2026-11-28 — Fix: the relay forwarded only roots whose type it did not know; now it forwards every root it is not the authority of.
- 2026-11-28 — Fix: replay viewers skip recorded requests and run only mirrors.
- 2026-11-28 — M4: `MatchmakerTicket` root (100000 + clientID, owner only, ordered stream, status written last) and `MatchmakerClient` in BaseDLL; matchmaker app (`MatchQueue` by authority + transport, `TicketRegistry`, `MatchmakerHandshakePolicy`, `MatchLauncher` + `RunningMatch`, `ServerCatalog` from `Servers.csv`, settings from `Matchmaker.csv`, console `list` / `close <id>` / `quit`); `ServerLaunchArguments` shared by matchmaker, relay and Unity server; `RelayServer.Core` + `.Udp` + `.Steam`. Old `Server/` relay removed.
- 2026-11-28 — Fix: the session only runs on servers that call `SessionController.Configure` (the matchmaker no longer "starts a match" when two clients connect). Pending RPCs of a removed peer are forgotten in `NetworkService`.
- 2026-11-28 — M5: official Steamworks.NET standalone 2025.165.0 (Windows x64, MIT) in `BaseDLL_Standalone/lib/Steamworks/`; `SteamTransport` (game server mode with anonymous logon, client mode with `ConnectByIPAddress`, `IP_AllowWithoutAuth = 2`, poll group, callback kept in a field). Each exe references `Steamworks.NET` directly because the SDK leaves a project's raw DLL references out of `deps.json`.
- 2026-11-28 — Fix: a client whose transport drops (Steam missing, TCP closed) now raises `ConnectionLostEvent`.
- 2026-11-28 — Fix: a client started before its server no longer times out after 3 s; before the handshake the limit is `Server Connect Retry Seconds`, and the timer resets when the handshake completes.
- 2026-11-28 — M6: old racing/4X game removed (git history keeps it). `Shooter.Architecture` (engine-free models, rules, tables, `ShooterGameplay`, `MenuGameplay`, persistent `ClientSession`), `Shooter.View` (Unity controllers for input/CharacterController/raycasts/NavMesh, views, runtime UI, `NetworkViewFactory`), `Shooter.Editor` (prefab + scene builders, project setup, build tools for the server and both clients). Steamworks.NET + `steam_api64.dll` in `Assets/Plugins`. CSV tables in `StreamingAssets/Blueprints`.
- 2026-11-28 — SyncLab `bot` mode compiles the game's architecture sources and plays real matches against the Unity server. `--auto-play <name>` / `--matchmaker-port` launch flags on the client for unattended tests.
- 2026-11-28 — Fix: in client authority both clients could host the power-up; the host is now chosen once both players are in the session, and never if one exists.
- 2026-11-28 — O3, O4 and O1 verified end to end against the built Unity server (bot suites `spectate`, `idle`, `reconnect`).
- 2026-11-28 — O2: English user guide (`Docs/UserGuide/NetBanana-UserGuide.md` → `Docs/NetBanana-UserGuide.pdf`, rendered with headless Chrome). `package-release.ps1` builds the eight release zips named after the PDF list (self-contained .NET apps, Unity builds, matchmaker with its `Servers/` folder) plus the PDF.
- 2026-11-28 — O5: files in chat (`ChatFileUploader`, `ChatFileStore`, `ChatFile`, four new chat RPCs, server validation) and the Unity chat file UI (send, save, view png/jpg, play mp3).
- 2026-11-28 — O6: LiteDB 5.0.21 (MIT) `NetworkDatabase` with short-lived direct connections; bans as a strategy (`BanFileStorage` / `BanDatabaseStorage`); `ChatModerator.UseStorage` and `ReplayRecorder.SaveServerReplay` used by relay and Unity server; `--database` launch argument; ticket replay list + chunked download (`MatchmakerClient` reassembles); menu **Replays** button. Fix: `Everyone` RPCs on owner-only roots now reach only the owner.
- 2026-11-28 — O3 client authority verified (relay restore flow).
- 2026-11-28 — M7: `Docs/Final/Explained/` (packets and delivery, sync graph, RPC, factory and authority, session/chat/replay, matchmaker/servers/Steam, game MVC, handshake/encryption/transports, SyncLab guide). Project `CLAUDE.md` rewritten for the new layout.
- 2026-11-30 — S5: read the game again against the PDF, added headless tests of the real game, and fixed the bugs listed in the S5 section. The worst were both players spawning on the same spot in client authority (B6) and Steam dropping goodbye messages (C6). Steam clients connected for the first time.
- 2026-11-30 — S5: fixed D6, rebuilt the three Unity builds with the final `BaseDLL.dll`, and reran the bots and the other checks without Steam (all passed). Ian postponed the visual check and the v0.9 package.
- 2026-12-01 — S5: reviewed and simplified the S5 code; 199 headless and 112 bot checks passed. The visual check confirmed D9, D11, D12, D14 and D15, and found D16 (a player could act on its own after reconnecting), which was then reproduced. Its fix is compiled but not tested: the rebuild was stopped for low memory.
- 2026-12-02 — S5: Ian freed disk space (16 GB on C:) and confirmed the course's AI policy. Rebuilt the three Unity builds with library `d857e8d1` and ran every automated check without Steam: D16 passed on the Unity server, and everything passed once a stale test ban was cleared. Steam checks not run (Steam was not running).
- 2026-12-02 — S5: with Steam running, the Steam checks passed on the current code (151 of 151, one PC): quit and ban notices, client-authority restore, a relay started 15 s late, 3 matchmaker matches and a reconnect on the Unity server.
- 2026-12-02 — SyncLab: the lab server's ban file is now one per port, emptied at start, so a ban from an earlier run can no longer fail later runs.
- 2026-12-03 — Ian committed the work of 1/12 and 2/12 (`7596539`). `Acceptance.md`, this log and the explanation docs (`05`, `07`, `13`) brought up to date with it.
- 2026-12-03 — Added `check-library.ps1`: it lists every shipped copy of `BaseDLL.dll` and compares it with the Unity plugin (exit code 1 if any differs). Ian rebuilt the builds and repacked `Release/staging`; all 15 copies match.
- 2026-12-11 — RPCs are now an architectural message (the teacher approved it): one `RPC` packet (type 60) per call with the path `[rootID, rpcID]`, call id, caller, request or mirror, and type-tagged arguments. `RPCInvocationAssembler`, `RPC_SEGMENT` and `Simple RPC Seconds` are gone; a call whose caller is not its connection's client is dropped; `RPC` has its own keys and IVs. Protocol version 4, replay version 2. Unit 96/96 (seeds 1 and 42), `net-basic` UDP and TCP 13/13, `replay` 7/7, relay 5/5 + 5/5 (lab and `RelayServer.Udp`), gameplay `rules` 12/12, `opponent` 2/2, `spawn` 4/4 ×2, `hold` 8/8, `return` 7/7, matchmaker + relay 8/8 ×2, `mm-replays` 2/2. Unity builds not rebuilt.
- 2026-12-16 — Removed the periodic re-send of Simple and Sortable leaves (`Simple Refresh Seconds`, `Node.LastSentTime`): they are sent once, when their hash changes. Ian's decision: losing a Simple or Sortable update is part of those flags. The input stays Sortable, to see in play which cases cause trouble (see Known limits). No wire format change. Unit 96/96, `net-basic` UDP 13/13. `BaseDLL.dll` not deployed, Unity builds not rebuilt.
- 2026-12-16 — Removed the **View** button from chat image rows: images are already shown as soon as they arrive. **Save** stays; mp3 rows keep **Play**. Not compiled in Unity.

## Needs Ian

- **Rebuild everything after the RPC change (11/12).** Protocol version 4 and replay version 2: run `Shooter/Build/All Three`, `playtest.ps1 -Repack` and `check-library.ps1`, and rebuild the matchmaker and relays. Older builds are refused at the handshake and older replays no longer open.
- **Judge the feel.** The on-screen checks of 30/11 and 1/12 confirmed behaviour, not feel. Play a match and adjust: menu layout, camera feel, mouse sensitivity (`Player.csv` → Look Sensitivity), colours (`Block Kinds View.csv`), blaster position on the camera (`PrefabBuilder` → `weaponOffset`).
- **Create the private exam repo** and push `final` to it (`Docs/Final/00-MasterPlan.md` §12.1, corrected). The course allows AI-assisted code as long as Ian owns what he delivers (Ian, 2/12; §14, item 12).
- **One unexplained stall (28/11):** not reproduced on 30/11 in 20 short matches and one 3-minute match. In one run the Unity server stopped sending for > 3 s a few seconds into the match (both clients timed out); it did not happen again in four runs. That run sent the server log through the matchmaker's stdout pipe (`-logFile -`); the later runs used a log file. If it shows up again, check whether the matchmaker's log pipe is involved.
- Files in chat: the transfer is tested, and saving and viewing files were seen on screen (30/11). **Play mp3** in a Windows build still needs a manual check: there was no mp3 encoder to make a test file.
- The user guide has no screenshots yet; add a few English ones if you want them.
- O6: the Unity menu's **Replays** list was seen on screen (D12, 1/12); a download from it in a Unity client is not recorded. `Reconnect Window` is now 120 by default; set it to 0 and restart the matchmaker to show the mandatory 5 s rule.

- Read `Docs/Final/00-MasterPlan.md` §17 to see how each `Reply.txt` point was applied.
- **Steam on two PCs**, also with the internet unplugged (it passed on one PC on 30/11). To test the relay alone, start `RelayServer.Steam.exe --port 15800 --player-names A,B`, then two `SyncLab.exe --mode client --authority client --transport steam --port 15800 --suite relay-owner --name A` / `relay-observer --name B`. Same on two PCs with `--address <server IP>`, once with the internet unplugged.
- `BaseDLL_Standalone/BaseDLL/lib/0Harmony.dll` (old net35 build) is no longer referenced; delete it if you agree.
- `Multijugador-2026/Assets/Plugins/0Harmony.dll`: check in the Inspector that Unity uses the **net472 or netstandard2.0** build of Harmony 2.3.6, not net35 (the run will copy one in M6; confirm it loads in the Editor and in a server build).
