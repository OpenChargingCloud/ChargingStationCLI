# To Do

Work that was decided to come later. Each entry says where its details are.

## Rights of peers ([docs/concepts/Node-Connections-Concept.md](docs/concepts/Node-Connections-Concept.md) 3.6)

Put back by Achim on 2026-12-02: basic connectivity comes first; the SEND gate and `Probe`
entries agreed with RoamingHub. Round 6 itself is done
(superproject b5e02ed). `Probe` neutral came on 2026-12-03 (WWCP_OCPP 52798f7f,
WWCP_Node 1ad9ef4). The same day came the SEND gate - OCPP 2.1 in WWCP_OCPP 92c68e7e
(EMSP CLI session), OCPP 1.6 in WWCP_OCPP 9ad83a71 -, the node's other special cases of
OCPP moved into `OCPPConnecting` (WWCP_Node 84da505, WWCP_OCPP e727f05a), and the Peers tab
was seen live. The two small things found there went on 2026-12-04: "an Observer", in the
node's sentences of a role too (WWCP_Node a09a10e and b352807, WWCP_OCPP 16e24476 and
cf708259), and an entry of the rights
breaks after its colon, so the table of the rights profiles fits its card at 1280 px.

- **Transactions with several back ends** (3.6.5, question 6 of 3.6.9): decided by
  Achim on 2026-12-05, all eleven questions of 3.6.10 as recommended. Round T1a is
  built (WWCP_OCPP c31f3cdb, ChargingStation f282697): a session is a transaction told to its
  owner, the primary, with start and end readings and the OCMF document at the end,
  the owner, `seqNo` per peer and the 1.6 id mapping on disk. A secondary allowed
  `session:run` gets nothing yet.
  - Round T1b is built (WWCP_OCPP f6e6f7f8, ChargingStation d762203): periodic meter
    values while a transaction runs, none by default. It is one setting `meterValues`
    (interval and measurands), said as 1.6 `MeterValueSampleInterval`/`MeterValuesSampledData`,
    2.1 `SampledDataCtrlr` `TxUpdatedInterval`/`TxUpdatedMeasurands`, on the Meters
    page, over the API and as `metervalues` at the console.
  - Round T2 is built (WWCP_Node 7c49805, ChargingStation e177d08): copies to every peer
    that may be sent them, in its version, `seqNo` counted when queued, only of
    transactions that start afterwards, 1.6 ids put in when sent, a refused start drops
    the rest; the token status compared and kept 30 days, shown in the Peers tab and
    over `/api/v1/transactions/tokenStatusDifferences`. Nothing of 3.6.10 is open.

The NTS variables this file listed before - `NTSKEServerURL`, `MinRefresh`/`MaxRefresh`,
`DelayAsymmetry`/`DelayVarAsymmetry`, `SignedResponses` and the group's `Preflight` -
came on 2026-11-07; see [docs/concepts/NTS-DeviceModel-Concept.md](docs/concepts/NTS-DeviceModel-Concept.md), tables
B.8, B.9 and B.13.

## Charging tickets offline at the station (Whitepapers, ChargingTickets section 10)

A station that does not reach its CSMS, or whose driver's phone does not reach the EMSP,
starts a charge on a ticket by itself. The paper is the EMSP CLI session's. Achim decided
the station's side on 2026-12-06:

- **OCPP 2.1**: two messages of their own in WWCP_OCPP, from the CSMS to the station:
  - `SetTicketIssuers` {emsp, issuers [{algorithm, kid, pem}]};
  - `SetTicketStatus` {emsp, status}: `status` holds the bytes the EMSP signed, unchanged.
- **The evidence**: the ticket and the start request go in the customData of the
  TransactionEvent `Started` with `offline` true, and in that event alone. There is no
  message of its own for them. The idToken is the ticket's id as 32 hexadecimal
  characters in lower case, of type `ChargingTicket`, with the EMSP in its additionalInfo.
- **OCPP 1.6**: offline starts are allowed. The idTag is the EMSP and the whole ticket id,
  "DE*GDF*" and 32 hexadecimal characters - 39 characters, beyond CiString20 on purpose
  (Achim, 2026-12-07; first decided as the first 20 hexadecimal characters). The CSMS gives
  the issuers and the status list with the same two messages as over 2.1, and the evidence
  goes in the customData of the StartTransaction, which 1.6 does not know (Achim,
  2026-12-11; section 10.11).
- **NFC**: the AID `F0 4F 43 43 54 4B 54`, without a byte for the version: the answer to
  SELECT says the version. The phone answers by response chaining (`61xx` and GET RESPONSE).
- **BLE**, as the Smartphone session proposed:
  - the service `b4d73cff-3858-4207-a70d-9f49affd77e7`;
  - Challenge `5165c869-edcb-4879-ae43-b94a9820d716`;
  - Request (write) `e9264bd6-2596-4c87-b02d-d013486b2f1d`;
  - Result/Meter (indicate) `e22ed1ab-d92d-4584-b4ba-199d47c5cc40`.
- **Station key**: one of its own per station, not the TLS, SSH or meter key. It is shown on
  the station's page and certified by the CPO through the CSMS, as SignSSHKey does. The
  challenge is a COSE_Sign1 with an x5chain to the CPO's root.
- **Limits are narrowed, not refused**: the station takes the lesser of the ticket's limit
  and its own. It refuses only a ticket that has neither a kWh nor a minutes limit.
- The station's answer to the app stays unsigned in 0.4; the paper names it in section 13.
- **The code that reads and checks tickets** goes to WWCP_CoreData, namespace
  `ChargingTickets`, so that the EMSP and the station check alike. The EMSP CLI session
  moves its classes there after its round F; Achim is asked before that is pushed.

Composite keys (ML-DSA-44 and Ed25519, COSE -58) are in Styx since a6be9f3.

Rounds:

- K1: `SetTicketIssuers` and `SetTicketStatus` in WWCP_OCPP 2.1, as JSON and CBOR, with
  their rights and tests; the idToken type `ChargingTicket` - done (WWCP_OCPP fd1b4484).
  Over OCPP 1.6 too since WWCP_OCPP d7e9146c.
- K2: the start request of version 2 with the station's challenge, and the seven checks of
  section 10.8, given the station's state - done, in WWCP_Core rather than WWCP_CoreData
  (`OfflineTicketCheck`, `TicketIssuerCertificate`, `IOfflineTicketHolder`; WWCP_Core
  5b36bea6).
- K3: the station - done (ChargingStation a36aa36; over OCPP 1.6 since ChargingStation
  8eeee7c).
  - It holds per EMSP the issuers, the status list of the latest `iat` (the newest `iat`
    on disk, its clock never before it) and the tickets it started on.
  - It starts offline within the narrowed limits (kW, minutes, kWh), with the evidence in
    the TransactionEvent.
  - All this is seen on its page, over the API and at the console.
- K4: the station key and the signed challenge - done (ChargingStation 0f5b051, WWCP_Core
  694a2423, WWCP_OCPP 1bcff171).
  - "operator.stationId" names the station in its StationChallenge (COSE_Sign1, ES256);
    without it no challenge is signed.
  - The station key is made on first need and certified by the CPO in SignCertificate of the
    type ChargingTicketCertificate - over OCPP 1.6 as the security extension's certificateType.
    It is asked once a CSMS accepted the station, 30 days before expiry and on
    TriggerMessage SignChargingTicketCertificate (1.6: ExtendedTriggerMessage
    SignChargePointCertificate); a new key only on request.
  - Without a certificate the challenge is signed with the SHA-256 of the public key as kid,
    and the Tickets page warns.
  - The CSMS issues ChargingTicketCertificate since CSMS 6c8770c (CSMSCLI 0229f7b), over
    2.1 and 1.6; it refuses a CSR whose CN does not begin with its own "<country>*<party>*",
    that another station holds a good certificate for, or of a key not on P-256.
- K5: NFC and BLE, against a phone simulated in the tests - done (ChargingStation 0195cfa).
  - NFC: the station is the reader (`NFCTicketReader`, over `INFCCard`): SELECT of
    F0 4F 43 43 54 4B 54, CHALLENGE in command chaining (CLA 90 for all but the last
    piece), GET TICKET in response chaining (61 xx, GET RESPONSE), RESULT; one APDU each
    where the reader takes extended length. A card that does not answer the SELECT with
    90 00 is left alone.
  - BLE: the GATT service (`BLETicketService`, over `IBLEConnection`): a nonce written to
    Challenge, the map to Request in pieces with its length first; the challenge and the
    answer are indicated framed the same way, as a challenge with its chain does not fit
    one indication. ATT errors for a nonce not of 16 bytes, a map over 64 KiB or longer
    than it says, and 0x80 where the station gives no challenge.
  - One challenge per NFC field or BLE connection (`TicketConversation`): a new nonce
    replaces it, a map takes it, the end of the field or connection lets go of it.
  - The stop of section 10.6: a stop request of version 2 with a new challenge, naming the
    start request as sent; refused as BadStartRequest, BadSignature or BadChallenge, a
    charge already over answered NotCharging; the charge ends as Local. The reasons of a
    stop are the station's (`TicketStopRefusal`): WWCP_Core's TicketRefusal has no
    NotCharging, and the station keeps its transport to itself (Achim, 2026-12-08).
- K6: drivers for real hardware behind `INFCCard` and `IBLEConnection` - an NFC reader
  over PC/SC, a GATT server over BlueZ -, and their configuration and page.

Future idea (Achim, 2026-12-08: on the list, nothing built): the station indicates the
signed meter values of a charge on the Result characteristic while it runs, each as
`{"meter": "OCMF|{payload}|{signature}"}`, framed as the answer - as the Smartphone session
proposes; the paper's section 10.7 names meter values there and not how.

Answered:

- how a station of OCPP 1.6 is given the issuers and the status list, and where its evidence
  goes: see OCPP 1.6 above (WWCP_OCPP d7e9146c, ChargingStation 8eeee7c);
- the Smartphone session's app refused a challenge without an x5chain, which a station
  whose key is not yet certified signs with a kid alone (K4): it now reads it and takes the
  station as not proven, its signature checked once the key is known (Smartphone 1360bbd);
- section 10.7 said the map is written with its length first, and not that the challenge
  and the answer are indicated so, as the station and the Smartphone app frame them: it says
  so now, with one challenge per connection and the ATT errors of a write the station does
  not take (Whitepapers 9bae0ac);
- how a phone that is offline knows the CPO's roots: the EMSP hands out the roots of the CPOs
  it knows, read with the tickets and with every status list; a station the app cannot prove
  there and then is checked once it is online again (Achim, 2026-12-11; Whitepapers cdaaf09).

Open:

- what becomes of the older JSON ticket model in WWCP_OCPP 2.1
  (`VendorExtensions/ChargingTicketsExtensions`), which is not this paper's: marked [Obsolete]
  in WWCP_OCPP 455ffdd6, kept until Achim has looked at it (2026-12-11).

## What the node still knows of OCPP by name ([docs/concepts/Node-Connections-Concept.md](docs/concepts/Node-Connections-Concept.md) 3.3)

What it decided by `ConnectionUse.OCPP` is asked of the protocol since WWCP_Node 84da505.
The rest went on 2026-12-05 (WWCP_Node 8317241, WWCP_OCPP 9c39bcc8, and the store's rules
in ChargingStation d7eed16, LocalController a63e439, CSMS 6ebd8f9, Gateway a87fad0, EMSP
bea161a, RoamingHub 0e64520, GridOperator 2c488f8, PKI ccbfb1f, ModbusTLSEnergyMeter
a85dcde; superproject e07e980). Nothing of this section is left:

- Done: `FlushOfflineQueueOf(OCPPVersion)` and `QueueSecurityEvent(OCPPVersion, ...)` are
  hooks of `OCPPConnecting`, no longer of `WWCPNode`. The station and the LC override
  them in their own connecting.
- Done: what the far end of a connection answers to is the protocol's
  (`ConnectingProtocol.FarEndNameOf`): OCPP's says "CSMS", in OCPP 1.6 "CentralSystem".
  Where a protocol has none, the routing is told nothing.
- Done: `ConnectionRules` says what the protocols say of their connections:
  - `PrimaryByItself`: whose back end is the primary by itself;
  - `RoutesOver`: over what a node beyond the other end is reached, which decides
    which connections may carry a `RemoteNodeId`;
  - `Versions`: which versions are spoken. This replaces the switch `OCPP1_6`.

  `OCPPConnecting.Rules` gives OCPP's rules, and a kind narrows them with `with { ... }`.
  The rules are given in the constructor of `ConnectionStore`, so the first read of the
  files holds to them.
- Done: a connection test answers under the key of its connection's protocol, and only
  over a connection.
- Done: `WWCPNode.Connecting` is gone; the node asks `ConnectingOf(Use)`.

## Reachability of changed time servers (Whitepapers, NTSClientConfiguration.md 8 and 13)

Decided by Achim on 2026-12-06, put back the same day as too big for the round it came up
in. On 2026-12-07 Achim chose the smaller alternative below, and it is built:
`WWCPNode.LegalTimeServersAfterAsync` resolves the names of the legal group's servers before a
change on the NTS page or over OCPP is put into effect (`QuorumLost`, `TimeServersLost`,
NTSClientConfiguration.md section 8). What follows is the full check, should it come.

Only the legal group is checked. Before a change is put into effect, each changed server
(address, port, mode, pins, SSH) gets a handshake without stepping the clock. The change is
refused when the group would reach fewer servers than its quorum afterwards, while it reaches
enough now. Other groups are not checked. A refusal may block intermediate steps in OCPP 1.6,
which Achim accepted. The check on deleting a root CA, from the same decision, is built (`QuorumLost`,
`TimeServersLost`; WWCP_Node `TimeServersWithout`).

What it needs, found while building the root check:

- A candidate configuration that the per-server lookups of the node see. Today these lookups
  read the configuration in effect: `EntryOf`, `PinsOf`, `SSHOf`, `KeyExchangeHostOf`,
  AEAD and refresh. The candidate must not leak into timers or into the time engine.
- A handshake without memory, for TLS and for SSH:
  - TLS: `JudgeServer` with `Remember: false`, no `Learn`, and no `RememberShown`.
  - SSH: `JudgeTimeServerHostKey` without `KnownServers.Observe`, without logging and
    without telling the CSMS.
  - Neither may write to the metrological log.
- An isolated key exchange that leaves `timeEngine.KeyExchanges` alone.
  `TestTimeServerAsync` goes through `MeasureSingleServer` of the engine.
- An asynchronous check before `TryUpdateNTSConfigurations` takes `reconfigureLock`, which
  is synchronous. It is called from three places:
  - the NTS page;
  - OCPP 2.1 (`NTSDeviceModel.Writing` `ApplyAsync`);
  - OCPP 1.6 (`NTSDeviceModel.Keys16`).
- Reason code `QuorumLost`, as for the root check (`NTSDeviceModel.QuorumLost`), and
  409 on the page.
- Tests against real NTS-KE, NTP over TLS and SSH servers of Norn, as in
  `NTPModesEndToEndTests`.

A smaller alternative, if the full check stays too big: check only whether the changed
servers of the legal group still resolve by DNS afterwards. This is what DNSClientConfiguration.md
section 8 already does for the NTS-KE servers (`NTSKEUnreachable`). It has no side effects,
but it says nothing about certificates or ports.

## Some day

Ideas without a decision to build them, kept so that they are not lost.

- **X.509 certificates in SSH (RFC 6187).** Host and user keys as X.509 chains up to a root
  CA (`x509v3-ssh-rsa`, `x509v3-rsa2048-sha256`, `x509v3-ecdsa-sha2-*`), so
  that an SSH server could be held to a root CA with intermediates as a TLS server is. OpenSSH
  certificates, which Hermod speaks, have no chains: a CA is one bare key (`hostCAs`). Only a
  few implementations speak RFC 6187 (PKIX-SSH, Tectia); mainline OpenSSH does not. Noted by
  Achim on 2026-12-09.
