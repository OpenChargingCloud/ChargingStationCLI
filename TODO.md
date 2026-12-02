# To Do

Work that was decided to come later. Each entry says where its details are.

## Rights of peers (Node-Connections-Concept.md 3.6)

Put back by Achim on 2026-12-02: basic connectivity comes first; the SEND gate and `Probe`
entries agreed with RoamingHub. Round 6 itself is done
(superproject b5e02ed).

- **Inbound SEND messages of OCPP 2.1 are not held to the rights** (3.4, 3.6.4).
  In WWCP_OCPPv2.1 `OCPPAdapter/Incoming/OCPPWebSocketAdapterIN.cs` only requests pass
  `RefusalOf` (the request gate and the login gate); JSON and binary SEND frames pass
  only `SenderRefused`, which checks the sender against the network path, not the
  profile of its login or peer. A login or peer whose profile does not allow a SEND
  action can still send it. OCPP 1.6 has no SEND. Needs a test red before, green after,
  for JSON and binary SEND.
- **`Probe` neutral** (the rest of round 3, 3.3). `ConnectingProtocol.Probe` in WWCP_Node
  `Connecting/ConnectingProtocol.cs` still returns a `HeartbeatProbe` itself when
  `Use == OCPP`. `OCPPConnecting` overrides `Probe` first (WWCP_OCPP), then RoamingHub
  removes the special case from the node.
- **Transactions with several back ends** (3.6.5, question 6 of 3.6.9): who owns a
  transaction, `seqNo` per peer, the per-peer `transactionId` mapping of OCPP 1.6 and
  the comparison of recorded answers of secondaries (EVQITransport 11.4.6). Until then
  a secondary allowed `session:run` gets copies, and its answers are logged and ignored.
  *Decided by Achim 2026-12-02:* there is always an "older" CSMS, never two of exactly
  the same priority, so with several back ends one always comes first and owns the
  transaction. Still open: what follows for `seqNo` per peer, the `transactionId`
  mapping of OCPP 1.6 and the answers of secondaries.
- **The station's Peers tab seen live**: role, effective rights, the choice of rights
  and the profile editor of `peers.json` (WWCP_Node `peersPanel`, shown by the station
  under Configuration > Connections > Peers). So far proved by the API test
  `ThePageOfTheConnections_IsHandedWhatEachPeerMayDo` and WWCP_Node's `peers.test.ts`.
- **Node-Connections-Concept.md brought up to date**: its status line still says
  "rounds 1 to 4A done, round 5 begun", and 3.4 still lists three questions "open, for
  round 2b" that were decided since.

The NTS variables this file listed before - `NTSKEServerURL`, `MinRefresh`/`MaxRefresh`,
`DelayAsymmetry`/`DelayVarAsymmetry`, `SignedResponses` and the group's `Preflight` -
came on 2026-11-07; see [NTS-DeviceModel-Concept.md](NTS-DeviceModel-Concept.md), tables
B.8, B.9 and B.13.
