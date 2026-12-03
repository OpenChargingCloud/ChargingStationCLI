# To Do

Work that was decided to come later. Each entry says where its details are.

## Rights of peers (Node-Connections-Concept.md 3.6)

Put back by Achim on 2026-12-02: basic connectivity comes first; the SEND gate and `Probe`
entries agreed with RoamingHub. Round 6 itself is done
(superproject b5e02ed). `Probe` neutral came on 2026-12-03 (WWCP_OCPP 52798f7f,
WWCP_Node 1ad9ef4). The same day came the SEND gate - OCPP 2.1 in WWCP_OCPP 92c68e7e
(EMSP CLI session), OCPP 1.6 in WWCP_OCPP 9ad83a71 -, the node's other special cases of
OCPP moved into `OCPPConnecting` (WWCP_Node 84da505, WWCP_OCPP e727f05a), and the Peers tab
was seen live.

- **Transactions with several back ends** (3.6.5, question 6 of 3.6.9): who owns a
  transaction, `seqNo` per peer, the per-peer `transactionId` mapping of OCPP 1.6 and
  the comparison of recorded answers of secondaries (EVQITransport 11.4.6). Until then
  a secondary allowed `session:run` gets copies, and its answers are logged and ignored.
  *Decided by Achim 2026-12-02:* there is always an "older" CSMS, never two of exactly
  the same priority, so with several back ends one always comes first and owns the
  transaction. Still open: what follows for `seqNo` per peer, the `transactionId`
  mapping of OCPP 1.6 and the answers of secondaries.
- **Two small things on the station's Peers tab** (WWCP_Node `peersPanel`), found when
  it was seen live on 2026-12-03 against a real station: a scratch test kept a station
  with three back ends up, signed in over HTTP, and a local proxy added its session
  cookie, so no password was typed. Role, effective rights, the choice of rights, the
  profile editor, the refusal of `support` for an observer (reset is the primary's)
  and of removing a profile a peer has all worked, and `peers.json` said so.
  - The heading of the rights form says "a Observer": "an" before a vowel.
  - At 1280 px the table of the rights profiles is 1015 px wide in a 937 px frame: its
    Settings and Remove buttons are reached only by scrolling sideways. At 375 px both
    tables scroll in their frames, as on the other pages, and the page does not.

The NTS variables this file listed before - `NTSKEServerURL`, `MinRefresh`/`MaxRefresh`,
`DelayAsymmetry`/`DelayVarAsymmetry`, `SignedResponses` and the group's `Preflight` -
came on 2026-11-07; see [NTS-DeviceModel-Concept.md](NTS-DeviceModel-Concept.md), tables
B.8, B.9 and B.13.

## What the node still knows of OCPP by name (Node-Connections-Concept.md 3.3)

What it decided by `ConnectionUse.OCPP` is asked of the protocol since WWCP_Node 84da505.
Left, as hooks the station and the local controller override or as rules of the store:

- `WWCPNode.FlushOfflineQueueOf(OCPPVersion)` and `QueueSecurityEvent(OCPPVersion, ...)`,
  which OCPP's connecting calls; the station and the LC override them.
- `WWCPNode.FarEndNameOf` falls back to "CSMS" / "CentralSystem" (the LC overrides it).
- `ConnectionStore` and `ConnectionRules`: the primary is OCPP's alone (decided), a
  `RemoteNodeId` only for OCPP, the OCPP 1.6 switch.
- A connection test made of a URL alone answers under the key "ocpp".
- `WWCPNode.Connecting` is OCPP's connecting.
