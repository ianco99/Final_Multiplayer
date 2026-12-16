# Packets, checksums and delivery streams

Files: `NetBanana/Packets/NetworkPacket.cs`, `PacketType.cs`, `PacketMetadata.cs`, `DeliveryTier.cs`, `DeliveryStream.cs`, `Delivery/DeliveryChannel.cs`, `Delivery/IStreamChannel.cs`, `Delivery/SimpleChannel.cs`, `Delivery/ComplexChannel.cs`, `Delivery/ImportantChannel.cs`, `Delivery/ImportantSortableChannel.cs`, `Delivery/ReceiveWindow.cs`, `PacketSender.cs`, `PacketReceiver.cs`.

## Packet layout

```
[isEncrypted byte][int type][int metadata][uint packetID][int clientID][payload][uint checksum1][uint checksum2]
```

- `isEncrypted` is the first byte so the receiver knows, before parsing anything else, whether the payload must be decrypted (Reply.txt 4.1).
- `type` is one of the architectural types (HandshakeClient 0, HandshakeServer 1, Ping 40, Pong 41, DisconnectNotify 50, DisconnectTimeout 51, RPC 60) or one of the 14 primitive `Replicate*` types (201–214). Nothing else exists, and nothing else may be added. `RPC` carries one whole `[RPC]` call (`03-RPC.md`).
- `metadata` is the resolved delivery tier plus `Encrypted`, and `Acknowledge` on acks.
- `packetID` counts per connection and per stream (below). `clientID` is the author of the content; a server overwrites it with the real client id of the connection it came from.
- `CorruptedMessage` no longer exists: `NetworkPacket.TryDeserialize(byte[] data, out NetworkPacket packet)` returns false for anything short, malformed or with a wrong checksum, and `PacketReceiver` counts and drops it.

## Checksums

Two position-sensitive checksums in Ian's bitwise style:

1. **CRC-32**, bit by bit: shift right, and xor with the polynomial when the low bit is 1. Covers everything before it.
2. **Rotate-left-5 xor** over the same bytes plus checksum 1.

The old checksum shifted bytes left by their own value, so most bytes vanished and 63 % of single-bit corruptions passed. CRC-32 catches every single-bit error; `packet-format` flips each of the 232 bits of a sample packet and all are rejected.

On TCP (`TcpTransport.RequiresIntegrityCheck == false`) packets are serialized without the two checksums, as the PDF asks for the TCP matchmaker optional: TCP already guarantees integrity.

## Delivery streams

Each connection (`Peer`) owns one `DeliveryChannel`, which routes every packet by `NetworkPacket.StreamOf` to one of three channels: `SimpleChannel`, `ImportantChannel` and `ImportantSortableChannel`. Each channel keeps its own `packetID` counter and its own receive state; the two reliable ones share the ack, resend and give-up handling through the base class `ComplexChannel`:

| Stream | Tiers | Sender | Receiver |
|---|---|---|---|
| Simple stream | Simple, Sortable | send once | Simple: always execute. Sortable: execute only if newer than the last one applied to the **same sync path** |
| Important stream | Important | keep the packet, resend every `max(2 × RTT, Minimum Resend Seconds)` until acked | ack every copy (duplicates too), execute each id once |
| Important-Sortable stream | Important + Sortable, Critical | as Important | ack every copy, execute strictly in id order, hold later ids until the gap fills, then drain only the contiguous run |

- **Critical** = Important-Sortable + sent immediately instead of at the next sync tick + **saved and never deleted** (`DeliveryChannel.SavedCriticals`).
- **Important wins over Simple** when both flags are set (Reply.txt 2.2 #11): `NetworkPacket.ResolveTier` checks the strongest tier first.
- Because ids are per stream **and per connection**, a message sent only to client A never leaves a hole in client B's stream (the stall described in `TEST_ANALYSIS_SpawnRequest_Drop.md`).
- If an Important packet is not acked within `Important Give Up Seconds`, the connection is treated as dead and closed through the abrupt-disconnect path; nothing is silently dropped while the connection lives. Before the handshake completes the limit is `Server Connect Retry Seconds` (30), so a client can start before its server finishes booting.

`delivery` (SyncLab) pushes thousands of messages per tier through a lossy in-process link (20 % loss, 10 % duplicates, reordering) and checks exactly-once, order, and that nothing is left pending.
