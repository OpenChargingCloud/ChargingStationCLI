# To Do

Work that was decided to come later. Each entry says where its details are.

## Rights of peers (Node-Connections-Concept.md 3.6)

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
  - Round T2: the copies to secondaries - `seqNo` counted when queued, copies only of
    transactions that start afterwards, 1.6 ids put in when sent, translation across
    versions, the token status compared and kept 30 days, shown in the Peers tab.

The NTS variables this file listed before - `NTSKEServerURL`, `MinRefresh`/`MaxRefresh`,
`DelayAsymmetry`/`DelayVarAsymmetry`, `SignedResponses` and the group's `Preflight` -
came on 2026-11-07; see [NTS-DeviceModel-Concept.md](NTS-DeviceModel-Concept.md), tables
B.8, B.9 and B.13.

## What the node still knows of OCPP by name (Node-Connections-Concept.md 3.3)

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
