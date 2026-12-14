# Running ChargingStationCLI under systemd

How to install the charging station as a systemd service on a Linux machine:
published once, started at boot, restarted after a crash, stopped with the
machine, and reached over SSH and its web interface rather than at a console.
The unit is not written by hand: the program writes its own with
`--systemd-unit`, and [`deploy/chargingstationcli.service`](../deploy/chargingstationcli.service)
is what it writes for a command line without further switches.

What the station does when systemd starts it is what every node of WWCP_Node
does, and is explained under "Running under systemd" in
[`libs/WWCP_Node/README.md`](../libs/WWCP_Node/README.md). In short:

- **`Type=notify`.** The station tells systemd `READY=1` once it listens, and
  `STOPPING=1` as soon as it is asked to stop, so `systemctl start` - and every
  unit ordered after it - waits for the station rather than for the process.
  `systemctl status` shows where it listens.
- **A watchdog**, where the unit asks for one (step 5).
- **Restarts.** A crash is restarted after five seconds. Exit codes 1 and 2
  are not: a configuration or command line the station refused, or a port
  somebody else holds, would fail the same way at every start.
- **Its own user and directories.** `DynamicUser=yes`: systemd makes up a
  user at every start. What the station keeps - its configuration file,
  accounts, certificates and SSH host key - goes to
  `/var/lib/chargingstationcli`, its log files to `/var/log/chargingstationcli`,
  both readable by the service alone. Nothing else on the machine is writable
  for it (`ProtectSystem=strict`, `ProtectHome=yes`, `PrivateTmp=yes`,
  `NoNewPrivileges=yes`).
- **No capabilities**, but those the command line asks for: `CAP_NET_BIND_SERVICE`
  for a port below 1024, `AF_PACKET` and `CAP_NET_RAW` for `--v2g`.
- **No prompt at the console.** Its command line is served over SSH alone,
  at port 22348 by default (20000 above the web interface's port;
  `--ssh-port` moves it).

Tried on Debian 13 with systemd 257, in a container
(`docker run --privileged --cgroupns=private --tmpfs /run --tmpfs /run/lock`):
every step below, with and without the socket unit, with SSH on port 22 and
the display on port 80, `systemctl reload`, an update, a port held by another
program, and the removal.


## What you need

- A Linux machine with systemd, x64 or 64-bit ARM.
- **ICU and procps.** On Debian 13: `sudo apt install libicu76 procps`
  (`libicu72` on Debian 12, `libicu74` on Ubuntu 24.04). Without ICU the
  station stops at its first line ("Couldn't find a valid ICU package"); without
  procps there is no `/bin/kill`, which `systemctl reload` runs. A desktop or
  server installation has both; a minimal or container image often has neither.
- The .NET 11 SDK and Node.js wherever you build it - on that machine, or on
  Windows or another Linux machine. Nothing of .NET needs to be installed on
  the target when the station is published self-contained.
- An SSH key of your own, to sign in to the station's command line with.


## 1. Publish

From the repository root - on Windows as well, for Linux:

```
dotnet publish ChargingStationCLI/ChargingStationCLI.csproj --configuration Release --runtime linux-x64 --self-contained --output publish/chargingstationcli
```

The web interface is built by npm and embedded into the assembly, so the
directory is everything the station needs. Use `--runtime linux-arm64` for a
64-bit ARM board. Without `--self-contained` the directory is smaller, and the
target needs the .NET 11 runtime installed for the whole system.

Copy the directory to `/opt/chargingstationcli` on the target, so that the
program is `/opt/chargingstationcli/cloud.charging.open.ChargingStation` - the path the unit
starts:

```
sudo mkdir -p /opt/chargingstationcli
sudo cp -r publish/chargingstationcli/. /opt/chargingstationcli/
sudo chmod +x /opt/chargingstationcli/cloud.charging.open.ChargingStation
```

`/opt/chargingstationcli` is read-only for the service: the station writes
nothing beside its program.


## 2. Bring your SSH key

The command line is reached over SSH alone, so let yourself in with your own
key at the first start:

```
sudo mkdir -p /etc/chargingstationcli
sudo cp ~/.ssh/id_ed25519.pub /etc/chargingstationcli/you.pub
```


## 3. Write the unit

Give `--systemd-unit` the command line the service is to start with. The
program writes the unit to its output and exits, without starting:

```
sudo /opt/chargingstationcli/cloud.charging.open.ChargingStation --systemd-unit --authorize-ssh-key root=/etc/chargingstationcli/you.pub | sudo tee /etc/systemd/system/chargingstationcli.service
```

Every switch beside `--systemd-unit` ends up in `ExecStart=`: `--any` to be
reachable from other machines, which you will want for a station in the
field - and then HTTPS, or a reverse proxy in front, as
[the README](../README.md#reached-over-the-network) describes. A port below
1024 among them - `--port 443`, `--ssh-port 22`, `--kiosk-port 80`,
`--redirect-port 80` - gives the unit `CAP_NET_BIND_SERVICE`, unless systemd
holds the ports (step 4).


## 4. systemd holds the ports (optional)

With a `.socket` unit beside the service, systemd opens the ports itself and
hands them to the station when it starts it (socket activation):

- a client that connects while the station restarts or updates waits rather
  than being refused, and the first one starts the station where it is not
  running;
- a port below 1024 needs no capability of the service.

Give `--systemd-socket` the same command line as `--systemd-unit`:

```
sudo /opt/chargingstationcli/cloud.charging.open.ChargingStation --systemd-socket --authorize-ssh-key root=/etc/chargingstationcli/you.pub | sudo tee /etc/systemd/system/chargingstationcli.socket
```

The socket unit lists every port the command line says, on the address the
station listens on without systemd - 127.0.0.1, or every address with
`--any`:

| Port | Default | Taken by |
|---|---|---|
| the web interface | 2348 (`--port`) | WWCP_Node |
| SSH | 22348 (`--ssh-port`; none with `--no-ssh`) | WWCP_Node |
| the redirect to HTTPS | only with `--redirect-port` | WWCP_Node |
| the display | 2349 (`--kiosk-port`; none with `--no-kiosk`) | the station |
| the local app server | 2350 on 127.0.0.1 (`--local-app-port`; every address with `--local-app-any`; none with `--no-local-app`) | the station |

A port only the configuration file names is not known when the unit is
written - the OCPP server that back ends connect to (`ocppServer`), or a
display port set on *Configuration > Display*. Add one `ListenStream=` for each
by hand, `ListenStream=0.0.0.0:8443` say; the station takes it by its port.
What systemd hands over and no listener takes is said in the journal.

Not held by systemd: ISO 15118 (`--v2g`) - the V2G endpoint on TCP 15118, SDP
on UDP 15118 with its IPv6 multicast group per interface, and SLAC on a raw
socket. The station binds those itself; none of them is below 1024.


## 5. Start it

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

The station then sends `WATCHDOG=1` every half of that interval; systemd
kills and restarts it when the messages stay away. They come from a timer of
the process: they prove that the process and its thread pool still run, not
that every server of the station answers.

Then, without a socket unit:

```
sudo systemctl enable --now chargingstationcli
```

or with one:

```
sudo systemctl enable --now chargingstationcli.socket chargingstationcli.service
```

`enable` starts it at every boot; `--now` right away.

```
systemctl status chargingstationcli
```

says `active (running)` and, in its `Status:` line, where the station
listens - "Charging station on http://127.0.0.1:2348/, command line on
ssh://127.0.0.1:22348."


## 6. The first start: `first-start.txt`

A station without accounts makes up an account `root` at its first start,
and its password. Where the command line brought no SSH key for `root`, it
makes up a key pair as well. Both go to
`/var/lib/chargingstationcli/first-start.txt` rather than into the journal -
readable by the service and by `root` of the machine only:

```
sudo cat /var/lib/chargingstationcli/first-start.txt
```

Keep what you need, and delete the file:

```
sudo rm /var/lib/chargingstationcli/first-start.txt
```

The password is for the web interface; the station keeps only its hash.


## 7. Sign in

```
ssh -t -p 22348 root@<the machine>
```

The command line wants a terminal: `-t`, or PuTTY. Without `--any` the
station listens on `127.0.0.1` only, so sign in on the machine itself. `quit`
or Ctrl+D leaves the SSH session; the station keeps running.


## 8. Follow it

```
journalctl -u chargingstationcli -f
```

shows the banner and the log, each entry with its syslog priority, so

```
journalctl -u chargingstationcli -p warning
```

shows the warnings and worse. With a socket unit, the start says which
listener took which socket:

```
[notice systemd] The web interface accepts on the socket systemd handed over: 127.0.0.1:2348 ('chargingstationcli.socket').
[notice systemd] The display accepts on the socket systemd handed over: 127.0.0.1:2349 ('chargingstationcli.socket').
```

The log files are in `/var/log/chargingstationcli` as well.


## Reloading

```
sudo systemctl reload chargingstationcli
```

reads the certificates, the connections and the accepted chains again and
opens the log file anew, without a restart - what certbot's deploy hook
wants. The ports stay as they are; a new port needs a restart.


## Another command line

Write the unit - and the socket unit, where there is one - again with the new
switches as in steps 3 and 4, then:

```
sudo systemctl daemon-reload
```

```
sudo systemctl restart chargingstationcli.socket chargingstationcli.service
```

(only `chargingstationcli` without a socket unit).


## Updating

Publish the new version as in step 1, then stop the station - with a socket
unit, the socket as well, or the next client starts the old version again:

```
sudo systemctl stop chargingstationcli.socket chargingstationcli.service
```

```
sudo cp -r publish/chargingstationcli/. /opt/chargingstationcli/
```

```
sudo systemctl start chargingstationcli.socket chargingstationcli.service
```

Without a socket unit, name `chargingstationcli` alone in both. What the
station keeps in `/var/lib/chargingstationcli` stays.


## Removing it

```
sudo systemctl disable --now chargingstationcli.socket chargingstationcli.service
```

(`chargingstationcli` alone without a socket unit.)

```
sudo rm -f /etc/systemd/system/chargingstationcli.service /etc/systemd/system/chargingstationcli.socket
```

```
sudo systemctl daemon-reload
```

```
sudo rm -r /opt/chargingstationcli /etc/chargingstationcli
```

What the station kept stays until you delete it as well. With
`DynamicUser=yes` it is in `/var/lib/private/chargingstationcli` and
`/var/log/private/chargingstationcli`, which `/var/lib/chargingstationcli`
and `/var/log/chargingstationcli` point to:

```
sudo rm -r /var/lib/private/chargingstationcli /var/log/private/chargingstationcli /var/lib/chargingstationcli /var/log/chargingstationcli
```


## The wire below the charging cable (`--v2g`)

SLAC on a powerline modem reads and writes raw Ethernet frames: an
`AF_PACKET` socket, and `CAP_NET_RAW` for it. Where the command line given to
`--systemd-unit` brings up V2G - `--v2g`, `--v2g-interface`, `--v2g-port`,
`--v2g-cert`, `--v2g-loopback` or `--evse-id` - the unit says both itself:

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


## When something is wrong

`journalctl -u chargingstationcli -e` says why; the line before systemd's own
says what the station saw.

| What the journal says | Why, and what to do |
|---|---|
| `Couldn't find a valid ICU package installed on the system`, then `status=6/ABRT` | ICU is missing: `sudo apt install libicu76` (see "What you need"). |
| `Read-only file system` naming a path below `/opt/chargingstationcli` | Something tried to write beside the program. That is a bug: please report it with the line. |
| `could not be given port 2348: something else is already listening on it`, `status=1/FAILURE`, and no restart | Another program holds the port. Stop it, or give the station another port in the unit (step 3). Exit codes 1 and 2 are not restarted, as starting again would change nothing. |
| `Failed at step EXEC spawning /bin/kill` on `systemctl reload` | procps is missing: `sudo apt install procps`. |
| `systemd handed over the socket ..., and no listener of this charging station is on port ...` | The socket unit has a port the station does not listen on - one of the command line was changed in the unit but not in the socket unit, or the other way round. Write both again (steps 3 and 4). |
| `Watchdog timeout` | The station did not say it was alive within `WatchdogSec=`. systemd kills it and starts it again. |
| `socket(AF_PACKET, ...) failed` | V2G runs on real hardware, but the unit was written without `--v2g`: add the drop-in of the V2G section above. |
| `ssh` says the command line "wants a terminal" | Sign in with `ssh -t`. |
| `Stopping 'chargingstationcli.service', but its triggering units are still active` | A socket unit is there: the next client starts the station again. Stop `chargingstationcli.socket` as well. |
