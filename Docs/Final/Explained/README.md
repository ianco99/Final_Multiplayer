# Explanations for the defence

Written for Ian to study the code that was implemented on branch `final`. Each file names the classes it describes, so you can open them side by side.

| File | Covers (Reply.txt points) |
|---|---|
| `01-Packets-And-Delivery.md` | packet layout with the `isEncrypted` byte, `TryDeserialize`, checksums (F5, O1), the three delivery streams and Critical (F2, 2.2 #10, #11) |
| `02-Sync-Graph.md` | roots, `NetFieldsCache`, paths and markers, root snapshot diff, replication inbox and binder, flags (F13, §3, 4.2, 2.4 #6, #8) |
| `03-RPC.md` | Harmony prefix, targets, invocation token, the `RPC` message (path, caller, kind, type-tagged arguments), `RPCHandler` (F12, 2.5) |
| `04-Factory-Authority.md` | `NetworkRegistry`, `NetworkFactory`, model + view creation, the `NetworkAuthority` table (F10, 4.2) |
| `05-Session-Chat-Replay.md` | session phases and winner, ping timeouts, disconnects, chat moderation and bans (F19), replay (F18) |
| `06-Matchmaker-Servers-Steam.md` | matchmaker protocol, queues, launching and closing servers, spectators (O4), relay, Steam transport |
| `07-Game-MVC.md` | the FPS: models, controllers, Unity controllers, frame order, scenes, data tables |
| `08-Handshake-Encryption-Transports.md` | transport strategy, `NetworkService` split, handshake, encryption fixes (2.3, 2.6) |
| `13-SyncLab.md` | how to run every test scenario |

The overall plan and every decision taken from `Reply.txt` are in `../00-MasterPlan.md` §17.
