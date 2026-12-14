# Node connections: ports, protocols and outbound connections in WWCP_Node

Draft 0.5, 2026-12-03. Status: the six questions of §6 decided by Achim as recommended, with §3.4 added; §3.6 (roles and rights of peers) added, its eight questions decided by Achim 2026-12-01 as recommended; **rounds 1 to 6 done** (round 6 on 2026-12-02). What was put back for later is listed in [TODO.md](TODO.md) (§5).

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

*As it was before the rounds; for what changed see §5.*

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
- roles and rights enforcement (its own round, after this one: §3.6).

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

Decided in round 2b (WWCP_Node 11c746d, WWCP_OCPP 3003f1fb):

- **Presets editable per node.** What a protocol brings is written into the
  logins file once and is the node's from then on; `full` every protocol
  has, and it is not changed. A login without rights keeps `full`.
- **Shown on the logins page and in the HTTP API**, which choose a profile
  and the protocols per login and group and edit the profiles; the
  `partners` command says them. They are not shown in the OCPP Device Model.
- **A change holds from the next message**; the connection is not cut. A
  login whose protocol is taken away is let go of.

### 3.5 What OCPP keeps

Registration, `Failover.cs` (through `AfterSwitch` and `ReadyToSend`),
`Targets`, `Gates`, the `CSMS` alias, and the commissioning subsystem.
`OCPPServingNode` shrinks to these.

### 3.6 Roles and rights of peers (outbound connections)

*Decided by Achim 2026-12-01, all eight questions of 3.6.9 as recommended.
OCPP part: ChargingStation CLI session; node part (3.6.7): RoamingHub CLI
session.*

Round 2b holds a **login** (someone who connects to us) to a rights profile.
This section does the same for a **peer** (someone we dial): a CSMS, a Local
Controller, an energy manager, a service back end. EVQITransport §11.3.3
defines the roles and the two allow-lists. `peers.json` already stores both
(`PeerEntry.Role` and `PeerEntry.Rights`, P6). Before round 6 nothing enforced
them, and every connected peer could ask everything and was sent everything.
Since round 6 they are enforced in both directions, the inbound SEND
messages included: they are held to the login gate of 3.6.4 as requests
are, in OCPP 2.1 (WWCP_OCPP 92c68e7e) and 1.6 (9ad83a71); see section 5.

#### 3.6.1 One kind of profile for logins and peers

A peer's rights are a `RightsProfile` of round 2b, with the same entries:

- an action name (`GetVariables`);
- a permission (`*:read`, `reset:run`);
- `*` for everything.

There is no second profile type.

- The **role** names a preset profile. The protocol brings the presets with
  its `NodeProtocol`, next to `readOnly` and `support`.
- The role **`Custom`** takes the peer's own two lists, as `PeerRights` holds
  them today.
- A peer can also name any profile of the node by id (`"rights": "readOnly"`),
  so a support back end that is dialled out to gets the same `readOnly` as a
  support login that comes in.

Direction is seen from this node, as for logins:

- *Inbound:* what the peer may ask of us.
- *Outbound:* what we send to it.

#### 3.6.2 The OCPP presets for peer roles

`OCPPActionPermissions` adds one preset per role of §11.3.3. The lists are
written in the catalogue's permission names, so 2.1 and 1.6 are covered by the
same entries.

| Preset id | Outbound (station → peer) | Inbound (peer → station) |
|---|---|---|
| `peer.primary` | `*` | `*` (still cut by the connection role, EVQITransport §6) |
| `peer.successor` | `*:read`, `session:run` as copies; **not** `Authorize`; `SignCertificate` for its own client certificate | `*:read`, `TriggerMessage` (answered to itself), `GetLog`; `CertificateSigned` of its own certificate; `InstallCertificate` of its own CSMS root CA |
| `peer.observer` | `state:read`, `session:run` as copies, `security:read`, `monitoring:read` | none |
| `peer.energyManager` | `state:read`, `MeterValues` of the EVSEs it limits | `SetChargingProfile:ChargingStationExternalConstraints`, `ClearChargingProfile:ChargingStationExternalConstraints`, `GetCompositeSchedule` |
| `peer.service` | only answers to its own requests | `GetLog`, `GetBaseReport`, `GetVariables` |

- **Qualifiers.** `SetChargingProfile:<purpose>` already works in
  `PeerRights`. It becomes a catalogue entry with a qualifier, the same
  mechanism round 2b uses for charging-profile purposes (`Purpose21`,
  `Purpose16`).
- **"Of its own".** Some entries are not a name check: `CertificateSigned` of
  its own certificate, `InstallCertificate` of its own root CA, `TriggerMessage`
  answered to itself. For these the catalogue gets a **condition**, a delegate
  `(peer, request) → yes / reason`, which OCPP implements. The node only calls
  it.
  - *Decided by Achim 2026-12-02:* OCPP asks no such condition. Whoever may
    install a certificate or a root CA may install any, and breaks its own
    connection if it installs the wrong one. The successor's
    `CertificateSigned` and `InstallCertificate` are name checks; that a
    secondary installs no other certificate than a CSMS root CA stays the
    hard rule of 3.6.3. `TriggerMessage` is answered to the one that asked by
    the station's routing (3.6.5). The node keeps `Condition` for other uses.

#### 3.6.3 What stays the primary's, whatever the list says

EVQITransport §11.3.3 and §11.4.4 reserve some actions for the primary:

- `ChangeAvailability`, `Reset`, `UpdateFirmware`, `SetNetworkProfile`;
- `InstallCertificate` (with the successor exception), security-relevant
  `SetVariables`;
- the configuration and trust anchors of other peers.

These are a **hard rule** in the OCPP gate. A `Custom` list or a named profile
that allows them to a secondary is refused when it is saved, with the reason.
That way the file cannot claim a right the gate would not grant.

#### 3.6.4 Enforcement in OCPP: the gates of round 2b, keyed by connection

Round 2b added two gates:

- `LoginGate` in `OCPPWebSocketAdapterIN`: inbound, refusal as `CALLERROR
  SecurityError`;
- `SendGate` in `OCPPWebSocketAdapterOUT` / `OCPPAdapter`: outbound, holds
  back, and the sender is told why.

Both are attached at the station port, per login.

For peers, both gates are attached **when a connection to a peer is
registered** (the same place round 3 recreates registrations after a primary
switch). They are keyed by the connection's peer instead of its login. The
**effective right** is the intersection of three things:

- the peer's profile (role preset, named profile or `Custom`);
- the connection role (EVQITransport §6);
- for signed messages, the signer's role (§7.4).

That is the same `MayHandle(connection, protocol, action, direction)` as in
§3.4.

What a refusal does:

- **Inbound:** `CALLERROR SecurityError`, naming the peer's profile and the
  missing right, as for logins. It is logged with peer, protocol and action.
- **Outbound:** the message is **not sent and not queued for that peer**. It
  still goes to every peer that may have it. If no peer may have it, the
  sender gets a `Filtered` answer (as round 2b does for a send-on), not an
  exception. Each peer's offline queue (round 3, `PeerQueues`) only ever holds
  what that peer may be sent, so a later role change never releases old
  messages to a peer that was not meant to have them.
- **A role change** (`AfterSwitch`, page, API) takes effect from the next
  message. It is the same answer as for logins: decided in round 2b for
  logins and as Q4 of §3.6.9 for peers, both "from the next message".

#### 3.6.5 Routing that the rights imply

Some rules of §11.4 are routing, not allow-lists. With this round they are
built where they decide **who gets a message**:

1. `Authorize` goes to the primary only (the owner), never to a secondary,
   whatever its list says.
2. A secondary's `TriggerMessage` triggers the message towards that secondary
   only.
3. `FirmwareStatusNotification`, `LogStatusNotification` and `NotifyReport` go
   to the peer that asked.
4. `DataTransfer` goes to the peers whose outbound list names its `vendorId`
   (`DataTransfer:<vendorId>`, a qualifier as in 3.6.2).

The rules for copies of transactions to secondaries are a **later round**
(Q6):

- transaction ownership;
- `seqNo` per peer;
- the per-peer `transactionId` mapping of 1.6;
- recorded answers of secondaries for comparison (§11.4.6).

They are decided in 3.6.10. Since round T1a (WWCP_OCPP c31f3cdb, ChargingStation
f282697) the station tells its transactions to their owner, the primary; since
round T2 every other peer that may be sent them is told copies.

#### 3.6.6 Where it lives

| What | Where |
|---|---|
| Peer presets, qualifiers, "of its own" conditions, primary-only rule, routing of 3.6.5 | WWCP_OCPP_Node (`OCPPActionPermissions`, `OCPPServingNode.Gates.cs`, `OCPPServingNode.Registration.cs`) |
| Gates per connection in the adapters | WWCP_OCPPv2.1 / v1.6 (`LoginGate`/`SendGate` take a connection key instead of only a login) |
| `PeerEntry.Rights` as a profile reference or `Custom` lists; migration of today's `rights` lists; `MayHandle` for connections; refusal on save; page and API | WWCP_Node, see 3.6.7 |
| Station: peers page shows effective rights; `Custom` editor | ChargingStation (after the Node part) |

#### 3.6.7 The node's part (WWCP_Node)

*Written against WWCP_Node 8de24c8.*

**1. Role and rights are two fields.** The **role** stays what it is today:
the peer's position, which decides switchover, the primary per Use (§3.3) and
the routing of 3.6.5. The **rights** decide the two allow-lists. In
`peers.json`, `"rights"` takes one of three forms:

| `"rights"` | Means | Effective profile |
|---|---|---|
| absent or `null` | the role's preset | `peer.<role>` (`peer.successor`, ...) |
| `"readOnly"` (a string) | a named profile of the peer's protocol | that profile |
| `{ "inbound": [...], "outbound": [...] }` | its own lists | an unnamed profile of those lists |

- A **primary** always has `full`. This is as today: `Normalize` already
  removes a primary's lists, and now also removes a named reference, with a
  note.
- The role **`Custom`** has no preset, so it needs one of the two other forms.
  `Custom` without rights is refused when saved.
- A peer whose role changes to anything but primary keeps its rights. Without
  rights of its own, it gets the preset of its new role.
- A primary that becomes a successor (switchover) has no rights of its own
  left, so it gets `peer.successor`.

In code, `PeerEntry.Rights` stays one property. `PeerRights` gets a
`ProfileId`, set for the named form; for its own lists it stays as today.
`WWCPNode.PeerProfileOf(PeerEntry)` resolves the effective `RightsProfile`.

**2. Migration of today's lists.** Today's object form is the third form, so
`peers.json` reads as before and nothing is rewritten for its shape.

- Each entry of today's lists is read with the profile grammar of round 2b:
  `*`, a permission, an action name, and now `Action:Qualifier` (point 4).
- An entry the grammar refuses is **dropped**, with a note in the log naming
  peer and entry. The file is then written once.
- The right only ever gets narrower, never wider.
- Until this round nothing enforced the lists, so no running behaviour is lost.

**3. Where the profiles of peers live.** The profiles of round 2b are in the
logins file of each port (`WebSocketLogins`, one store per port, §3.2). A node
that only dials, like a station towards its CSMS, has no such store for that
protocol, and a peer belongs to no port. So:

- `peers.json` gets `"rightsProfiles"` of its own, in the shape of the logins
  file.
- The protocol's presets are written into it once, as `WritePresets` does for
  logins. That covers the peer presets (`peer.primary` … `peer.service`) and
  also `readOnly` and `support`. After that they are the node's to edit, and
  `full` stays fixed.
- `"rights": "readOnly"` resolves there. A support back end dialled out to and
  a support login coming in thus both start from the same preset, but each
  file keeps its own copy (Q7).

**4. What the protocol brings for the outbound side.** `ConnectingProtocol`
(round 3, one per Use, `SetConnectingOf`) is the outbound counterpart of
`MessageServerProtocol`. It gets four members, all with neutral defaults in
the node:

| Member | Default | OCPP fills it with |
|---|---|---|
| `Actions` (`IReadOnlyList<ActionPermission>`) | none: names only | `OCPPActionPermissions.All` |
| `PeerPresets` (`IReadOnlyList<RightsProfile>`) | none | the five `peer.*` presets of 3.6.2 |
| `WhyPrimaryOnly(Action, Payload)` | `null`: nothing is the primary's | the hard rule of 3.6.3, with its reason |
| `OfItsOwn` conditions | none | see below |

A protocol of a message server that connects by the server's networking
node (OCPI's) has no `ConnectingProtocol` of its own. Its
`MessageServerProtocol` brings `Actions` and `PeerPresets`, and the
`MessageConnecting` the server gives the node hands them on (WWCP_Node
5881a02). Nothing is the primary's there: that rule is OCPP's.

- **Qualifiers.** `ActionPermission` (WWCP_CoreData) gets `Qualifier`, for
  example the purpose `ChargingStationExternalConstraints` of a
  `SetChargingProfile` entry, which its `Where` already matches.
  - `RightsProfile.IsEntry` accepts `Action:Qualifier`.
  - `WhyNot` grants a qualified entry exactly the catalogue entry with that
    qualifier. A bare action name grants all variants, as today.
  - A qualifier the catalogue does not know is refused when the profile is
    saved.
  - The logins of round 2b get qualifiers by the same change.
- **"Of its own".** `ActionPermission` gets `Condition`, a delegate
  `(ConnectionId, PeerId, Payload) → reason or null`.
  - It is asked only after the profile has granted the entry, so it narrows
    and never widens.
  - The node passes ids, not types, because WWCP_CoreData does not know
    `PeerEntry`. OCPP looks up the peer's certificate or root CA itself.

**5. `MayHandle` for connections.** `WWCPNode.WhyMayNotHandle(Connection,
Protocol, Action, Payload, Direction)` keeps its signature, so the OCPP gates
call one method for logins and peers:

1. A connection with a login (`LoginKey`) is checked as in round 2b.
2. A connection without a login is looked up as a peer's connection:
   - one let in as an inbound connection carries its entry id under
     `InboundConnectionKey`, as today;
   - one this node dialled will carry it under a new `ConnectionKey`, set when
     it is dialled, over WebSocket or SSH.

   Then `Connections.PeerOf(entryId)` gives the peer.
3. A connection that is neither may do anything, as today.

For a peer, in this order:

1. If the peer is not the primary, `ConnectingProtocol.WhyPrimaryOnly`
   decides first.
2. Then the effective profile's `WhyNot`, with the catalogue
   `ConnectingProtocol.Actions`.
3. Then the entry's `Condition`.

The connection role (EVQITransport §6) and the signer's role (§7.4) stay
where they are checked today, in OCPP. The intersection of 3.6.4 is these
checks one after another.

**For the queue.** There is also `WhyMayNotSend(PeerEntry, Protocol, Action,
Payload)`, which needs no connection. A message is asked before it is put in
that peer's queue (`PeerQueues`), so a queue only ever holds what its peer may
have.

**Every refusal is logged** with peer id, protocol and action, under the
protocol's log tags plus `"peers"` and `"rights"`.

**6. Refused when saved.** Peer, profile and role changes are checked with the
peer's Use and its `ConnectingProtocol`. The node refuses with the reason:

- A secondary whose effective profile names a primary-only action, or holds a
  permission that covers one, is refused. The reason names the action. `*`
  is read as everything but the primary's (Q8).
- A change to a profile of `peers.json` that would give a secondary a
  primary-only action is refused, naming the peer that uses it.
- A profile some peer uses cannot be deleted while it is used, as for logins.
- `Custom` without rights is refused.
- An entry, qualifier or condition the catalogue does not know is refused.
  This only applies where the protocol brings a catalogue; without one, names
  are taken as they are, as in round 2b.

A change that **is** saved takes effect from the next message (Q4). The node
raises `OnPeerRightsChanged(peer, before, after)`. The protocol that owns the
queue empties it of what the peer may no longer have and logs every message it
drops.

**7. API and page.**

- **API.** `GET /peers` and `GET /peers/{id}` show `"rights"` as it is
  written, plus a read-only `"effectiveRights"`:
  - the profile id, or `"own"`;
  - the inbound and outbound lists;
  - `primaryOnly`: what the hard rule takes away from a secondary.

  `PUT`/`PATCH` of a peer take `"rights"` in all three forms, and `null` goes
  back to the preset. The profiles of `peers.json` are read and written like
  those in the logins file.
- **Page.** The peers page in WWCP_Node's shared frontend shows the effective
  rights per peer. Its rights field is a choice: the role's preset, a named
  profile, or its own lists. It reuses the profile editor of the logins page
  (`webSocketLogins.ts`) for `peers.json`'s profiles, so the station and every
  other node get it without code of their own.
- **CLI.** The CLI gets `peers rights <id> [<profile> | own <in> <out> | preset]`
  beside the existing peer commands.

**8. What stays out.** Routing (3.6.5), transaction ownership (Q6), and the
gates in the adapters are OCPP's. The node only answers `MayHandle`,
`WhyMayNotSend` and `PeerProfileOf`, and keeps the file, the page and the API.

#### 3.6.8 Proof

- **OCPP 2.1 and 1.6.** Per preset:
  - an allowed and a refused request inbound (SecurityError);
  - an allowed and a held-back message outbound (not sent, not queued);
  - a successor's `InstallCertificate` of a CSMS root CA, and of any other
    certificate type (refused: 3.6.3);
  - an energy manager's `SetChargingProfile` with
    `ChargingStationExternalConstraints` and with `TxProfile`;
  - `TriggerMessage` of a secondary answered to it alone.
- **Station.** With a primary and an observer:
  - a `Reset` from the observer is refused;
  - its offline queue holds only status and transaction copies;
  - after a switch the new roles take effect from the next message.
- **LC.** The uplink peer as primary is unchanged.
- **Node (WWCP_Node_Tests, with a test protocol, no OCPP).**
  - The three forms of `"rights"` read, written and resolved; `Custom`
    without rights refused.
  - Today's lists read unchanged; an entry the grammar refuses is dropped with
    a note.
  - A primary-only action refused for a secondary when saved, and the same
    profile accepted for the primary; deleting a used profile refused.
  - `MayHandle` of a dialled connection, of an inbound connection entry and of
    a login, each allowed and refused; a qualified entry and a condition.
  - `WhyMayNotSend` before the queue; `OnPeerRightsChanged` after a saved
    change.
  - API and page: `effectiveRights`, the three forms over `PUT`.
- **All suites.** Each new test is red before and green after.

#### 3.6.9 Questions, decided by Achim 2026-12-01 (all as recommended)

1. **One profile type for logins and peers.** Should role presets, named
   profiles and `Custom` all be `RightsProfile`s, or should peers keep separate
   `PeerRights` lists? *Recommended: one type* (3.6.1).
2. **Primary-only actions as a hard rule**, refused when saved even under
   `Custom`? *Recommended: yes* (3.6.3).
3. **A refused outbound message:** dropped for that peer and not queued, with
   `Filtered` only when no peer may have it? *Recommended: yes* (3.6.4).
4. **A role change on a running connection:** does it take effect from the
   next message, or is the connection cut? *Recommended: next message.*
   Queued messages the new role may not have are dropped and logged.
5. **Preset ids:** `peer.primary` … `peer.service`, beside `readOnly` and
   `support`, all editable as in round 2b, with `full` fixed? *Recommended:
   yes.*
6. **Transaction ownership, per-peer `seqNo`, 1.6 id mapping and comparison:**
   in a later round, with copies and ignored answers until then? *Recommended:
   later.* It is routing of transactions, not rights, and needs its own
   tests.
7. *(added by RoamingHub)* **Where the profiles of peers live:** in
   `peers.json` of their own, written once from the same presets as the
   logins file, or one store of profiles for the whole node, shared by logins
   and peers? *Recommended: in `peers.json`* (3.6.7, point 3). The logins
   store is one per port (§3.2), a node may dial without any port of that
   protocol, and a peer belongs to no port.
8. *(added by RoamingHub)* **`*` for a secondary:** refused when saved, since
   it covers the primary's actions, or read as "everything but the primary's"
   and shown so on the page? *Recommended: read as everything but the
   primary's.* Explicit names and permissions of primary-only actions stay
   refused (3.6.3), and `effectiveRights.primaryOnly` shows what is cut, so
   the file still claims nothing the gate would not grant once read that way.

#### 3.6.10 Transactions with several back ends, decided by Achim 2026-12-05 (all as recommended)

**Where it starts.** The station sends no transaction over OCPP yet. Only
`Authorize` goes out, to the primary (`ChargingStation.Authorization.cs`);
a session stays on the station (kiosk, display, the OCMF documents in
`signed-sessions/`). The copies `session:run` allows a secondary (3.6.2)
therefore carry nothing yet.

**Settled before** by EVQITransport §11.4:

- A transaction is owned by the peer that was primary when it started. Achim
  2026-12-02: there is always an older CSMS, never two of the same priority,
  so one always comes first.
- `seqNo` is counted per peer (2.x); 1.6 maps the internal transaction to
  each peer's `transactionId`.
- The answers of secondaries are recorded for comparison and otherwise
  ignored (§11.4.6).
- Running transactions stay with their owner at a switchover (question 16);
  `AuthorizeFallback` is off by default (question 18).

**Decided now:**

1. **Order.** Round T1: transactions over OCPP with one back end, with the
   owner, `seqNo` per peer and the 1.6 id mapping in the data model from the
   start - trivial with one peer. Round T2: the copies to secondaries.
2. **What goes with them.** The start and end readings of the EVSE meter
   (the Eichrecht wrapper), and at the end its OCMF document: in 2.1 as
   `signedMeterValue`, in 1.6 in `StopTransaction.transactionData`.
   Periodic `MeterValues` only where `SampledDataTxUpdatedInterval` (2.1)
   or `MeterValueSampleInterval` (1.6) is set; none by default.
3. **The owner on disk.** The owner's peer id is stored with the
   transaction, so a restart in the middle of it keeps the owner.
4. **An owner deleted** from `peers.json` while it owns a running
   transaction: the transaction goes to the current primary - for this one
   peer what `TransferOpenTransactions` would do -, logged and reported as a
   security event.
5. **When `seqNo` counts:** when a message is queued for a peer. An overflow
   of a secondary's queue leaves a gap, and `QueueOverflow` says how many
   were dropped. Each peer's copy is signed for itself, as its payload is its
   own. EVQITransport §11.4.2 says accordingly: gap-free but for reported
   overflows (Whitepapers 2bbb557).
6. **A peer allowed copies during a transaction** gets copies only of the
   transactions that start afterwards; its first message of a transaction is
   always `Started`.
7. **OCPP 1.6, a secondary that has not answered `StartTransaction` yet**
   (offline): its `MeterValues` and `StopTransaction` wait in its queue, and
   its id is put in when they are sent. If it refuses the start, or never
   answers within the bounds of its queue, the rest of that transaction is
   dropped for it and logged. The mapping is kept on disk.
8. **Across versions** copies are translated: `Started` ↔
   `StartTransaction`, an `Updated` with meter values ↔ `MeterValues`,
   `Ended` ↔ `StopTransaction`; any other `Updated` does not go to a 1.6
   peer. A migration from 1.6 to 2.1 is the successor's main case.
9. **What is compared:** the token status (`idTokenInfo.status`, in 1.6
   `idTagInfo.status`), per transaction, the owner against each secondary.
   Differences go to one file per day, kept 30 days, and are shown in the
   Peers tab and over the API. A secondary's answer never acts - not even
   through `StopTxOnInvalidId`.
10. **Not in these rounds:** `TransferOpenTransactions`, `KeepPreviousFor`
    and `AuthorizeFallback`.
11. **The station only.** A Local Controller or a Gateway forwards its
    stations' transactions to its primary, as before.

**Built.** Round T1a on 2026-12-05 (WWCP_OCPP c31f3cdb, ChargingStation f282697):

- A session is a transaction, told to the OCPP connection that was primary
  when it began: `TransactionEvent` `Started` and `Ended` with `seqNo`
  in 2.1, `StartTransaction` and `StopTransaction` with the mapped
  `transactionId` in 1.6.
- Start and end carry the readings of the EVSE meter. Where it signs, the
  end waits for it and carries its signed reading and its OCMF document.
- Owner, `seqNo` per peer, the 1.6 id and the token status answered are
  kept in `transactions.json` beside the configuration.
- The messages wait in the node's offline queue (WWCP_OCPP `QueueAsync`,
  `SendQueued`): held until Accepted, in order, tried again.
- A transaction running when the station stopped ends as `PowerLoss` at
  its next start.
- An owner no longer there hands over to the primary now (item 4).

Round T1b on 2026-12-05 (WWCP_OCPP f6e6f7f8, ChargingStation d762203), the
periodic meter values of item 2:

- **One setting**, `meterValues` in the configuration file:
  - `interval` in seconds, 0 (the default) for none;
  - `measurands`, by default `Energy.Active.Import.Register`. Totals only,
    out of `Energy.Active.Import.Register`, `Energy.Active.Export.Register`,
    `Power.Active.Import`, `Current.Import`, `Voltage` and `Frequency`.
- **Said four ways**, each written back into the file and changed by whoever
  may edit `meters`:
  - OCPP 1.6: `MeterValueSampleInterval` and `MeterValuesSampledData`
    (`MeterValuesSampledDataMaxLength` read-only);
  - OCPP 2.1: `SampledDataCtrlr`'s `TxUpdatedInterval` and
    `TxUpdatedMeasurands` (the other variables read-only);
  - the Meters page and `/api/v1/configuration/meterValues`;
  - `metervalues` at the console.
- **While a transaction runs**, its owner is told the meter of its EVSE as
  last read, every interval:
  - 2.1: `TransactionEvent` `Updated` with `MeterValuePeriodic`,
    `Sample.Periodic` and the `seqNo` counted when queued;
  - 1.6: `MeterValues` with the mapped `transactionId`.

  A meter not read since the last sample sends nothing. A changed interval
  applies to running transactions at once, and nothing goes after the end.
- **WWCP_OCPP**: `SampledDataCtrlr` takes an `ISampledDataSource`, as
  the ModbusTLS controller takes its source. The three 1.6 keys are judged as
  the `SampledDataCtrlr` component.

Round T2 on 2026-12-12 (WWCP_Node 7c49805, ChargingStation e177d08), the copies
of items 5 to 9:

- **Who is told copies.** Every enabled peer but the owner that may be sent the
  start of a transaction in its version (`TransactionEvent` or
  `StartTransaction`) - by the presets the successor and the observer, the
  energy manager not (it may be sent `MeterValues` alone), the service none.
  A second back end written as "CSMS" is an observer. Whether a peer may is
  asked when the transaction starts. A peer allowed copies later gets none of
  it, but the next transaction (item 6). Its messages go through the same
  gate as all, so a peer whose rights shrink loses what it may no longer have.
- **What.** The start, the samples and the end, each in the version the peer
  speaks (item 8), with `seqNo` counted per peer when queued (item 5) and in
  1.6 the `transactionId` its own `StartTransaction` got (item 7). The
  peer's queue waits until it accepted the station, as the primary's does; a
  1.6 copy's `MeterValues` and `StopTransaction` wait in it for the answer
  to its start.
- **Refused.** A copy whose start is answered with a `CALLERROR` that says
  it will not take it - `NotImplemented`, `NotSupported`, a violation of
  the format or a `SecurityError`, among others - has the rest of that
  transaction dropped for it, logged (item 7). Not reached, a timeout or an
  `InternalError` are tried again, within the bounds of its queue.
- **Kept until all told.** `transactions.json` keeps for each peer whether
  its end was told, or why its copy was dropped; a transaction is forgotten
  once its owner and every copy took its end, or the peer is gone.
- **The token status compared** (item 9). Once the owner and a copy answered
  the start, their statuses are compared; where they differ, the difference
  goes into `tokenStatusDifferences/yyyy-MM-dd.jsonl` beside the
  configuration, kept 30 days, and a notice is logged. It acts on nothing.
  `GET /api/v1/transactions/tokenStatusDifferences` (`?peer=` for one,
  `connections:read`) says them. The Peers tab shows them under the peer:
  WWCP_Node's `WWCPNode.PeerNotesOf(peer)`, handed to the pages as "notes"
  of the peer, is what any kind of node has to say of a peer beside its
  rights.
- **Mixed versions.** With a station connected over both versions and no
  peer made primary, the owner is the back end in charge of the node of 2.1,
  as everywhere in the station, and the card is asked there; the back end in
  charge of the node of 1.6 is told copies.

All of 3.6.10 is built; `TransferOpenTransactions`, `KeepPreviousFor` and
`AuthorizeFallback` stay out (item 10).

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
| 5 | The apps onto the shared `MessageServer` (Achim, 2026-12-01): EMSP, CSMS (OCPI hosted on its station port), PKI, GridOperator, Modbus, each in its own session; OCPI's protocol declared once in `WWCP_OCPI_Node` | WWCP_OCPI, RoamingHub, the apps | each app's suites; RoamingHubTests |
| 6 | Roles and rights of peers (§3.6): the node's part after round 5 (RoamingHub CLI), the OCPP part (ChargingStation CLI) | WWCP_Node, WWCP_CoreData, WWCP_OCPP, frontends | §3.6.8 |

All six rounds are done (2026-12-02), pinned in ChargingStationCLI b5e02ed
and RoamingHubCLI d8c3639. The CSMS: round 5, OCPI hosted on its station
port, up to CSMSCLI c7b33bd; round 6, OCPP part, CSMSCLI 456e281; its
interop tests of a station that dials it fd85512, a station turned away
that dials again 2f0c9b2, and a waiting connection saved as it is that is
dialled at once 3d2f6f4. Put back for later by Achim (2026-12-02, basic
connectivity first), with their details in [TODO.md](TODO.md):

- transactions with several back ends (§3.6.5, question 6 of §3.6.9): the
  older CSMS always owns the transaction; `seqNo` per peer, the
  `transactionId` mapping of OCPP 1.6 and the answers of secondaries are
  open.

The CSMS speaks only OCPP 2.1 to stations so far: its configuration takes
"ocpp1.6", but a station of OCPP 1.6 gets HTTP 400 with no log line.
*Decided by Achim 2026-12-03:* the CSMS keeps taking "ocpp1.6" at start and
supports stations of OCPP 1.6; the CSMS CLI session does the work. Done the
same day (WWCP_OCPP 94a258d6, CSMS 0430741, CSMSCLI dfe67e3): cards by the
tokens of the roaming partners, connector n as EVSE n, CSRs to its PKI, and
"ocpp1.6" offered where the file names no subprotocols. GetCertificateStatus,
SignSSHKey, the overlay network and key pins stay OCPP 2.1 only, as 1.6 has
no message for them.

Since then, beyond the rounds (Achim, 2026-12-02): a peer whose only endpoint
gave a final answer (401, 400, 404, an SSH login refused, a back end never
reached) is dialled again after five minutes, then after twice as long, an
hour at most (WWCP_Node d916b69). Saved while it waits, changed or not, it is
dialled at once: somebody who set it right at the far end does not wait for
the while (Achim, 2026-12-03; WWCP_Node 68dfdf6). `Probe` neutral, the rest
of round 3: OCPP's connecting says the Heartbeat a connection test asks, and
the node asks nothing of its own (2026-12-03; WWCP_OCPP 52798f7f, WWCP_Node
1ad9ef4). The rest of the node's special cases of OCPP went the same way:
whether a peer is ready once connected, what is sent when it is, security
events, who is in charge without a role, the names beside a connection's own,
what moves with the primary, the overlay network and whom a server over SSH
does not know are asked of the protocol (WWCP_Node 84da505, WWCP_OCPP e727f05a).
Inbound SEND messages are held to the rights in OCPP 2.1 (WWCP_OCPP 92c68e7e)
and 1.6 (9ad83a71), and the station's Peers tab was seen live (2026-12-03).

What was left went on 2026-12-05 (WWCP_Node 8317241, WWCP_OCPP 9c39bcc8):

- the queue and security-event hooks are `OCPPConnecting`'s;
- the far end's name is the protocol's;
- the connection test's key is its protocol's;
- `WWCPNode.Connecting` is gone;
- whose back end is the primary by itself, over what a node beyond is reached,
  and which versions are spoken are rules of the store: `ConnectionRules`
  `PrimaryByItself`, `RoutesOver` and `Versions`. The store is given them when
  it is made, and OCPP's are `OCPPConnecting.Rules`.

The EMSP's part, beyond the table (Achim, 2026-12-02): a CPO as a peer of
the EMSP is held to rights read with the catalogue of OCPI.
`OCPIMessageServer.Protocol` hands on the presets of the peers (WWCP_OCPI
12c92aba). The EMSP brings `peer.observer` and `peer.service`, both with
every right as before (EMSP 8a61aa1, EMSPCLI 0b3f7f3). The node makes a
CPO it connects to by itself (`AutoConnect`) an Observer and any other a
Service; a primary by itself is OCPP's alone, as `OCPPConnecting.Rules` says
(`ConnectionRules.PrimaryByItself`, 2026-12-05).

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
