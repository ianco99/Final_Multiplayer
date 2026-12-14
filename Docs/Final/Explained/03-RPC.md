# RPCs with Harmony and one RPC message per call

Files: `NetBanana/RPC/` — `RPCMapper`, `RPCHarmonyPatch`, `RPCCall`, `RPCCallKind`, `RPCData`; `NetBanana/Messages/` — `ArchitecturalTypes/NetRPC`, `Handlers/RPCHandler`; `NetBanana/Sync/` — `RPCAttribute`, `RPCTarget`, `NetMethodsCache`.

## Declaring

```csharp
[RPC(0, RPCTarget.Authority, PacketMetadata.Critical)]
[MethodImpl(MethodImplOptions.NoInlining)]
public void ReceiveDamage(int amount, int attackerClientID)
```

- Only `void` instance methods of the root class (or its base classes).
- Parameters must be one of the 14 fundamental types: `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `float`, `double`, `decimal`, `bool`, `char`, `string`. No enums, structs, classes or collections: pass ids and numbers. No `ref`/`out`/`in`, no generics, at most 32 parameters.
- `NoInlining` is required and checked: an inlined call never reaches the patched method.
- The flags choose how the call travels: `Simple` (discardable), `Sortable`, `Important`, `ImportantSortable`, `Critical`, plus `Encrypted`. With no flags the RPC is `ImportantSortable`.

## Where the reflection lives

The reflection system only holds the roots. `RPCMapper` keeps no method or type tables: it reaches the root through `NetworkFactory` (`TryGetNetworkID` when sending, `TryGetModel` when receiving) and asks `NetMethodsCache` for the root's class.

`NetMethodsCache` is the counterpart of `NetFieldsCache`: the first time it sees a root type it walks the class and its base classes, validates every `[RPC]` method (it throws on a bad signature or a repeated id) and keeps one `RPCData` per method (`MethodInfo`, id, target, flags, parameter types). After that it finds a method by id (receiving) or by `MethodBase` (sending) in that short list.

`RPCMapper.PatchRPCs` runs when the factory registers a type or a model, and patches every RPC of the root type that Harmony has not patched yet.

## Targets

| Target | Called where the root's authority is | Called anywhere else |
|---|---|---|
| `Authority` (a request) | runs locally | forwarded to the authority, local body skipped |
| `Everyone` (a mirror) | runs locally and is mirrored to everyone else | forwarded to the authority, which runs it and mirrors it |

This is Ian's Request → Accepted pattern: `NetworkChat.Submit` (Authority) validates, then calls `NetworkChat.Publish` (Everyone).

## What Harmony does

`RPCMapper` patches each RPC with a **prefix** (`RPCHarmonyPatch.Prefix`, the only static class, because Harmony needs static patch methods; it only forwards). The prefix asks `RPCMapper.OnLocalInvocation` whether the original body should run: run and mirror, run only, or forward and skip.

When a received call is executed, `RPCMapper` arms a one-shot **invocation token** for that exact instance and method; the prefix consumes it and lets the body run without sending it again. RPCs called *inside* that body (for example the `Announce` inside `RequestColor` in SyncLab, or `DeclareWinner` after a kill) have no token and go out normally. There is no global "suppress" flag.

During execution `NetworkAuthority.InvokingClientID` is the author of the call, so bodies can check identity (`ReceiveDamage` requires `attackerClientID == InvokingClientID` for remote callers).

## On the wire: the `RPC` message

An RPC is an architectural message (`PacketType.RPC = 60`, approved by the teacher). Each call is **one** packet; its tier and `Encrypted` flag are the RPC's flags, and the header `clientID` is the caller.

```
int   pathLength = 2
uint  rootID            path[0]  (root first, then the member, like a field path)
uint  rpcID             path[1]
uint  callID            one counter per sender
int   callerClientID    must equal the header clientID
byte  kind              0 Request (to the authority), 1 Mirror (from the authority)
int   argumentCount     at most 32
per argument:
  byte  tag             the primitive type of the argument (201–214)
  value                 the same bytes that type's Replicate* message writes
```

`NetRPC` writes and reads this layout; the values go through `PrimitiveMessageRegistry`, so the 14 types have a single encoder for fields and for RPCs. Because every argument carries its type, the relay and the replay re-send a call without knowing the method.

| Flags | How the call behaves |
|---|---|
| `Simple` | may be lost; one packet, so a call arrives whole or not at all |
| `Sortable` | may be lost; a call older than the last one executed for the same (caller, root, RPC) is dropped |
| `Important` | resent until acknowledged; calls may run in a different order than they were sent |
| `ImportantSortable` | resent until acknowledged; calls run in send order |
| `Critical` | like `ImportantSortable`, sent immediately and kept |
| `Encrypted` | combines with any of the above; `RPC` has its own keys and IV sequences |

`RPCHandler` loads the message, drops it if it is malformed or if its caller is not the packet's client (a server has already replaced the header id with the connection's real client), and puts an `RPCCall` in the `ReplicationInbox`. Field writes and calls share that queue, so they run in the order they were delivered.

## Receive checks

- A `Request` reaching a peer that is not the root's authority is dropped and logged.
- A `Mirror` whose caller is not the root's authority, or that reaches the authority itself, is dropped.
- The arguments must match the method's parameter types exactly (`RPCCall.HasArgumentsOf`).
- Spectators may only call chat RPCs.
- Replay viewers run only mirrors, never recorded requests (otherwise a chat line or damage would happen twice). The recorder stores each executed or sent mirror as its `RPC` message.
- The relay forwards a request to the root's owner and a mirror from the owner to everyone else, without running either.
