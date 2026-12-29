# Charging Station

![The EV charging test environment, the charging station (CS) highlighted](docs/EVChargingTestEnvironment.svg)

[![CI](https://github.com/OpenChargingCloud/ChargingStationCLI/actions/workflows/ci.yml/badge.svg)](https://github.com/OpenChargingCloud/ChargingStationCLI/actions/workflows/ci.yml)
[![Nightly](https://github.com/OpenChargingCloud/ChargingStationCLI/actions/workflows/nightly.yml/badge.svg)](https://github.com/OpenChargingCloud/ChargingStationCLI/actions/workflows/nightly.yml)

This software implements an EV Charging Station.


### Getting it

The libraries it is built from are submodules, so they have to come along:

```
git clone --recurse-submodules <this repository>
```

If you already cloned it without them:

```
git submodule update --init --recursive
```

They are fetched from GitHub over https, so nothing but git is needed - no
account, no key.

**On Windows**, turn long paths on first:

```
git config --global core.longpaths true
```

The deepest file in the submodules is 154 characters below the clone root, and
under the classic 260-character limit git creates no file whose whole path is
longer than 259, so the root itself may be at most 104 characters long.
`D:\src\ChargingStation` is fine; a checkout nested below
`C:\Users\<you>\AppData\Local\Temp\...` can run out of room, and then the
clone fails halfway through a submodule with `Filename too long` rather than
at the start.

Not globally, but for this clone alone: `git clone -c core.longpaths=true`
is not enough, as it writes the setting into the superproject and into none
of its submodules. Give it to the command that checks the submodules out,
and then write it into each of them, or every later `git status` or `git
pull` in a submodule fails on the same paths:

```
git -c core.longpaths=true submodule update --init --recursive
git submodule foreach --recursive git config core.longpaths true
```

`.gitmodules` cannot say it: git takes no `core.*` setting from it.

Before the first build, fetch the ISO 15118 XML schemas once (ISO publishes
them under a licence that grants use but not redistribution, so they are not
included in the repositories):

```
bash libs/WWCP_ISO15118/tools/download-schemas.sh
```

Then `dotnet build ChargingStationCLI.slnx` and `dotnet run --project
ChargingStationCLI`. The build needs the .NET 11 SDK and Node.js: the web
interface is built by npm and embedded into the assembly, so the station is
one thing to deploy.

On a Linux machine it runs as a systemd service that starts at boot, tells
systemd when it is ready, restarts after a crash and keeps its files where
systemd made room for them: [docs/systemd.md](docs/systemd.md) installs it,
with the unit the program writes itself (`--systemd-unit`).


### Typing at it

Once it is up, the console is a prompt rather than a place that only scrolls:

```
ChargingStation> syncNTS
succeeded after 44 ms: 4 of 4 server(s) answered (2 required), offset +703.0 ms, spread 2.5 ms
  ptbtime1.ptb.de  +702.9 ms, round trip 24.5 ms, key exchange reused
  ptbtime2.ptb.de  +703.0 ms, round trip 23.6 ms, key exchange reused
  ptbtime3.ptb.de  +701.0 ms, round trip 22.8 ms, key exchange reused
  ptbtime4.ptb.de  +703.5 ms, round trip 29.7 ms, key exchange reused
```

`help` lists what can be typed, `quit` leaves, **Tab** completes and **↑**
walks back through what was typed before. `syncNTS` is the first command, and
it is **Sync now** on the **NTS** page, typed: the same group of time servers
is asked, the same entries go into the log, and the same result is left behind
for the page to show. The one entry that differs says who asked — the page
names the account that pressed the button, the prompt says it was somebody at
the command line. Neither of them steps the clock.

With one of the station's time servers after it, it is that server's **Test**
button instead: one server, on the ports it is configured with, and every step
of the key exchange and the time request with when it happened. Only a server
of this station is tested; anything else is answered with the ones there are,
and nothing is asked. `syncNTS` then takes a time server, and **Tab** offers
the station's own as soon as the command is typed, completing as far as their
names agree.

The key exchange is TLS, and the test says what its certificate claims and
whether that held up: the session, then every certificate of the chain as this
machine built it - the server's, the intermediates', the root's - each with
both ends of its validity and the days it has left, the root's SHA-256
fingerprint, and the verdict with its reasons. The root is there as much as the
server's certificate because a root can be pinned, and a pinned root that runs
out stops everything relying on it; which root the chain ends at depends on the
machine's trust store. A certificate that is refused is described just the
same, before the exchange is said to have failed.

```
ChargingStation> syncNTS ptbtime2.ptb.de
ptbtime2.ptb.de answered, 625 ms altogether:
    +2 ms  Asking ptbtime2.ptb.de: key exchange on port 4460, time on port 123, 10 second(s) allowed.
   +56 ms  'ptbtime2.ptb.de' resolves to 192.53.103.104, 2001:0638:0610:be01:0000:0000:0000:0104.
   +56 ms  Key exchange over TLS ...
  +551 ms  Connected to 2001:0638:0610:be01:0000:0000:0000:0104, of 2 address(es) that were offered.
  +552 ms  Where the time went: name 19 ms, TCP 25 ms, TLS 377 ms, key exchange 41 ms.
  +554 ms  TLS 1.3, TLS_AES_128_GCM_SHA256, ALPN ntske/1.
  +559 ms  Server certificate: CN=ptbtime2.ptb.de, for ptbtime2.ptb.de; RSA 3072-bit, sha256RSA; valid 2026-08-09 03:05:52 to 2026-11-07 03:05:51 UTC, 44 day(s) left.
  +559 ms  Intermediate CA: CN=YR1, O=Let's Encrypt, C=US; RSA 2048-bit, sha256RSA; valid 2025-09-03 00:00:00 to 2028-09-02 23:59:59 UTC, 709 day(s) left.
  +559 ms  Intermediate CA: CN=Root YR, O=ISRG, C=US; RSA 4096-bit, sha256RSA; valid 2026-05-13 00:00:00 to 2032-09-02 23:59:59 UTC, 2170 day(s) left.
  +560 ms  Root CA: CN=ISRG Root X1, O=Internet Security Research Group, C=US; RSA 4096-bit, sha256RSA; valid 2015-06-04 11:04:38 to 2035-06-04 11:04:38 UTC, 3175 day(s) left.
  +560 ms  The root's SHA-256 fingerprint: 96bcec06264976f37460779acf28c5a7cfe8a3c0aae11a8ffcee05c0bddf08c6.
  +560 ms  Validated: the chain ends at a root this machine trusts, nothing in it is revoked (asked online), and 'ptbtime2.ptb.de' is one of the server certificate's names.
  +561 ms  The key exchange succeeded: AES_SIV_CMAC_256, 8 cookie(s).
  +561 ms  It named no NTP server of its own, so the time is asked of this host.
  +561 ms  Authenticated NTP request ...
  +623 ms  Answered by [2001:638:610:be01::104]:123; 8 cookie(s) left, and a fresh one came back.
  +623 ms  Round trip 25.0 ms.
  +624 ms  This station's clock is +897.8 ms off what ptbtime2.ptb.de says.
  +624 ms  The clock was not stepped: that is a different thing, with meter readings and certificates hanging off it, and not something a test does by surprise.
```

`evses` says how each EVSE stands right now, as the **EVSEs** page and the
display do: available, charging, reserved or out of service, and while a car is
charging, at what power, since when, how it was started and whose customer it
is. The power is what the EVSE's meter measures where one is read, and the
display's ramp otherwise - and then the line says so, because a console is
where somebody would take it for a measurement.

```
ChargingStation> evses
A  charging at 11 kW of 22 kW, simulated - no meter is read, since 14:02 (0 min), RFID, Elektro Mobil GmbH
B  available, up to 150 kW
```

The station's command line and its commands are the station library's
(`CommandLine/` there), so every program that runs a charging station offers
them, over SSH too, and they are tested with the station.

The log keeps writing while you type, from whichever thread did the thing it is
reporting, and your half-typed line survives it: the line is taken off the
screen, the entry is written whole, and the line comes back with the cursor
where it was.

Where there is no terminal — from a script, under a service manager, in CI, or
with the output going into a file or through `| tee` — there is no prompt, and
the station runs until it is stopped, exactly as it did before.


### Typing at it over SSH

The same prompt is served over SSH, on port 22348 — twenty thousand above the
web interface's — and on the addresses the web interface listens on: the
loopback, or every address with `--any`, and with it the station's files over
SFTP (below). Nothing else is: no shell of the machine, no tunnels.
`--ssh-port` moves it, `--no-ssh` switches it off.

Whoever signs in is an account of the charging station, under its name, with a
key of its own. The first start makes `root`; give it your public key with
that very start - the way recommended:

```
dotnet run --project ChargingStationCLI -- --authorize-ssh-key root=C:\Users\you\.ssh\id_ed25519.pub
```

The private key then stays on your machine, and no console ever shows it.
A first start without `--authorize-ssh-key root=...` makes up a key pair for
`root` instead and prints its private key once: the first-start box names its
fingerprint below the password, and the key follows the box, at the start of
its lines. Save the lines from `-----BEGIN OPENSSH PRIVATE KEY-----` to the
END line as a file only you can read, and sign in with
`ssh -i <file> -p 22348 root@127.0.0.1`, or import the file in PuTTYgen for
PuTTY. Like the password it is kept nowhere - but a console may be kept, by a
service's journal or a redirected output; replace it with your own key and
take it out. `--authorize-ssh-key` also works at any later start.

An OpenSSH `.pub` goes in as it is, and so does what PuTTYgen saves with *Save
public key*. The key is kept with the account, beside its password, and the
`sshKeys` command manages it - at the console, or over SSH for the account
signed in:

```
sshKeys root
sshKeys root add ssh-ed25519 AAAA... you@laptop
sshKeys root remove SHA256:abc
```

`remove` takes the fingerprint `sshKeys` lists, or enough of its beginning, and
locks that key out at once. `apiKeys` does the same for the account's API keys,
and shows a new one once, when it is made. Then:

```
ssh -p 22348 root@127.0.0.1
```

or, in PuTTY, host `127.0.0.1`, port `22348`, *Connection → Data → Auto-login
username* `root`, and the private key under *Connection → SSH → Auth →
Credentials*. The first time, PuTTY asks whether to trust the charging
station's host key: the banner prints its fingerprint under `SSH`, to compare
it with.

Everything works as at the console — Tab, the history, the log above the line
being typed — with three differences. `quit`, `exit` and Ctrl+D leave the
session, and the charging station keeps running. The account may do what its
roles let it do on the web interface, and the log names it: "'root' at the
command line over SSH asked this charging station to synchronise its time.",
tagged `cli` and `ssh`. And the session's log starts at the console's level and
is its own: `log debug` shows everything here, `log off` nothing, for this
session alone. `who` says who else is signed in.


### Its files over SFTP

The same port serves SFTP, to the same accounts with the same keys: `sftp`,
`scp` (OpenSSH's speaks SFTP since 9.0), WinSCP or FileZilla.

```
sftp -P 22348 root@127.0.0.1
```

An account sees the folders it may read or write, and nothing else of the
machine - not the configuration file, the accounts, the host key or the
certificates:

| Folder | Shows | Read by | Written by |
|---|---|---|---|
| `/logs` | the day's files of the log | who may read the Logs page | nobody |
| `/logs/metrological` | the day's files of the metrological log and `signing-key.pub.pem` to check them with | as `/logs` | nobody |
| `/logos` | `operator.<ext>`, the operator's logo the display shows | `providers:read` | `providers:edit` - the CPO, the installer |
| `/logos/providers` | `<provider id>.<ext>`, a provider's logo | `providers:read` | `providers:edit` |

What a logo may be, and how the display shows it, is in the charging station's
own README, under "Operator and providers"; the areas and what is logged of
them in WWCP_Node's, under "Files over SFTP".

SFTP is served wherever the SSH server is. `"ssh": { "sftp": false }` in the
configuration file, or the checkbox on the SSH server page, switches it off for
the next session, and ends the ones open; the command line is still served.


### Commissioning over SSH

A commissioning tool may speak OCPP 2.1 to the station on the same port, where
`"commissioning": { "enabled": true }` in `configuration.json` or the switch on
the **Commissioning** page says so - at once, without a restart; switched off,
every tool connected is let go of. The banner then says where:

```
  commissioning  ssh://127.0.0.1:22348
                 subsystem ocpp@open.charging.cloud, for commissioning:run
```

The tool signs in as an account with a key of its own, as at the prompt above,
asks for the subsystem `ocpp@open.charging.cloud` and speaks `ocpp2.1` or
`ocpp2.0.1` to the OCPP 2.1 node, `test02`. Only an account that may run
`commissioning` gets it - the installer and the system administrator, unless
the configuration file's roles say otherwise; for any other the subsystem is
not there.

The tool is a networking node of its own, named after its account - never the
CSMS: a request it sends is for the station and is answered to it, and what the
station sends the CSMS, and its answers to the CSMS, still go up the
connections it dials. An account named like the CSMS or like the station, or a
HELLO naming another node than the account, is refused. OCPP 1.6 is not served
this way.


### A back end that connects to the station

Where the station cannot connect to its CSMS or its local controller, they
connect to it: `"webSocketServer": { "enabled": true, "port": 9443 }` in
`configuration.json`, or the **Station port** page, opens a WebSocket server -
switched on and off at once, while another port waits for the next start. One
port serves OCPP 2.1, 2.0.1 and 1.6, by the subprotocol the back end asks for;
without a `port` it is 2351. OCPP stays as it is; only who opens the WebSocket
is the other way round.

Nothing gets in that is not written down, in two places. On the **Connections**
page a connection with **The other end connects** ticked, whose URL ends with
the name the back end comes under (`wss://station.example.org:9443/csms-01`).
And on the **WebSocket logins** page a login of that name, which says what it
signs in with: a password, a one-time password or the key of its client
certificate - or, instead of a login, a certificate of a CA on the **Accepted
chains** page. The connection itself carries no credentials, and is refused
with some. From then on it is one of the station's connections - answered, and
the one in charge where it is the oldest that is switched on. The station
forwards nothing. More in
[the station's README](libs/ChargingStation/README.md#the-station-port-a-back-end-that-connects-to-the-station).


### What the station says no to

A back end that is told *Accepted* relies on it, so the station refuses what it
does not do: smart charging, a local authorization list, publishing firmware
and a few more are answered `NotSupported`. The whole list is in
[the station's README](libs/ChargingStation/README.md#what-the-station-says-no-to).
What it does do, it does at once: a `ChangeAvailability` takes the station or one
of its EVSEs [out of service](libs/ChargingStation/README.md#out-of-service),
`Scheduled` where somebody is charging still.


### The log

Everything that happens is written three times over, because the three answer
different questions. The **console** shows what is going on to whoever is
watching, at the level `--verbose` and `--quiet` choose. The **Logs** page
keeps the last two thousand entries for whoever asks, and loses them when the
process ends. And `logs/` beside the solution keeps one file per day, every
entry down to the debug ones, for the afternoon somebody asks what happened
last night — `--log-file <dir>` puts it elsewhere, `--no-log-file` leaves it
out, and nothing in it is ever deleted.

The days are UTC days, as the timestamps in the files are. A file that cannot
be written is said once on the console rather than once per entry, every entry
after that is tried again, and the first one that makes it is preceded by a
line saying how many are missing.

`logs/metrological/` keeps a fourth record, written by the node below the
station: only what bears on its time — each start and stop, what the clock is
checked against and what every check found, each change to the time servers and
what their certificates were found to be — one `.jsonl` file per UTC day, every
entry chained to the one before it and signed. The key that signs it lies
beside it: `signing-key.pub.pem` checks the signatures, and whoever has
`signing-key.pem` can sign entries of their own, so a copy of `logs/` meant for
somebody else leaves that one file out. `--no-log-file` leaves this record out
too.


### The certificate store

What the station believes, what it presents and what it recognises a server by
lives in `certificates/` beside the configuration file, one file per
certificate, each switched on and off on its own; the **Certificates** page
manages it. `--import-certificate <kind>=<file>` copies one in before the
station starts — `tlsRoot=ca.pem`, say, for a time server whose chain ends at a
root of your own — and may be given several times. `--list-certificates` prints
what is there, `--certificates <dir>` puts the store elsewhere, and `--help`
names the kinds. A protected PKCS#12 is opened with the password in
`CHARGINGSTATION_CERT_PASSWORD`, or with `--certificate-password <pw>`, which
anybody else on the machine can read in the process list. These are every
node's switches, read by WWCP_Node, as is what the console says once the station
is up.


### Reached over the network

On the loopback, as by default, plain HTTP is fine: whoever reaches it is on
the machine already. With `--any` the sign-in's password, every API key and
the session cookie cross the network, and in the clear unless one of two
things is said. Either HTTPS of the station's own:

```
dotnet run --project ChargingStationCLI -- --any --https --import-certificate tlsServerIdentity=C:\certs\station.p12
```

`--https` shows the store's TLS server identity, which `--import-certificate`
puts there at the same start, or the **Server identities** page later;
`--https-cert fullchain.pem --https-key privkey.pem` reads certbot's files
instead, again whenever they change, and `--redirect-port 80` adds a port that
only sends browsers to HTTPS. Or a reverse proxy in front that does the HTTPS,
named with `--trusted-proxy 127.0.0.1` (as often as there are proxies): then the
client the proxy names is who the log and the sign-in's ration of guesses see,
and the session cookie is a secure one where the proxy says its leg was HTTPS.
The `web` section of the configuration file says the same without switches;
the switches win over it. Neither said, the station warns in its log, below its
banner, and above every page to its administrators.


### The local app

Besides the web interface on port 2348 and the display on 2349 (or the port set
on Configuration - Display), the program
opens a third server, for an app on a phone in the station's own network:
`http://127.0.0.1:2350/`, with `POST /localStart`, `POST /localStop/{SessionId}`
and the WebSocket `/localApp`. A card's UID starts a charge there as it would at
a reader, and the answer carries the handle that stops it; nothing else is on
that port, and there is no sign-in on it.

`--local-app-any` puts it on every address, and only it: `--any` does not reach
it, so the administration can stay on the loopback address while the app server
faces the WLAN. `--local-app-port <n>` moves it, `--no-local-app` leaves it out.
A UID is all it takes for now - a one-time password, a certificate, a challenge
and a response are still to come, and a start that carries one is refused until
they are - so on an open network anybody in range can start a charge. What the
server answers, and why, is in
[the station's README](libs/ChargingStation/README.md#the-local-app).


### The wire below the charging cable

`--v2g` brings up the V2G endpoint, SDP and SLAC. On one machine that is
everything for the message exchange and nothing at all for the wire: SDP
discovery, link-local addressing and the interface the powerline modem sits on
only mean something between two machines sharing one Ethernet segment, and
SLAC needs `AF_PACKET` and therefore Linux.

[LinuxTestEnvironment.md](LinuxTestEnvironment.md) sets that up - KVM guests on
a Linux host, a bridge for management and a second, IPv6-only bridge standing
in for the charging cable. The vehicle on the other end of it is
[EVCLI](https://github.com/OpenChargingCloud/EVCLI), which carries the mirror
image of that document.


### Your participation

This software is Open Source under the **Affero GPL 3.0 license**.
We appreciate your participation in this ongoing project, and your help to
improve it and the e-mobility ICT in general. If you find bugs, want to
request a feature or send us a pull request, feel free to use the normal
GitHub features to do so. For this please read the Contributor License
Agreement carefully and send us a signed copy or use a similar free and
open license.
