# To Do

Work that is still open or decided to come later. Completed rounds (peers and
rights, OCPP-neutral `WWCP_Node`, NTS device model variables, and Charging
Tickets rounds K1–K5) are in git history and [`docs/concepts/`](docs/concepts/).

## Charging tickets offline at the station (Whitepapers, ChargingTickets section 10)

Rounds K1–K5 (OCPP 2.1/1.6 `SetTicketIssuers`/`SetTicketStatus`,
`OfflineTicketCheck`, station state and narrowed limits, station key certified
as `ChargingTicketCertificate`, and NFC/BLE transport + stop flow against
simulated phones) are built. Still open:

- **K6 — real hardware drivers:** implementations behind `INFCCard` (NFC reader
  over PC/SC) and `IBLEConnection` (GATT server over BlueZ), with their
  configuration and web page.
- **Older JSON ticket model in `WWCP_OCPP 2.1`**
  (`VendorExtensions/ChargingTicketsExtensions`): marked `[Obsolete]` in
  `WWCP_OCPP 455ffdd6`, kept until Achim has decided whether to remove it.
- **Signed station response to the app:** stays unsigned in 0.4; the paper
  names it in section 13.
- **Meter values over BLE (future idea, Achim 2026-12-08):** indicate the
  signed meter values of a running charge on the `Result` characteristic, each
  as `{"meter": "OCMF|{payload}|{signature}"}`, framed as the answer (section
  10.7 names meter values there and not how).

## Local app authentication (`LocalAppHTTPAPI`)

`POST /localStart` and the WebSocket `/localApp` currently accept a bare card
UID without proving who holds it, which is fine on loopback and exposed on an
open WLAN. Authentication (one-time password, certificate, or
challenge-response) is still to come; requests carrying one are refused until
it is implemented.

## Full reachability check for changed time servers (Whitepapers, NTSClientConfiguration.md 8 and 13)

The lighter DNS-resolution check (`WWCPNode.LegalTimeServersAfterAsync`,
`QuorumLost` / `TimeServersLost`) and the root-CA deletion check
(`WWCP_Node` `TimeServersWithout`) are built. What follows is the full
handshake check for the `legal` group, should it be needed later.

Only the legal group is checked. Before a change is put into effect, each
changed server (address, port, mode, pins, SSH) gets a handshake without
stepping the clock. The change is refused when the group would reach fewer
servers than its quorum afterwards, while it reaches enough now. Other groups
are not checked. A refusal may block intermediate steps in OCPP 1.6, which
Achim accepted.

What it needs (found while building the root check):

- A candidate configuration that the per-server lookups of the node see
  (`EntryOf`, `PinsOf`, `SSHOf`, `KeyExchangeHostOf`, AEAD and refresh),
  without leaking into timers or the time engine.
- A handshake without memory, for TLS and for SSH:
  - TLS: `JudgeServer` with `Remember: false`, no `Learn`, and no
    `RememberShown`.
  - SSH: `JudgeTimeServerHostKey` without `KnownServers.Observe`, without
    logging and without telling the CSMS.
  - Neither may write to the metrological log.
- An isolated key exchange that leaves `timeEngine.KeyExchanges` alone
  (`TestTimeServerAsync` goes through `MeasureSingleServer` of the engine).
- An asynchronous check before `TryUpdateNTSConfigurations` takes
  `reconfigureLock` (which is synchronous), called from three places:
  - the NTS page;
  - OCPP 2.1 (`NTSDeviceModel.Writing` `ApplyAsync`);
  - OCPP 1.6 (`NTSDeviceModel.Keys16`).
- Reason code `QuorumLost` (as for the root check, `NTSDeviceModel.QuorumLost`)
  and HTTP 409 on the page.
- Tests against real NTS-KE, NTP over TLS and SSH servers of Norn, as in
  `NTPModesEndToEndTests`.

## Some day

Ideas without a decision to build them, kept so that they are not lost.

- **X.509 certificates in SSH (RFC 6187).** Host and user keys as X.509 chains
  up to a root CA (`x509v3-ssh-rsa`, `x509v3-rsa2048-sha256`,
  `x509v3-ecdsa-sha2-*`), so that an SSH server could be held to a root CA with
  intermediates as a TLS server is. OpenSSH certificates, which Hermod speaks,
  have no chains: a CA is one bare key (`hostCAs`). Only a few implementations
  speak RFC 6187 (PKIX-SSH, Tectia); mainline OpenSSH does not. Noted by Achim
  on 2026-12-09.
