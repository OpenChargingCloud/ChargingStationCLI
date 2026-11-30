# Node connections: ports, protocols and outbound connections in WWCP_Node

Draft 0.2, 2026-11-30. Status: the six questions of §6 decided by Achim as recommended, with §3.4 added; round 1 begins.

## 1. Why

The station port of `OCPPServingNode` (WWCP_OCPP_Node; the base of
ChargingStation, LocalController, CSMS and Gateway) and WWCP_Node's
`InboundServer` (f286c41) do the same thing twice: logins, accepted chains,
the door of the port, TLS, SSH sign-ins, start and stop. `InboundServer` was
extracted from the OCPP code in the first place.

Decided so far (Achim, 2026-11-30):

- the OCPP door moves onto `InboundServer`;
- the OCPP fields of `webSocketServer` go into `MessageServerConfiguration`
  for every server, `subprotocols` included;
- the HTTP API and pages are unified later.

Achim's follow-up question: failover, peers and flush on connect, and several
networking nodes, make sense beyond OCPP. A CSMS needs at least two or three
networking nodes (OCPP 1.6, OCPP 2.1, OCPI). Should these be generalised first,
so that round 1 builds nothing that a later round undoes?

This paper answers that question. It was agreed in outline with the sessions
"RoamingHub CLI" (MessageServer d9a5953, a hosted mode for the CSMS planned)
and "Modbus/TLS Energy Meter CLI" (InboundServer, StreamServer f286c41).

## 2. What exists today (origin/master, 2026-11-30)

### 2.1 Inbound

| | `InboundServer` / `MessageServer` (WWCP_Node) | OCPP station port (`OCPPServingNode.OCPPServer.cs`) |
|---|---|---|
| Door | `WebSocketSignIns`, `WebSocketLogins`, `ClientTrustStore`, `LoginSSHSignIns` | the same classes, wired again |
| Who gets in | only written-down inbound connections | also stations without one (`LetInAsStation`, CSMS/LC/GW) |
| Networking nodes | **one** per protocol (`MessageServerProtocol.NetworkingNode`), attached once | **two** (`Node16`, `Node21`), swapped at the EVSE rebuild (`ServeOCPPByTheNewNodes`) |
| Versions on one port | yes, `RouteBySubprotocol` | yes, 1.6 handed on by the 2.1 server |
| Protocols on one port | **no**: each `InboundServer` binds its own port | no |
| Outbound | `MessageServer` sets `MessageConnecting` for its Use | `OCPPConnecting` (its own) |
| Settings | 6 fields, fixed at start | 13 fields, changed live (`TryUpdateOCPPServerConfiguration`) |
| HTTP/3 | always off | by settings |
| Also | none of the extras | TLS start check, daily certificate check, DNS-SD, commissioning on the SSH subsystem |

`MessageServer` and `StreamServer` are `sealed`. There is one server per
`ConnectionUse`.

### 2.2 Outbound: mostly in WWCP_Node already

The station's connection code (peers, key pins, server pins, SSH peers) moved
into WWCP_Node (ChargingStation b544107, WWCP_Node 382f781).

**Generic today:**

- `ConnectionStore`:
  - `peers.json` with embedded endpoints;
  - `authentications.json`;
  - `pinSetSigners.json`.
- `PeerEntry`:
  - kind (a label), role and rights (recorded, not yet enforced);
  - endpoints in order, as alternatives.
- `WWCPNode.Peers.cs`:
  - one live endpoint per peer;
  - failover after `NetworkProfileConnectionAttempts` (default 3) attempts, round-robin;
  - a `FailoverPause` of 30 s after a full round;
  - `ApplyConnectionChanges` takes edits live.
- `WWCPNode.Connections.cs`:
  - connect, `Follow`, Retry-After (at most 5 min), final answers, hang-up;
  - the backoff itself is Hermod's `WebSocketClientReconnectPolicy`.

**OCPP-coloured inside the generic code:**

1. `ConnectionEntry.OCPPVersion` and `PeerEntry.OCPPVersion`. `OCPIVersion` and
   `OpenADRBinding` are separate fields as well.
2. `ConnectionUse` (OCPP, OCPI, Modbus, OpenADR, PKI) is a closed enum, and
   `ConnectTo` branches on it by hand.
3. `IsPrimary` works only for `ConnectionUse.OCPP`, per OCPP version. The
   paper says one primary per station.
4. The offline queue has hooks only, and they are keyed by `OCPPVersion`:
   `FlushOfflineQueueOf`, `QueueSecurityEvent`, `SendWhatWaits`.
   - The queues themselves (`OfflineQueue`, `Outboxes`) live in
     WWCP_OCPP_Common and belong to the OCPP networking nodes.
   - Release is gated on BootNotification Accepted, in
     `OCPPServingNode.Registration.cs`.
5. The connection test sends a hand-written OCPP Heartbeat
   (`TestAsksHeartbeat`).
6. The directory is `ocpp-connections`, and the log tags are "ocpp".

**Genuinely OCPP, and staying there:**

- Registration: BootNotification, Pending/Rejected, Heartbeat.
- The station failover of LC and GW (`OCPPServingNode.Failover.cs`):
  - the sync after a switch (BootNotification and StatusNotifications replayed);
  - sessions bound to their back end;
  - answers on the station's behalf while offline.
- `Targets`, `Gates`, and the `CSMS`/`CentralSystem` alias.

### 2.3 What the multi-homing paper already fixes

EVQITransport chapters 11 and 12 (Whitepapers, decided 2026-11-10, Q13–Q27).
The model is written for OCPP, but nothing in it needs OCPP:

- **Peers and endpoints:** a peer has several endpoints, at most one connected
  at a time. Peers run in parallel, and two peers never share a transport.
- **Roles and rights:** one Primary per station; Secondaries with rights
  profiles.
- **Switchover:** always explicit; an automatic promotion is off by default.
- **Offline queue:** one per peer, never flushed to another peer. A secondary's
  queue is bounded at 10,000 messages or 7 days.
- **Chapter 12, duplicate connections on the server:**
  - identity is the pair (login, networking node);
  - policy Probe by default;
  - continuity token;
  - close codes 4000 and 4001.

## 3. Target model

### 3.1 A protocol declares itself once

A kind of node registers each protocol it speaks with one `NodeProtocol`
(working name; it grows out of `MessageServerProtocol`):

| Member | Today |
|---|---|
| `Use`, `Name` | the same |
| `Versions`, `SubprotocolsOf(version)`, `SshSubsystem` | the same |
| **`NetworkingNodeOf(version)`**, asked anew every time | one `NetworkingNode` func |
| `AttachWebSocketServer(version, settings)` / `AttachSshServer(version)` / **`Detach…`** | attach only |
| **`Connecting`**: the outbound side, `MessageConnecting` by default, `OCPPConnecting` for OCPP | always `MessageConnecting` |
| **`Probe`**: what a connection test asks after the handshake (OCPP: Heartbeat; OCPI: GET versions; none) | hard-coded Heartbeat |
| **`ReadyToSend(peer)`**: when a peer's queue may be released (OCPP: Accepted; default: connected) | OCPP registration |
| **`AfterSwitch(peer, from, to)`**: what a protocol does when a peer's live endpoint changes (OCPP LC/GW: the sync) | in `Failover.cs` |

**Node swap** becomes a protocol operation, `ReplaceNetworkingNodes()`. Every
port and every outbound connection of that protocol follows it. Today this is
two code paths: `ServeOCPPByTheNewNodes` plus `ConnectAgain`.

Agreed with the RoamingHub session (2026-11-30):

- Detaching a server from a networking node calls new `protected virtual`
  `UnwireWebSocketServer`, `UnwireWebSocketClient`, `UnwireSshServer` and
  `UnwireSshClient` of `ANetworkingNode` (WWCP_Core). They are the counterparts
  of the `Wire…` hooks of 1b233de9; otherwise the old node keeps receiving and
  everything is answered twice.
- Re-attaching always goes through `AttachWebSocketServer`/`AttachSshServer`
  or `Connect…`, so that `Wire…` runs at the new node.
- `NetworkingNodeOf(version)` may return the same node every time (OCPI). A
  hook `OnNetworkingNodesReplaced(old, new)` tells whoever wired a node once
  that it was swapped.
- `Probe` of OCPI over a WebSocket or SSH is none for now. There is no
  HTTP `GET versions` on the line.

A CSMS then has three protocols: OCPP 1.6 and 2.1 under one `NodeProtocol`
with one node per version, and OCPI. It may have more later (ISO 15118,
EEBUS).

### 3.2 Ports: one door, several protocols

`InboundServer` becomes the **port**:

- one TCP port and one SSH subsystem set;
- one door: logins, accepted chains, sign-ins;
- one set of settings: `webSocketServer`, including the OCPP fields (see §1).

A port **hosts** one or more protocols. Each protocol's version servers hang
on the listening server through `RouteBySubprotocol`. Over SSH, each subsystem
belongs to its protocol.

- **Most kinds** have one port with one protocol, exactly as today.
- **A CSMS** has one port with OCPP and OCPI. This is the RoamingHub
  session's "hosted mode": no `UseConnections` or `ConnectByItself` of its
  own, and the logins, trust and sign-ins of the host.
- **A second port** only where a section asks for one. Example: OCPI on a
  port of its own for roaming partners.

**Who gets in:** written-down inbound connections by default. A protocol may
let in others (`LetInOthers`, protected virtual); OCPP does so for stations.

The rule "one server per Use" becomes "one hosting per Use". It is kept
across ports and kinds of transport (message or stream).

### 3.3 Outbound: the generic peer, per protocol

What is generic in WWCP_Node becomes protocol-neutral:

1. **Version on the entry:** `ConnectionEntry` and `PeerEntry` carry a
   `ProtocolVersion` (Use plus version string).
   - `ocppVersion`, `ocpiVersion` and `openADRBinding` stay readable in the
     files. They are written as before for as long as old nodes read the files.
2. **Primary per Use:** one Primary per protocol, as the paper has one per
   station for OCPP. `IsPrimary` asks the role, no longer "the oldest
   auto-connect connection".
3. **Offline queue per peer, generic:** a queue of messages per peer, on disk
   where the kind says so.
   - Its bounds: count and age, as the paper says; drop order by class
     (evidence and transactions last).
   - It is released by `ReadyToSend`.
   - OCPP's `OfflineQueue`/`Outboxes` become this queue with OCPP's classes.
     The JSONL files stay as they are.
   - Where it lives: WWCP_CoreData, beside `AWWCPNetworkingNode`, since the
     networking nodes own the queues today.
4. **Connection test with the protocol's `Probe`:** the transport steps stay
   as they are.
5. **Directory and logs:** `ocpp-connections` is read as before and written as
   `connections` once (a migration, as `connections.json` → `peers.json`
   was). Log tags come from the protocol.

Not generalised here, because the paper keeps it so:

- failover **between** peers (switchover is explicit);
- roles and rights enforcement (its own round, after this one).

### 3.4 Logins: which protocols, and what within them

Achim, 2026-11-30: a login is allowed some protocols only, and more than that.
Within a protocol, a login may be restricted further. For example, a support
employee's login gets read-only access to OCPP. The class that keeps the
logins (`WebSocketLogins`, one store per port per §3.2) therefore holds
extensive metadata per login and group. That metadata decides two things:

- **at sign-in:** whether the login may come in at all, over which protocols
  and versions (Use and version, i.e. subprotocol), over which transports
  (WebSocket, SSH, HTTP/3), and by which authentication;
- **after the connection is up:** what it may do there. This is enforced on
  every message, both directions:
  - inbound: what it may ask of this node;
  - outbound: what this node sends to it.

The rights are a profile per protocol, as the multi-homing paper has them for
peers (§11.3.3: outbound and inbound allow-lists, presets, Custom). For OCPP,
for example:

- a ReadOnly preset: Get*, Report*, Notify* and the log, no Set*, Reset or
  RequestStart/StopTransaction;
- the station's support rights: reset, unlock and trigger, each a right of its
  own;
- full access.

A protocol declares the names of its actions and their classes (read or write)
with its `NodeProtocol`. The node checks before a message reaches the
networking node's handler, and answers a refused request the protocol's way
(OCPP: CALLERROR SecurityError). The check also applies to messages a login
sends on through a node.

The **effective right** is the intersection of the login's profile, the peer's
role (§3.3) and, where signed, the signer's role (EVQITransport §7.4). The check is also a query anyone can
call, `MayHandle(login or connection, protocol, action, direction)`, which
answers yes or the reason. The dispatch uses it, and so does a protocol that
bypasses the dispatch, as `OCPIMessaging` does in both directions. Every
refusal is logged with login, protocol and action.

Where it lives:

- the metadata and its checks at sign-in are in WWCP_Node (`WebSocketLogins`,
  `WebSocketSignIns`, `LoginSSHSignIns`);
- the per-message check is in WWCP_CoreData (`AWWCPNetworkingNode`'s dispatch),
  keyed by the connection's login.

When: the per-protocol filter at sign-in comes with round 2, because it only
matters once a port hosts several protocols. The rights profiles and their
enforcement form their own round 2b, right after it.

Still open, for round 2b:

- whether the presets are fixed or editable per node;
- how a login's rights show on the page and in the OCPP Device Model;
- whether a running connection whose rights shrink is cut or only restricted
  from the next message.

### 3.5 What OCPP keeps

Registration, `Failover.cs` (through `AfterSwitch` and `ReadyToSend`),
`Targets`, `Gates`, the `CSMS` alias, and the commissioning subsystem.
`OCPPServingNode` shrinks to these.

## 4. Consequence for round 1 (the door)

With §3.1 and §3.2 in view, OCPP does not need an `OCPPInboundServer` of its
own. It can become a hosting on a port like OCPI, which needs these changes:

- `MessageServer`:
  - takes a node per version;
  - takes its `Connecting` from the protocol;
  - can detach and re-attach.
- `InboundServer`:
  - the ten points agreed with the two sessions: `LetInOthers`, live settings,
    HTTP/3 by settings (`StreamServer` stays off), the TLS start check and
    daily certificate check, `SaysSignIns`, the SSH hooks, DNS-SD, and Start
    and Stop as protected internal;
  - the extended `MessageServerConfiguration` (optional objects per topic,
    missing = today, only what is set is written);
  - the second constructor that takes an existing door.

`OCPPInboundServer` would only be built to be thrown away in round 3.
**Recommendation: skip it.** OCPP goes onto `MessageServer` directly.

## 5. Rounds

| Round | What | Where | Proof |
|---|---|---|---|
| 1 | Door: the `InboundServer` hooks, configuration, `MessageServer` with a node per version, its own `Connecting`, detach/re-attach; OCPP's station port as a `MessageServer` hosting; `OCPPServingNode`'s public surface kept | WWCP_Node, WWCP_OCPP | MessageServerTests, StreamServerTests, ModbusTLSEnergyMeterTests (417), RoamingHubTests/PartnersTests, OCPP 2.1/1.6/bridge, station, LC, CSMS and GW suites; new tests red before, green after |
| 2 | Several protocols per port; hosted mode (with the RoamingHub session); a CSMS with OCPP and OCPI on one port | WWCP_Node, CSMS, RoamingHub | as above, plus CSMS with OCPI |
| 2b | Login metadata: protocols, transports, authentications per login; rights profiles per protocol (presets, Custom); enforcement per message in both directions (§3.4) | WWCP_Node, WWCP_CoreData, WWCP_OCPP | sign-in and per-message refusal tests per protocol; all suites |
| 3 | Outbound neutral: `ProtocolVersion` on entries, primary per Use, generic offline queue, `Probe`, `ReadyToSend`, `AfterSwitch`, `ReplaceNetworkingNodes`, directory migration | WWCP_Node, WWCP_CoreData, WWCP_OCPP | as above; file round-trips of old `peers.json` |
| 4 | HTTP API and pages: `RegisterMessageServerRoutes`, `messageServer.ts` for OCPP | WWCP_Node, WWCP_OCPP, four frontends | frontend suites |

Each round is pushed to origin, git1 and git2 and pinned before the next one
begins. The sessions "RoamingHub CLI" and "Modbus/TLS Energy Meter CLI" get
the shas. The CSMS, LocalController and Gateway sessions are told before
round 1 reaches WWCP_OCPP.

## 6. Questions, decided by Achim 2026-11-30 (all as recommended)

1. **OCPP directly on `MessageServer`** (a node per version, its own
   `Connecting`, swap), instead of an `OCPPInboundServer`?
   *Recommended: yes* (§4).
2. **Several protocols on one port share one door**: one login store and one
   set of accepted chains per port, a login allowed to some protocols only?
   Or one door per protocol on a shared port?
   *Recommended: one door per port.* It is what the hosted mode assumes, and
   it is what the CSMS's `WebSocketLogins` file already is. **Decided, and
   widened:** a login is allowed some protocols only, and is further
   restricted within them (§3.4).
3. **`ConnectionUse`**: stays a closed enum (a new protocol adds a value), or
   becomes an open name? *Recommended: stays an enum.*
4. **Generic offline queue in WWCP_CoreData**, beside the networking nodes,
   or in WWCP_Node? *Recommended: WWCP_CoreData.*
5. **One Primary per protocol**, since the paper has one per station for
   OCPP? *Recommended: yes.*
6. **`ocpp-connections` → `connections`** with a one-time migration in round
   3? *Recommended: yes*, reading the old directory for as long as it exists.
