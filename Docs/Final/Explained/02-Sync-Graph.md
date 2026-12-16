# The sync graph: roots, diff, inbox, binder

Files: `NetBanana/Sync/` — `NetAttribute`, `NetFieldsCache`, `SyncPath`, `RootSnapshot`, `Node`, `ReplicationMessage`, `ReplicationInbox`, `ReplicationBinder`, `SnapshotTaker`.

## Roots

A root is the top object of a synced graph (`PlayerModel`, `NetworkSession`, ...). `SnapshotTaker` keeps references **only to roots**, in `rootByID`; everything below is reached by walking fields from the root each time. Each root has a `uint` id, the first segment of every path:

| Ids | Roots | Who registers them |
|---|---|---|
| 0, 1, 2 | registry, session, chat | `NetworkService.Init`, always in this fixed order (like `Gameplay.RegisterSystems` in IA-P2) |
| 1000+ | spawned objects | `NetworkFactory` from the `NetworkRegistry` records |
| 100000 + clientID | matchmaker tickets | matchmaker and client at handshake time |

## `NetFieldsCache`

Reads the `[Net]` fields of a type **once** (own and base classes, any visibility, statics ignored), sorts them by id and caches the `FieldInfo`s, so the diff never calls reflection lookups per frame. `Validate` throws a named exception for duplicate ids across the hierarchy (`DuplicateNetworkIDException`), unsupported types such as `HashSet<>` or `object` (`UnsupportedNetworkTypeException`), and types that can reach themselves (`CircularNetworkReferenceException`, Reply.txt 2.4 #8).

## Paths

Every primitive message carries a `uint[]` path: root id, then field ids and element indices. Four values at the top of the `uint` range are reserved markers:

| Marker | Value | Meaning of the message |
|---|---|---|
| `COUNT` | `uint.MaxValue` | int: element count of a List / Queue / Stack / Dictionary |
| `NULL` | `uint.MaxValue − 1` | bool: the reference at this path is null |
| `DIMENSION` | `uint.MaxValue − 2`, then d | int: length of array dimension d |

A dictionary entry `i` is `[..., i, 0] = key`, `[..., i, 1] = value`.

## Push: `RootSnapshot.Diff` ("root snapshot diff")

Walks a root's cached fields. For each leaf it computes a hash and compares it with the hash stored in the sender-side `Node` tree at the last send; a different hash produces one message. Null changes produce `NULL`, size changes `COUNT`/`DIMENSION`. State is never "sent" explicitly: changing a `[Net]` field is enough (Reply.txt §3).

## Flags

A leaf's effective flags are the OR of its own `[Net]` flags and every ancestor's, and the strongest tier wins (Critical > Important-Sortable > Important > Sortable > Simple); `Encrypted` stays if anyone set it. `COUNT`, `NULL` and `DIMENSION` always ride the Important-Sortable stream, and Important leaves under a structural change are promoted to it, because a resize must never overtake the elements it governs. Simple and Sortable leaves are sent once, when their hash changes, and never again: if the last update is lost, the receiver keeps the previous value until the field changes again.

The case that forces this (A3.1 in the plan): `[a,b,c]` → `RemoveRange(1,2)` sends COUNT=1; next tick `Add(x), Add(y)` sends COUNT=3, x, y. If COUNT=1 is lost and resent late on its own stream, the receiver ends with `[a, x, y]` cut back to `[a]`, or `[a, null, null]`. One ordered stream per connection makes it end as `[a, x, y]`. `shapes` checks exactly this.

## Receive: `ReplicationInbox` and `ReplicationBinder`

- **`ReplicationInbox`** holds the primitive messages received during this pull, in arrival order, already decrypted and ordered by the delivery stream.
- **`ReplicationBinder.Apply`** applies one message: follows the path from the root, creates missing objects and collections on demand, writes the value, and **writes structs back up the chain** (a struct inside a list inside a class is copied, changed, and stored back at every level). Queue, Stack and Dictionary are rebuilt from a temporary list once per pull. It also stores the new hash so the value is not echoed back.
- Messages for a root that does not exist yet (a spawn still in flight) wait up to `Pending Root Seconds`, then expire.
- Before applying, `NetworkAuthority.CanAcceptWrite(root, author)` must agree (see `04-Factory-Authority.md`).

Accepted limitation to state at the defence: comparison is by hash (the PDF asks for it), so two different values with the same hash would not be sent.
