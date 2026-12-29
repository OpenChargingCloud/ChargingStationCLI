# ChargingStationCLI

The program of an EV charging station, and the superproject that pins the
libraries it is built from. The code here is little: `ChargingStationCLI/` starts
the station and writes its systemd units. What the station does is in
`libs/ChargingStation`, and most of the rest in the libraries beside it.

## Where a change belongs

| | |
|---|---|
| `ChargingStationCLI/` | the program: its switches, systemd, start and stop |
| `libs/ChargingStation` | the station: EVSEs, sessions, display, web interface |
| `libs/WWCP_Node` | what every kind of node has: accounts, certificates, DNS, time, log, the JSON API |
| `libs/WWCP_OCPP` | OCPP 1.6 and 2.1; `WWCP_OCPP_Node` is the bridge between a node and OCPP |
| `libs/WWCP_ISO15118` | the wire below the charging cable |
| `libs/Hermod`, `libs/Norn`, `libs/Styx` | HTTP, DNS, TLS and SSH; time; JSON and the basics |

- Each of them is a git repository of its own. Commit in the library first, and
  pin the new commit here afterwards.
- What a local controller or another node needs as well goes into `WWCP_Node` or
  `WWCP_OCPP_Node`. Do not copy it into the station.
- Where a library has an `AGENTS.md` of its own, it applies there.

## Rules

- **Never delete or commit what belongs to a running station**: `accounts/`,
  `certificates/`, `ssh/` and `web-login.json` in this directory. They are
  ignored by git and hold keys and real credentials. Do not print them either.
- **The station answers what it does.** A back end that is told `Accepted` relies
  on it. What is not implemented is refused: see `ChargingStation.NotSupported.cs`.
- **Names are resolved by the node's own DNS client**, never by the operating
  system. Hand it to every client you create.
- **The ISO 15118 schemas are never committed.** ISO allows their use, not their
  redistribution.
- **One MetrologicalCBOR for the whole build.** `Directory.Build.props` sets
  `MetrologicalCBORProject`. A second copy makes types that do not match.
- **The libraries find each other as siblings** in `libs/`. A new dependency
  between them needs its submodule here.

## Build and test

You need the .NET 11 SDK, Node.js 24, and `core.longpaths` on Windows. Fetch the
ISO 15118 schemas once:

```sh
git submodule update --init --recursive
bash libs/WWCP_ISO15118/tools/download-schemas.sh
dotnet build ChargingStationCLI.slnx --configuration Release
```

The build runs `npm ci` and webpack, and embeds the web interface into the
assembly. `-p:SkipFrontendBuild=true` leaves that out.

What CI runs on every push:

```sh
dotnet test ChargingStationCLITests/ChargingStationCLITests.csproj --configuration Release --no-build
dotnet test libs/WWCP_Node/WWCP_Node_Tests/WWCP_Node_Tests.csproj --configuration Release --no-build
dotnet test libs/WWCP_OCPP/WWCP_OCPP_Node_Tests/WWCP_OCPP_Node_Tests.csproj --configuration Release --no-build
dotnet test libs/ChargingStation/ChargingStationTests/ChargingStationTests.csproj --configuration Release --no-build
```

In `libs/ChargingStation/ChargingStation/Frontend`: `npm run typecheck`,
`npm run typecheck:test` and `npm test`.

- `--no-build` after a failed build runs the assemblies of the build before it,
  and may well be green. Read what the build said first.
- The OCPP 1.6 and 2.1 tests, `WWCP_OCPPv1.6_Tests` and `WWCP_OCPPv2.1_Tests`, are
  not in the solution. Build them on their own.
- The station's tests start real stations on real ports. On a busy machine one
  can fail for that alone: run it again by itself before you call it a bug, and
  before you call it none.
- `scripts/smoke-test.sh` and `scripts/smoke-test.ps1` start the built program
  and ask whether it answers.

## Moving a submodule

- Build and test exactly the combination of commits you pin.
- Pin only commits that are on `master` of the library's own repository.
- After `WWCP_OCPP`, `WWCP_Node`, `WWCP_Core`, `Hermod` or `Styx`, run the station's
  tests, and the OCPP 1.6 and 2.1 tests as well.
- Say in the commit message what the new commits bring.

## Style

Follow the code around you: framework type names (`String`, `Int32`, `Boolean`),
aligned columns, `#region` blocks, XML documentation, and parameters of public
methods in PascalCase. Comments say why. New files of the station start with the
AGPL header of the existing ones. Shell scripts and systemd units have LF line
endings.

## Prepare the change

- Add a test that fails without the change.
- Bring the documentation along: `README.md` here for the program,
  `libs/ChargingStation/README.md` for the station and its configuration,
  `docs/systemd.md` for the service, `docs/concepts/` for the designs.
- What is open is in `TODO.md`.
- State which checks you ran and which you left out.
