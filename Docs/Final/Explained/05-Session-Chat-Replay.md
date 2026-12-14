# Session, ping and disconnects, chat and bans, replay

## Session (root 1)

`NetBanana/Session/NetworkSession.cs` holds peers, `phase`, `winnerClientID`, `endReason`, pause data, `matchSeed` and `mapID`. Phases and end reasons are plain ints: the framework defines `WAITING_FOR_PLAYERS`, `PLAYING`, `PAUSED`, `ENDED` and a few end reasons, and the game adds its own from `FIRST_GAME_REASON` (`ShooterEndReasons.KILL = 100`). Nothing power-up related lives in the framework.

`SessionController` only runs on servers that call `Configure` (relay, Unity server), not on the matchmaker:

- all expected players connected → `PLAYING` with a seed (`MatchStartedEvent`);
- a player times out (> 5 s without ping) → the other wins (`OPPONENT_TIMED_OUT`), or with a reconnect window the match pauses instead;
- a player quits → the other wins;
- `DeclareWinner(winner, reason)` (Authority RPC) — in client authority only the loser may concede, so a client cannot declare itself winner;
- **reconnect (O3)**: the paused player rejoins with the same client id. The server sends it the full state of every root the server is the authority of; roots the returning client owns, such as its own input, are left out, because that client would reject them. Server authority: the match then resumes. Client authority: the relay marks the client as restoring and asks the remaining player for the full state of the game objects; the match resumes when it is confirmed;
- **full-state requests** (a reconnect or a new spectator in client authority) are queued and answered one at a time. A request is complete when **every** connected player except the requester and a client still being restored has called `ConfirmStateSent`; a confirmation from anyone else is ignored, and a player who leaves is no longer waited for;
- **interrupted restore**: if the returning player drops again, the match pauses again; if they quit, the other player wins. If the other player leaves during the restore, the returning player wins. If the other player already left during the pause, the returning player also wins;
- `ENDED` + `Match End Grace` → `MatchFinishedEvent`; the relay and the Unity server save their replay and exit.

## Ping and disconnects

`Ping/PingMonitor.cs`: every peer pings each connection every second; only Ping/Pong reset the timers. Client: no server ping for 3 s → disconnect + `ConnectionLostEvent`. Server: 5 s → the session rule above, then `DisconnectTimeout` to the others.

`DisconnectTimeout` (the PDF's abrupt disconnect) is sent from one place, `NetworkService.RemovePeer`, for **every** abrupt loss: no ping, a connection closed by the transport (TCP, Steam), or important packets that are never acknowledged. On the client, all of those end in `NetworkService.OnConnectionLost(cause)`, which logs the cause and raises `ConnectionLostEvent`.

Before its handshake completes, a client waits `Server Connect Retry Seconds` (30) for a game server, because Unity may still be starting, but only `Matchmaker Connect Seconds` (5) for the matchmaker.

These limits come from table `Network` (`NetworkSettings.LoadFromTable`). The Unity apps read it from `StreamingAssets/Blueprints`; the matchmaker and relays read it from their `Data/Blueprints` folder.

`DisconnectNotify(reason, text)` is the voluntary message (Quit, Banned, MatchEnded, ServerShutdown...), sent Critical plus two Simple copies.

## Chat and bans

`NetworkChat` (root 2): `Submit(text)` is an Authority RPC; on the server `ChatModerator` checks `BannedTermsFilter` (terms from `Data/BannedTerms.txt`, case-insensitive). A hit bans the name forever in `BanRegistry` (`Data/BannedUsers.txt`), kicks the author with reason `Banned` and the term, and publishes nothing. Otherwise `Publish(sender, name, text)` (Everyone RPC) reaches every client as `ChatMessagePublishedEvent`. The matchmaker rejects banned names at handshake, so a banned player cannot queue again.

## Files in chat (O5)

- `ChatFileUploader.Upload(fileName, bytes)` splits the file into `Chat Chunk Bytes` (96) pieces, each a 128-character Base64 string, so every message carries at most 128 bytes of file data. It calls `NetworkChat.SubmitFile(transferID, name, totalBytes, chunkCount)` once and then `SubmitFileChunk(transferID, index, base64)` for `Chat Chunks Per Tick` pieces per tick, all Authority RPCs on the Important-Sortable stream.
- On the server `ChatModerator` checks the name (a banned term bans the sender, like a message), the size (`Max Chat File Bytes`), the chunk count and that every chunk is valid Base64 of the right length, then streams `PublishFile` / `PublishFileChunk` (Everyone RPCs) to all peers.
- `ChatFileStore` on every peer reassembles the pieces and raises `ChatFilePublishedEvent` when the file is complete; `TryGetData` returns the bytes.
- `ChatView` (Unity): a path field and **Send file**; a png/jpg is shown in the chat as soon as it is complete, in its own proportions (`Texture2D.LoadImage` into a `RawImage` with an `AspectRatioFitter`). The last four files are listed with **Save** (to `Downloads\NetBanana`), **View** to show an earlier image again and **Play** for mp3 (written to a temp file and decoded with `UnityWebRequestMultimedia.GetAudioClip`, polled in `Update`).

SyncLab `net-basic` sends 1000 random bytes through the chat and compares them on arrival.

## Replay

"Store all messages and send them again" (Reply.txt F18):

- `ReplayRecorder` stores every primitive message and every mirrored `RPC` call this peer **sent** and **executed** (after decryption and ordering), with time and author. It runs on clients, the relay and the Unity server.
- `ReplayFile` writes them as `*.nbreplay` (magic `NBRP`, version 2, header with authority, transport, players, map, date). Version 1 files stored RPCs as primitive argument messages and are rejected.
- `ReplayPlayer` feeds the records back into the local `ReplicationInbox` at their recorded times. The viewer is a `ReplayViewer`: it accepts every write, sends nothing, and runs only mirrors (recorded requests would otherwise happen twice).
- The end screen's **Download replay** saves the client's recording to `%USERPROFILE%\Downloads\NetBanana\`; **Watch** in the menu plays a file. Servers save theirs in the matchmaker's `Data/Replays/`.

SyncLab `replay` plays a recording in a fresh process and checks the same final state, with the request not executed twice and the mirror and chat line exactly once.
