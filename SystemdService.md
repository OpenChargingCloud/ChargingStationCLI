# The charging station as a systemd service

How to run ChargingStationCLI on a Linux machine as a service that systemd
starts at boot, restarts after a crash and stops cleanly. The unit is not
written by hand: the program writes its own with `--systemd-unit`, and
[deploy/chargingstationcli.service](deploy/chargingstationcli.service) is
what it writes for a command line without further switches.


## What the unit does

- **`Type=notify`.** The station tells systemd `READY=1` once it listens, and
  `STOPPING=1` as soon as it is asked to stop, so `systemctl start` - and every
  unit ordered after it - waits for the station rather than for the process.
  `systemctl status` shows what the station last said of itself.
- **Watchdog.** Give the unit `WatchdogSec=30s` (it carries the line as a
  comment; see step 4 for a drop-in that outlives a unit written again), and
  the station sends
  `WATCHDOG=1` every half of that interval until it stops; systemd kills and
  restarts it when the messages stay away. The messages come from a timer of
  the process: they prove that the process and its thread pool still run, not
  that every server of the station answers.
- **Restarts.** A crash is restarted after five seconds. Exit codes 1 and 2
  are not: a configuration or command line the station refused, or a port
  somebody else holds, would fail the same way at every start. The reason is
  in the journal.
- **Its own directories.** Everything the station keeps - its configuration
  file, accounts, certificates and SSH host key - goes to
  `/var/lib/chargingstationcli`, its log files to `/var/log/chargingstationcli`,
  both readable by the service alone (0700). Nothing else on the machine is
  writable for it.
- **Its own user.** `DynamicUser=yes`: systemd makes up a user for the
  service at every start. There is no account to create.
- **Hardened.** `ProtectSystem=strict`, `ProtectHome=yes`, `PrivateTmp=yes`,
  `NoNewPrivileges=yes`, no capabilities, and the address families IPv4, IPv6,
  Unix and Netlink only. Where a port below 1024 is asked for (`--port 443`,
  `--redirect-port 80`), the unit gives the station `CAP_NET_BIND_SERVICE`;
  where `--v2g` is, `AF_PACKET` and `CAP_NET_RAW` for SLAC (see the last
  section) - and nothing else.
- **No prompt at the console.** Started by systemd, the station has no
  command line at its console. The command line is served over SSH alone, on
  the addresses the web interface listens on, at port 22348 by default (20000
  above the web interface's port; `--ssh-port` moves it).


## Installing

### 1. Publish the program

On any machine with the .NET 11 SDK and Node.js (the web interface is built
by npm and embedded into the assembly), from the clone:

```
dotnet publish ChargingStationCLI/ChargingStationCLI.csproj --configuration Release --runtime linux-x64 --output publish/chargingstationcli
```

Use `--runtime linux-arm64` for a 64-bit ARM board. This build needs the
.NET 11 runtime on the target, installed for the whole system as Microsoft's
or the distribution's packages install it. Add `--self-contained` to take the
runtime along instead; the directory then gets larger, and the target needs
no .NET at all.

Copy the directory to `/opt/chargingstationcli` on the target, so that the
program is `/opt/chargingstationcli/ChargingStationCLI` - the path the unit
starts:

```
sudo mkdir -p /opt/chargingstationcli
sudo cp -r publish/chargingstationcli/. /opt/chargingstationcli/
sudo chmod +x /opt/chargingstationcli/ChargingStationCLI
```

### 2. Bring your SSH key

The command line is reached over SSH alone, so let yourself in with your own
key at the first start:

```
sudo mkdir -p /etc/chargingstationcli
sudo cp ~/.ssh/id_ed25519.pub /etc/chargingstationcli/you.pub
```

Without one, the first start makes up a key pair for `root` and writes it,
beside the password of `root`, to `/var/lib/chargingstationcli/first-start.txt`
rather than into the journal: readable by the service and by `root` of the
machine only. Read it, keep what you need, and delete it.

### 3. Write the unit

Give `--systemd-unit` the command line the service is to start with. The
program writes the unit to its output and exits, without starting:

```
sudo /opt/chargingstationcli/ChargingStationCLI --systemd-unit --authorize-ssh-key root=/etc/chargingstationcli/you.pub | sudo tee /etc/systemd/system/chargingstationcli.service
```

Every switch beside `--systemd-unit` ends up in `ExecStart=`: `--any` to be
reachable from other machines, which you will want for a station in the
field - and then HTTPS, or a reverse proxy in front, as
[the README](README.md#reached-over-the-network) describes.

### 4. Start it

```
sudo systemctl daemon-reload
```

For the watchdog, a drop-in, which a unit written again leaves alone
(`systemctl edit` reloads systemd itself when the editor closes):

```
sudo systemctl edit chargingstationcli
```

```
[Service]
WatchdogSec=30s
```

Then:

```
sudo systemctl enable --now chargingstationcli
systemctl status chargingstationcli
journalctl -u chargingstationcli -f
```

`enable` starts it at every boot; `--now` starts it right away. The journal
shows the banner and the log, each entry with its priority, so
`journalctl -u chargingstationcli -p warning` shows the warnings and worse.

### 5. Reach its command line

```
ssh -p 22348 root@<the machine>
```

Without `--any` the station listens on `127.0.0.1` only, so sign in on the
machine itself. `quit` leaves the SSH session; the station keeps running.


## Living with it

- **New certificates.** `sudo systemctl reload chargingstationcli` reads the
  certificates, the connections and the accepted chains again and opens the
  log file anew, without a restart - what certbot's deploy hook wants. The
  ports stay as they are; a new port needs a restart.
- **Another command line.** Write the unit again with the new switches as in
  step 3, then `sudo systemctl daemon-reload` and
  `sudo systemctl restart chargingstationcli`.
- **An update.** `sudo systemctl stop chargingstationcli`, replace the
  contents of `/opt/chargingstationcli` with the new publish, and
  `sudo systemctl start chargingstationcli`. What the station keeps in
  `/var/lib/chargingstationcli` stays.
- **It stays failed.** Exit code 1 or 2 is not restarted;
  `journalctl -u chargingstationcli -e` says why. Put it right, then
  `sudo systemctl restart chargingstationcli`.
- **Removing it.** `sudo systemctl disable --now chargingstationcli`, then
  delete `/etc/systemd/system/chargingstationcli.service` and
  `/opt/chargingstationcli`. What it kept is still in
  `/var/lib/chargingstationcli` and `/var/log/chargingstationcli` until you
  delete those as well.


## systemd holding the ports (`--systemd-socket`)

With a `.socket` unit beside the service, systemd opens the ports itself and
hands them to the station when it starts: a client connecting while the
station restarts waits instead of being refused, and a port below 1024 needs
no capability of the service. Give `--systemd-socket` the same command line
as `--systemd-unit`:

```
sudo /opt/chargingstationcli/ChargingStationCLI --systemd-socket --authorize-ssh-key root=/etc/chargingstationcli/you.pub | sudo tee /etc/systemd/system/chargingstationcli.socket
```

```
sudo systemctl daemon-reload
```

```
sudo systemctl enable --now chargingstationcli.socket chargingstationcli.service
```

The socket unit lists the web interface's port, the SSH port and the
redirect port. A port only the configuration file names - that of the OCPP
station port, say - goes into it by hand, one `ListenStream=` each; a socket
no listener of the station takes is said in the journal.


## The wire below the charging cable (`--v2g`)

SLAC on a powerline modem reads and writes raw Ethernet frames: an
`AF_PACKET` socket, and `CAP_NET_RAW` for it. Where the command line given to
`--systemd-unit` brings up V2G - `--v2g`, `--v2g-interface`, `--v2g-port`,
`--v2g-cert` or `--v2g-loopback` - the unit says both itself:

```
# SLAC (--v2g) reads and writes raw Ethernet frames on the powerline modem's
# interface.
RestrictAddressFamilies=AF_INET AF_INET6 AF_UNIX AF_NETLINK AF_PACKET
AmbientCapabilities=CAP_NET_RAW
CapabilityBoundingSet=CAP_NET_RAW
```

With `--slac-udp`, SLAC runs over a simulated medium on UDP, and the unit
stays without them.

Where V2G is switched on in the `"v2g"` section of the configuration file or
on the V2G page instead, the unit cannot know it when it is written. Then add
a drop-in rather than editing the unit, so that a unit written again keeps
it:

```
sudo systemctl edit chargingstationcli
```

```
[Service]
RestrictAddressFamilies=AF_INET AF_INET6 AF_UNIX AF_NETLINK AF_PACKET
AmbientCapabilities=CAP_NET_RAW
CapabilityBoundingSet=CAP_NET_RAW
```

systemd adds these to what the unit says: the address families and
capabilities of several lines are merged, so `CAP_NET_BIND_SERVICE`, where the
unit gives it for a port below 1024, stays. `PrivateDevices=yes` concerns
`/dev` and leaves the network interfaces alone, so the powerline modem's
interface stays visible.
