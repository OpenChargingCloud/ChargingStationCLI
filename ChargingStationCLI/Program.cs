/*
 * Copyright (c) 2014-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of ChargingStationCLI <https://github.com/OpenChargingCloud/ChargingStationCLI>
 *
 * Licensed under the Affero GPL license, Version 3.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.gnu.org/licenses/agpl.html
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#region Usings

using System.Net;
using System.Security.Cryptography.X509Certificates;

using org.GraphDefined.Vanaheimr.Hermod;

using cloud.charging.open.ChargingStation.CommandLine;
using cloud.charging.open.ChargingStation.ISO15118;

using cloud.charging.open.protocols.OCPP.SSH;
using cloud.charging.open.protocols.WWCP.Node;
using cloud.charging.open.protocols.WWCP.Node.Certificates;
using cloud.charging.open.protocols.WWCP.Node.CommandLine;
using cloud.charging.open.protocols.WWCP.Node.Configuration;
using cloud.charging.open.protocols.WWCP.Node.Systemd;

#endregion

namespace cloud.charging.open.ChargingStation
{

    /// <summary>
    /// One charging station, with its web interface and a prompt, until 'quit',
    /// Ctrl+C or SIGTERM.
    /// </summary>
    /// <remarks>
    /// What every kind of node's program does is the node's: the switches and
    /// the words -h explains them with, why it could not be set up or could not
    /// start, what goes into the certificate store, the banner and the prompt.
    /// What is left here is the station's: its display and its local app
    /// server, the wire below the charging cable, what its configuration holds,
    /// and what its banner says of all of them and of its EVSEs.
    /// </remarks>
    public class Program
    {

        /// <summary>
        /// Where the password of the V2G certificate is read from, so that it
        /// does not stand in the process list for everybody to see.
        /// </summary>
        public const String V2GCertificatePasswordVariable = "CHARGINGSTATION_V2G_CERT_PASSWORD";


        #region (private static) Usage

        /// <summary>
        /// What -h shows: every node's switches, in a charging station's words,
        /// and the station's own.
        /// </summary>
        private static readonly NodeUsage Usage = new (

            Program:               "ChargingStationCLI",
            Kind:                  ChargingStation.ChargingStationKind,
            DefaultPort:           ChargingStation.DefaultHTTPPort,
            FrontendSources:       "libs/ChargingStation/ChargingStation/Frontend",

            ConfigurationSays:     "where the name servers, the groups of time servers, the EVSEs, the power limits and the calibration " +
                                  $"certificates of this station live (default: {WWCPConfigFile.DefaultFileName} below the " +
                                   "repository root). Without the file the station has one 22 kW type 2 socket and the system " +
                                   "defaults; the Configuration pages of the web interface write it, and every change there " +
                                   "takes effect at once.",

            CertificateKinds:      ChargingStation.StoredCertificateKinds,

            Synopsis:              [ "[--kiosk-port <n>]", "[--no-kiosk]",
                                     "[--local-app-port <n>]", "[--local-app-any]", "[--no-local-app]",
                                     "[--v2g]", "[--v2g-interface <name>]", "[--v2g-port <n>]", "[--v2g-cert <file>]",
                                     "[--v2g-loopback]", "[--slac-udp <ip:port>]", "[--evse-id <id>]" ],

            AfterTheWebInterface: [

                "Display:",

                .. NodeUsage.Switch("--kiosk-port <n>",     "the TCP port of the display, the page for the screen on the front of the " +
                                                            "station (default: the port set on Configuration > Display, else " +
                                                           $"{ChargingStation.DefaultKioskPort}; this switch wins over that for this start). " +
                                                            "Its own server on its own port, so that it and the web interface can be bound " +
                                                            "to different addresses. There is no sign-in on it."),

                .. NodeUsage.Switch("--no-kiosk",           "do not listen for the display at all."),

                "",

                "Local app:",

                .. NodeUsage.Switch("--local-app-port <n>", "the TCP port of the local app server, where an app on a phone in the " +
                                                            "station's own network starts and stops a charge: POST /localStart, " +
                                                            "POST /localStop/<session>, and the WebSocket /localApp (default: " +
                                                           $"{ChargingStation.DefaultLocalAppPort}). Its own server on its own port. " +
                                                            "There is no sign-in on it."),

                .. NodeUsage.Switch("--local-app-any",      "listen for the app on all addresses instead of 127.0.0.1. On its own: " +
                                                            "--any does not reach it, and it does not move the web interface."),

                .. NodeUsage.Switch("--no-local-app",       "do not listen for an app at all."),

                ""

            ],

            BeforeTheLog: [

                "The wire below the charging cable (ISO 15118), off unless asked for:",

                .. NodeUsage.Wrap("Everything here except the certificate and the simulated SLAC medium can also be written in " +
                                  "the \"v2g\" section of the configuration file, and changed on the V2G page of the web interface " +
                                  "while the station runs. The file has the last word on whatever it mentions.",
                                  "  ",
                                  "  "),

                "",

                .. NodeUsage.Switch("--v2g",                "bring up the V2G endpoint, SDP and SLAC"),

                .. NodeUsage.Switch("--v2g-interface <name>",
                                                            "the interface the vehicle is on, i.e. the powerline modem; without one the " +
                                                            "candidate that carries no IPv4 address is taken. Nothing in ISO 15118 is IPv4, " +
                                                            "while the interface a machine is administered over practically always has " +
                                                            "one, so that is very probably the port with the vehicle behind it. The console " +
                                                            "says which it took and why"),

                .. NodeUsage.Switch("--v2g-port <n>",      $"the TCP port of the V2G endpoint (default: {V2GOptions.DefaultV2GPort}, which IANA " +
                                                            "registers for v2g-secc). ISO 15118 does not require it - the port travels in " +
                                                            "the SDP response, so a vehicle finds the endpoint wherever it is. Pass 0 to let " +
                                                            "the operating system pick a free one, which is what a machine running two " +
                                                            "stations wants. Whichever it is, that is what SDP advertises"),

                .. NodeUsage.Switch("--v2g-cert <file>",    "a PKCS#12 certificate for the V2G endpoint, so that it speaks TLS 1.3 as " +
                                                            "ISO 15118-20 requires; the password is read from the environment variable " +
                                                           $"{V2GCertificatePasswordVariable}. Without a certificate the endpoint speaks " +
                                                            "plain TCP and SDP says so, rather than sending vehicles into a handshake " +
                                                            "that cannot finish"),

                .. NodeUsage.Switch("--v2g-loopback",       "also answer SDP requests coming from this same machine, for a bench where " +
                                                            "the vehicle runs here too. Off in the field: a station has no business " +
                                                            "answering a simulator somebody left running on its own controller. Set it on " +
                                                            "the vehicle as well: which of the two sockets decides depends on the platform"),

                .. NodeUsage.Switch("--slac-udp <ip:port>", "run SLAC over a simulated medium instead of a powerline modem, e.g. " +
                                                            "127.0.0.1:0 for a bench. Without this, SLAC needs AF_PACKET and therefore " +
                                                            "Linux, and says so where it cannot"),

                .. NodeUsage.Switch("--evse-id <id>",      $"what SLAC hands a vehicle (default: {V2GOptions.DefaultEVSEId})"),

                ""

            ]

        );

        #endregion

        #region (internal static) ServiceNeedsOf(Arguments)

        /// <summary>
        /// The switches that bring up the V2G endpoint, SDP and SLAC.
        /// </summary>
        private static readonly String[] V2GSwitches = [ "--v2g", "--v2g-interface", "--v2g-port", "--v2g-cert", "--v2g-loopback", "--evse-id" ];

        /// <summary>
        /// What the systemd unit of a station started with the given switches
        /// needs beyond every node's: SLAC on a powerline modem reads and writes
        /// raw Ethernet frames - AF_PACKET, and CAP_NET_RAW for it -, unless
        /// --slac-udp runs it over a simulated medium. Only for what the
        /// command line says: V2G switched on in the configuration file alone
        /// is not known when the unit is written.
        /// </summary>
        /// <param name="Arguments">The switches the unit starts the station with.</param>
        internal static ServiceNeeds? ServiceNeedsOf(IReadOnlyList<String> Arguments)

            => Arguments.Any(argument => V2GSwitches.Contains(argument, StringComparer.Ordinal)) &&
              !Arguments.Contains("--slac-udp", StringComparer.Ordinal)

                   ? new ServiceNeeds(
                         "SLAC (--v2g) reads and writes raw Ethernet frames on the powerline modem's interface.",
                         [ "AF_PACKET" ],
                         [ "CAP_NET_RAW" ]
                     )

                   : null;

        #endregion

        #region (static) StationPortsOf(Rest) / StationListensOf(Rest, AnyAddress)

        /// <summary>
        /// The port of the switch, where the command line gives a non-zero port;
        /// null otherwise - the command-line parser refuses it, not the unit.
        /// </summary>
        private static IPPort? PortAfter(IReadOnlyList<String> Rest, String Switch)
        {

            var at = -1;

            for (var i = 0; i < Rest.Count; i++)
                if (Rest[i] == Switch)
                    at = i;

            return at >= 0 && at + 1 < Rest.Count && UInt16.TryParse(Rest[at + 1], out var port) && port > 0
                       ? IPPort.Parse(port)
                       : null;

        }

        /// <summary>
        /// The ports of the two listeners this station opens beside those of
        /// every node - the display's (--kiosk-port, 2349, unless --no-kiosk)
        /// and the local app server's (--local-app-port, 2350, unless
        /// --no-local-app) -, for --systemd-unit: one below 1024 wants the
        /// capability to bind it. A display port set on Configuration &gt;
        /// Display is the file's, and not known here.
        /// </summary>
        /// <param name="Rest">The station's own switches the unit starts it with.</param>
        internal static IReadOnlyList<IPPort?> StationPortsOf(IReadOnlyList<String> Rest)

            => [
                   Rest.Contains("--no-kiosk",     StringComparer.Ordinal) ? null : PortAfter(Rest, "--kiosk-port")     ?? ChargingStation.DefaultKioskPort,
                   Rest.Contains("--no-local-app", StringComparer.Ordinal) ? null : PortAfter(Rest, "--local-app-port") ?? ChargingStation.DefaultLocalAppPort
               ];

        /// <summary>
        /// The same two, as lines of the .socket unit of --systemd-socket, on
        /// the addresses the station listens on without systemd: the display
        /// where the web interface is - every address with --any, 127.0.0.1
        /// otherwise -, the local app server on 127.0.0.1 unless
        /// --local-app-any. Each is taken by its listener by its port.
        /// </summary>
        /// <param name="Rest">The station's own switches the unit starts it with.</param>
        /// <param name="AnyAddress">Whether the node listens on every address (--any).</param>
        internal static IReadOnlyList<String> StationListensOf(IReadOnlyList<String>  Rest,
                                                               Boolean                AnyAddress)
        {

            var ports     = StationPortsOf(Rest);
            var listens   = new List<String>();

            if (ports[0] is IPPort display)
                listens.Add(AnyAddress
                                ? $"ListenStream={display}"
                                : $"ListenStream=127.0.0.1:{display}");

            if (ports[1] is IPPort app)
                listens.Add(Rest.Contains("--local-app-any", StringComparer.Ordinal)
                                ? $"ListenStream={app}"
                                : $"ListenStream=127.0.0.1:{app}");

            return listens;

        }

        #endregion

        #region (private static) WhatToDoAbout(Problem)

        /// <summary>
        /// The way past the port of the display or of the local app server,
        /// in the words of whoever started this station; null for the web
        /// interface's, which is every node's.
        /// </summary>
        /// <remarks>
        /// Here and not in the station, because the switches are this
        /// program's vocabulary: the station knows which port it wanted and
        /// what the socket layer said, and nothing about how it was started.
        /// </remarks>
        internal static String? WhatToDoAbout(PortUnavailableException Problem)

            => Problem.Whose == ChargingStation.DisplayPort

                   ? "Stop whatever has it, or give the display another port with --kiosk-port <number> - " +
                     "or leave the display off altogether with --no-kiosk."

                   : Problem.Whose == ChargingStation.AppPort

                         ? "Stop whatever has it, or give the local app server another port with --local-app-port <number> - " +
                           "or leave it off altogether with --no-local-app."

                         : null;

        #endregion

        #region (private static) SwitchOf(Problem)

        /// <summary>
        /// The switch that sets the port of the display or of the local app
        /// server; null for the web interface's, which is --port on every node.
        /// </summary>
        /// <remarks>
        /// For what the node says of a port the operating system will not give
        /// this program - below 1024 on Linux: "or pick a port above 1024 with
        /// --kiosk-port." rather than naming no switch. Where the address is in
        /// use, WhatToDoAbout says what to do first.
        /// </remarks>
        internal static String? SwitchOf(PortUnavailableException Problem)

            => Problem.Whose == ChargingStation.DisplayPort
                   ? "--kiosk-port"
                   : Problem.Whose == ChargingStation.AppPort
                         ? "--local-app-port"
                         : null;

        #endregion

        #region (private static) OpensOnlyWithAPassword(File)

        /// <summary>
        /// Whether the file given as the V2G certificate is a PKCS#12 that opens
        /// only with a password, as the certificate store tells it; false where
        /// the file cannot be read at all, which the loader has said already.
        /// </summary>
        /// <remarks>
        /// A PEM whose key is encrypted opens only with a password too, and
        /// then not here, where only a PKCS#12 is read: told to give its
        /// password, somebody would give it and be refused all the same. So a
        /// PEM is left to what the loader says of it.
        /// </remarks>
        internal static Boolean OpensOnlyWithAPassword(String File)
        {

            try
            {

                var content = System.IO.File.ReadAllBytes(File);

                return content.AsSpan().IndexOf("-----BEGIN "u8) < 0 &&
                       CertificateStore.OpensOnlyWithAPassword(content);

            }
            catch
            {
                return false;
            }

        }

        #endregion


        #region (private static) BesideTheWebInterface(Station)

        /// <summary>
        /// The two other things this station listens for, beside the web
        /// interface: the display and the local app server, each said to be
        /// off where it is.
        /// </summary>
        private static IEnumerable<(String Label, String Value)> BesideTheWebInterface(ChargingStation Station)
        {

            yield return ("display",    Station.KioskURL is { } display
                                            ? $"{display}  (no sign-in)"
                                            : "switched off (--no-kiosk)");

            yield return ("local app",  Station.LocalAppURL is { } app
                                            ? $"{app}  (no sign-in; POST localStart, POST localStop/<session>, WebSocket localApp)"
                                            : "switched off (--no-local-app)");

        }

        #endregion

        #region (private static) OfTheStation(Station)

        /// <summary>
        /// What this station is: its EVSEs, what the grid allows it, and the
        /// calibration certificates it runs under, where it has any.
        /// </summary>
        private static IEnumerable<(String Label, String Value)> OfTheStation(ChargingStation Station)
        {

            yield return ("EVSEs",  $"{Station.EVSEs.Count}: {String.Join(", ", Station.EVSEs.Select(evse => evse.ToString()))}");

            yield return ("grid",   Station.UplinkPowerLimit_kW.HasValue
                                        ? $"up to {Station.UplinkPowerLimit_kW.Value} kW"
                                        : "no limit configured");

            if (Station.CalibrationCertificates.Count > 0)
                yield return ("calibration", String.Join(", ", Station.CalibrationCertificates.Select(certificate => certificate.Id)));

            // Where commissioning over SSH is served: the URL on a line of its
            // own, then the subsystem and who may - the host key a tool pins
            // is the one under "SSH". Two lines, as the charging stations' of a
            // CSMS, because the banner breaks no line of a kind's.
            if (Station.CommissioningServed)
                yield return ("commissioning", Station.CommissioningURL is String url
                                                   ? $"{url}\nsubsystem {OCPPSshServer.OCPPSubsystem}, for {ChargingStation.CommissioningPermission}"
                                                   : "switched on, but the SSH server is off:\nno tool can connect");

        }

        #endregion

        #region (private static) BelowTheCable(Station)

        /// <summary>
        /// What is on the wire below each charging cable.
        /// </summary>
        private static IEnumerable<(String Label, String Value)> BelowTheCable(ChargingStation Station)
        {

            var switchedOn = Station.EVSEs.Where(evse => Station.V2GOptionsOf(evse.Id).Enabled).ToArray();

            // Said even when there is nothing to say, because "the V2G lines
            // are missing" and "V2G is off" look identical on a console and
            // only one of them is a thing somebody configured.
            if (switchedOn.Length == 0)
            {
                yield return ("V2G", "switched off");
                yield break;
            }

            foreach (var evse in switchedOn)
            {

                // "V2G A endpoint", where there is more than one cable to say it
                // of; as it always was where there is one.
                var of = Station.EVSEs.Count > 1 ? $" {evse.PhysicalReference ?? evse.Id.ToString()}" : "";

                if (Station.V2GLinkOf(evse.Id) is not { } link)
                {
                    yield return ($"V2G{of}", "switched on, but nothing came up - see the log");
                    continue;
                }

                // Which interface, and what made it that one, on a line of its own
                // rather than in a parenthesis behind SDP: on a machine with two of
                // them this is the first thing somebody checks, and the reason is
                // the half that saves the afternoon.
                yield return ($"V2G{of} interface",  link.InterfaceChoice ?? "none");

                yield return ($"V2G{of} endpoint",   (link.V2GEndpoint?.ToString() ?? "not listening") +
                                                     (link.V2GEndpoint is not null ? link.UsesTLS ? ", TLS 1.3" : ", plain TCP" : ""));

                yield return ($"SDP{of}",            link.SDPRunning  ? "answering" : "not running");
                yield return ($"SLAC{of}",           link.SLACRunning ? "listening" : "not running");

            }

        }

        #endregion

        #region (private static) TheMeters(Station)

        /// <summary>
        /// Where the meter of each EVSE that has one read is read. Not whether
        /// it answered: it is read in a loop of its own, and the first answer
        /// comes after the start has been said - the log says how it went.
        /// </summary>
        private static IEnumerable<(String Label, String Value)> TheMeters(ChargingStation Station)
        {

            foreach (var evse in Station.EVSEs)
                if (Station.MetersFile.MeterOf(evse.Id) is { } meter)
                    yield return ($"Meter {evse.PhysicalReference ?? evse.Id.ToString()}", $"{meter.Endpoint}, over Modbus/TLS");

        }

        #endregion


        #region (internal) StationArguments / TryParseStationArguments / EvaluateCommandLine

        /// <summary>
        /// The station's own command-line switches, parsed from <see cref="NodeArguments.Rest"/>.
        /// </summary>
        internal sealed record StationArguments(
            IPPort?      KioskPort,
            Boolean      NoKiosk,
            IPPort?      LocalAppPort,
            Boolean      LocalAppAny,
            Boolean      NoLocalApp,
            Boolean      V2G,
            Boolean      V2GLoopback,
            String?      V2GInterface,
            IPPort       V2GPort,
            String?      V2GCertFile,
            IPEndPoint?  SlacUDPEndpoint,
            String       EVSEId
        );

        /// <summary>
        /// Parse and validate the station's own switches from <see cref="NodeArguments.Rest"/>
        /// without touching the filesystem, so that --systemd-unit and --systemd-socket refuse
        /// typos and invalid values with exit code 2 instead of writing them into ExecStart=.
        /// </summary>
        internal static Boolean TryParseStationArguments(IReadOnlyList<String>  Rest,
                                                         out StationArguments?  Parsed,
                                                         out String?            Problem,
                                                         out String?            UnknownSwitch)
        {

            Parsed         = null;
            Problem        = null;
            UnknownSwitch  = null;

            IPPort?      kioskPort     = null;
            var          noKiosk       = false;

            IPPort?      localAppPort  = null;
            var          localAppAny   = false;
            var          noLocalApp    = false;

            var          v2g           = false;
            var          v2gLoopback   = false;
            String?      v2gInterface  = null;
            // The station's default rather than zero, because this is passed
            // through unconditionally: leaving it at zero here would override
            // V2GOptions.DefaultV2GPort and no station started from this
            // command line would ever see it. "--v2g-port 0" still asks for
            // any free one, which is now a thing somebody says rather than
            // what they get by saying nothing.
            IPPort       v2gPort       = V2GOptions.DefaultV2GPort;
            String?      v2gCertFile   = null;
            IPEndPoint?  slacEndpoint  = null;
            var          evseId        = V2GOptions.DefaultEVSEId;

            for (var i = 0; i < Rest.Count; i++)
            {
                switch (Rest[i])
                {

                    case "--kiosk-port":
                        if (i + 1 < Rest.Count && UInt16.TryParse(Rest[i + 1], out var parsedKioskPort) && parsedKioskPort > 0)
                        {
                            kioskPort = IPPort.Parse(parsedKioskPort);
                            i++;
                        }
                        else
                        {
                            Problem = "Missing or invalid port number after --kiosk-port!";
                            return false;
                        }
                        break;

                    case "--no-kiosk":
                        noKiosk = true;
                        break;

                    case "--local-app-port":
                        if (i + 1 < Rest.Count && UInt16.TryParse(Rest[i + 1], out var parsedLocalAppPort) && parsedLocalAppPort > 0)
                        {
                            localAppPort = IPPort.Parse(parsedLocalAppPort);
                            i++;
                        }
                        else
                        {
                            Problem = "Missing or invalid port number after --local-app-port!";
                            return false;
                        }
                        break;

                    case "--local-app-any":
                        localAppAny = true;
                        break;

                    case "--no-local-app":
                        noLocalApp = true;
                        break;

                    case "--v2g":
                        v2g = true;
                        break;

                    case "--v2g-interface":
                        if (!NodeArguments.TryTakeValue(Rest, ref i, out v2gInterface))
                        {
                            Problem = "Missing interface name after --v2g-interface!";
                            return false;
                        }
                        v2g = true;
                        break;

                    case "--v2g-port":
                        if (i + 1 < Rest.Count && IPPort.TryParse(Rest[i + 1], out v2gPort))
                        {
                            i++;
                            v2g = true;
                        }
                        else
                        {
                            Problem = "Missing or invalid port number after --v2g-port!";
                            return false;
                        }
                        break;

                    case "--v2g-cert":
                        if (!NodeArguments.TryTakeValue(Rest, ref i, out v2gCertFile))
                        {
                            Problem = "Missing PKCS#12 file after --v2g-cert!";
                            return false;
                        }
                        v2g = true;
                        break;

                    case "--v2g-loopback":
                        v2gLoopback = true;
                        v2g         = true;
                        break;

                    case "--slac-udp":
                        if (!NodeArguments.TryTakeValue(Rest, ref i, out var slacUDP))
                        {
                            Problem = "Missing endpoint after --slac-udp!";
                            return false;
                        }
                        if (!IPEndPoint.TryParse(slacUDP, out slacEndpoint))
                        {
                            Problem = $"'{slacUDP}' is not an address and port, e.g. 127.0.0.1:9000 or 127.0.0.1:0!";
                            return false;
                        }
                        v2g = true;
                        break;

                    case "--evse-id":
                        if (!NodeArguments.TryTakeValue(Rest, ref i, out var parsedEVSEId))
                        {
                            Problem = "Missing identification after --evse-id!";
                            return false;
                        }
                        evseId = parsedEVSEId;
                        v2g    = true;
                        break;

                    default:
                        UnknownSwitch = Rest[i];
                        return false;

                }
            }

            Parsed = new StationArguments(
                         kioskPort,
                         noKiosk,
                         localAppPort,
                         localAppAny,
                         noLocalApp,
                         v2g,
                         v2gLoopback,
                         v2gInterface,
                         v2gPort,
                         v2gCertFile,
                         slacEndpoint,
                         evseId
                     );

            return true;

        }

        /// <summary>
        /// Parse the full command line (every node's switches and the station's own).
        /// Returns an exit code when the station should exit right away (-h, invalid
        /// arguments, --systemd-unit, --systemd-socket, or unreadable imports), or
        /// null when the station should start.
        /// </summary>
        internal static Int32? EvaluateCommandLine(IReadOnlyList<String>  Arguments,
                                                   out NodeArguments      NodeArgs,
                                                   out StationArguments?  StationArgs,
                                                   TextWriter?            Out    = null,
                                                   TextWriter?            Error  = null)
        {

            StationArgs  = null;
            NodeArgs     = NodeArguments.Parse(Arguments);

            // -h / --help and node-level parse errors come first.
            if (NodeArgs.WantsHelp || NodeArgs.Problem is not null)
                return NodeArgs.Refused(Usage, Out: Out, Error: Error);

            // Validate the station's own switches BEFORE --systemd-unit / --systemd-socket
            // writes a unit, so typos and bad values fail with exit code 2 instead of
            // ending up in ExecStart=.
            if (!TryParseStationArguments(NodeArgs.Rest,
                                          out StationArgs,
                                          out var stationProblem,
                                          out var unknownSwitch))
            {
                if (unknownSwitch is not null)
                    return NodeArguments.Unknown(unknownSwitch, Usage, Out: Out, Error: Error);

                NodeProgram.Say(Error ?? Console.Error, stationProblem!);
                return 2;
            }

            // The display and the local app server are this station's own
            // listeners: their ports go into the unit and the socket unit as
            // the web, SSH and redirect ports of every node do.
            return NodeArgs.Refused(Usage,
                                    Out:          Out,
                                    Error:        Error,
                                    MorePorts:    StationPortsOf(NodeArgs.Rest),
                                    MoreListens:  StationListensOf(NodeArgs.Rest, NodeArgs.AnyAddress),
                                    MoreNeeds:    ServiceNeedsOf(NodeArgs.ServiceArguments));

        }

        #endregion


        public static async Task<Int32> Main(String[] Arguments)
        {

            Console.OutputEncoding = System.Text.Encoding.UTF8;

            #region Arguments

            // Every node's switches first, then the station's own - refused
            // through NodeProgram.Say, in lines of 80 columns, and validated
            // before --systemd-unit / --systemd-socket writes a unit.
            if (EvaluateCommandLine(Arguments, out var arguments, out var stationArguments) is Int32 exitCode)
                return exitCode;

            var kioskPort     = stationArguments!.KioskPort;
            var noKiosk       = stationArguments.NoKiosk;
            var localAppPort  = stationArguments.LocalAppPort;
            var localAppAny   = stationArguments.LocalAppAny;
            var noLocalApp    = stationArguments.NoLocalApp;
            var v2g           = stationArguments.V2G;
            var v2gLoopback   = stationArguments.V2GLoopback;
            var v2gInterface  = stationArguments.V2GInterface;
            var v2gPort       = stationArguments.V2GPort;
            var v2gCertFile   = stationArguments.V2GCertFile;
            var slacEndpoint  = stationArguments.SlacUDPEndpoint;
            var evseId        = stationArguments.EVSEId;

            var root          = NodeProgram.RepositoryRoot("ChargingStationCLI.slnx");

            #endregion

            #region What the vehicle finds on the wire below the cable

            V2GOptions? v2gOptions = null;

            if (v2g)
            {

                X509Certificate2? v2gCertificate = null;

                if (v2gCertFile is not null)
                {

                    // Asked first, as every node asks a file to import: the
                    // loader said "Error occurred during a cryptographic
                    // operation" of a file that is not there.
                    if (!File.Exists(v2gCertFile))
                    {
                        NodeProgram.Say(Console.Error, $"--v2g-cert: there is no file '{v2gCertFile}'.");
                        return 2;
                    }

                    var v2gCertPassword = Environment.GetEnvironmentVariable(V2GCertificatePasswordVariable);

                    try
                    {
                        v2gCertificate = X509CertificateLoader.LoadPkcs12FromFile(
                                             v2gCertFile,
                                             v2gCertPassword
                                         );
                    }
                    catch (Exception e)
                    {

                        // Given no password, .NET speaks of "the provided password,
                        // the password may be incorrect". A file that opens only
                        // with one is said to, and where the password goes.
                        if (v2gCertPassword is not { Length: > 0 } && OpensOnlyWithAPassword(v2gCertFile))
                            NodeProgram.Say(Console.Error, $"The V2G certificate '{v2gCertFile}' opens only with a password, and none was given. " +
                                                           $"Give it in the environment variable {V2GCertificatePasswordVariable}.");

                        else
                        {
                            NodeProgram.Say(Console.Error, $"The V2G certificate '{v2gCertFile}' could not be read: {e.Message}");
                            NodeProgram.Say(Console.Error, $"A password is taken from the environment variable {V2GCertificatePasswordVariable}.");
                        }

                        return 2;

                    }

                }

                v2gOptions = new V2GOptions {
                                 Enabled            = true,
                                 InterfaceName      = v2gInterface,
                                 V2GPort            = v2gPort,
                                 ServerCertificate  = v2gCertificate,
                                 MulticastLoopback  = v2gLoopback,
                                 EVSEId             = evseId,
                                 SlacTransport      = slacEndpoint is not null
                                                          ? SlacTransportKind.UDP
                                                          : SlacTransportKind.Auto,
                                 SlacUDPEndpoint    = slacEndpoint
                             };

            }

            #endregion

            #region The station

            ChargingStation station;

            try
            {
                station = new ChargingStation(

                              HTTPHostname:      arguments.HTTPHostname,
                              HTTPPort:          arguments.Port,

                              // The display is its own server on its own port,
                              // so that it and the administration can be bound
                              // to different addresses and firewalled apart -
                              // see KioskHTTPAPI. It follows --any, because a
                              // display on a screen is normally the one of the
                              // two that has to be reachable from elsewhere.
                              KioskPort:         kioskPort,
                              NoKiosk:           noKiosk,

                              // On here, and on the loopback address unless it
                              // is told otherwise: the station itself has none
                              // unless it is given a port. It does not follow
                              // --any, because it is the one server meant for a
                              // network anybody may join - see LocalAppHTTPAPI -
                              // and it should get there only when somebody says
                              // so, and without taking the administration along.
                              LocalAppPort:      noLocalApp
                                                     ? null
                                                     : localAppPort ?? ChargingStation.DefaultLocalAppPort,

                              LocalAppHostname:  localAppAny
                                                     ? IPvXAddress.Any
                                                     : IPv4Address.Localhost,

                              AccountsPath:      arguments.AccountsPathBelow(root),
                              ConfigFile:        new WWCPConfigFile(arguments.ConfigFilePathBelow(root)),
                              Frontend:          arguments.Frontend,
                              CertificatesPath:  arguments.CertificatesPath,
                              V2G:               v2gOptions,
                              ConsoleLogLevel:   arguments.ConsoleLogLevel,
                              LogPath:           arguments.LogPathBelow(root),
                              BridgeDebugLog:    !arguments.NoTrace,
                              // Its files over SFTP unless the file says
                              // "sftp": false: the log files, read by who may
                              // read the Logs page, and the logos the display
                              // shows, put up by who may edit the providers.
                              SSH:               arguments.SSH with { SftpByDefault = true },

                              // --https, --https-cert, --redirect-port and
                              // --trusted-proxy, over the "web" section of the
                              // configuration file. Not passed on, a start with
                              // any of them is refused - see ImportCertificates.
                              Web:               arguments.Web

                          );
            }
            catch (Exception e)
            {
                return NodeProgram.CouldNotBeSetUp(ChargingStation.ChargingStationKind, e, arguments.Verbose);
            }

            await using (station)
            {

                if (station.ImportCertificates(arguments, out _) is Int32 notImported)
                    return notImported;

                if (arguments.ListCertificates)
                    station.ListCertificates();

                if (await station.Started(arguments.Verbose, WhatToDoAbout, SwitchOf: SwitchOf) is Int32 notStarted)
                    return notStarted;

                #region What somebody who just started this needs to know

                foreach (var line in station.Banner(BesideTheInterfaces:  BesideTheWebInterface(station),
                                                    OfTheKind:            OfTheStation(station),
                                                    AfterTheTimeServers:  BelowTheCable(station).Concat(TheMeters(station))))
                    Console.WriteLine(line);

                #endregion

                #region The command line, until 'quit', Ctrl+C or SIGTERM

                // The node's: a prompt where somebody can type, and waiting
                // where nobody can, with the log sharing the screen.
                await new StationCLI(station).RunUntilStopped();

                #endregion

            }

            #endregion

            return 0;

        }

    }

}
