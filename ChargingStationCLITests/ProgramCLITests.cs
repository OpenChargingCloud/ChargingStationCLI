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

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using NUnit.Framework;

using org.GraphDefined.Vanaheimr.Hermod;

using cloud.charging.open.ChargingStation.ISO15118;
using cloud.charging.open.protocols.WWCP.Node;
using cloud.charging.open.protocols.WWCP.Node.CommandLine;

#endregion

namespace cloud.charging.open.ChargingStation.CLI.Tests
{

    /// <summary>
    /// Command-line parsing, systemd unit/socket generation and helper tests
    /// for <see cref="Program"/>.
    /// </summary>
    [TestFixture]
    public class ProgramCLITests
    {

        #region ServiceNeedsOf

        [Test]
        public void ServiceNeedsOf_IsNull_WithoutV2GSwitches()
        {
            Assert.That(Program.ServiceNeedsOf([]), Is.Null);
            Assert.That(Program.ServiceNeedsOf([ "--any", "--port", "2348", "--no-kiosk" ]), Is.Null);
        }

        [TestCase("--v2g")]
        [TestCase("--v2g-interface")]
        [TestCase("--v2g-port")]
        [TestCase("--v2g-cert")]
        [TestCase("--v2g-loopback")]
        [TestCase("--evse-id")]
        public void ServiceNeedsOf_RequestsRawEthernet_ForEveryV2GSwitch(String v2gSwitch)
        {

            var needs = Program.ServiceNeedsOf([ v2gSwitch ]);

            Assert.That(needs, Is.Not.Null);
            Assert.That(needs!.AddressFamilies, Does.Contain("AF_PACKET"));
            Assert.That(needs.Capabilities,     Does.Contain("CAP_NET_RAW"));

        }

        [TestCase("--v2g")]
        [TestCase("--evse-id")]
        public void ServiceNeedsOf_IsNull_WhenSlacRunsOverUDP(String v2gSwitch)
        {
            Assert.That(Program.ServiceNeedsOf([ v2gSwitch, "--slac-udp", "127.0.0.1:0" ]), Is.Null);
        }

        #endregion

        #region StationPortsOf / StationListensOf

        [Test]
        public void StationPortsOf_ReturnsDefaults_WhenNoStationSwitchesGiven()
        {
            var ports = Program.StationPortsOf([]);

            Assert.That(ports, Is.EqualTo(new IPPort?[] {
                ChargingStation.DefaultKioskPort,
                ChargingStation.DefaultLocalAppPort
            }));
        }

        [Test]
        public void StationPortsOf_RespectsDisableAndOverrideSwitches()
        {
            Assert.That(Program.StationPortsOf([ "--no-kiosk", "--local-app-port", "8080" ]),
                        Is.EqualTo(new IPPort?[] { null, IPPort.Parse(8080) }));

            Assert.That(Program.StationPortsOf([ "--kiosk-port", "80", "--no-local-app" ]),
                        Is.EqualTo(new IPPort?[] { IPPort.Parse(80), null }));

            // Last value wins when given more than once.
            Assert.That(Program.StationPortsOf([ "--kiosk-port", "80", "--kiosk-port", "8081" ]),
                        Is.EqualTo(new IPPort?[] { IPPort.Parse(8081), ChargingStation.DefaultLocalAppPort }));

            // Port 0 is never accepted as a privileged port.
            Assert.That(Program.StationPortsOf([ "--kiosk-port", "0", "--local-app-port", "0" ]),
                        Is.EqualTo(new IPPort?[] { ChargingStation.DefaultKioskPort, ChargingStation.DefaultLocalAppPort }));
        }

        [Test]
        public void StationListensOf_KeepsLocalAppOnLoopback_UnlessLocalAppAny()
        {
            Assert.That(Program.StationListensOf([], AnyAddress: false),
                        Is.EqualTo(new[] { "ListenStream=127.0.0.1:2349", "ListenStream=127.0.0.1:2350" }));

            Assert.That(Program.StationListensOf([], AnyAddress: true),
                        Is.EqualTo(new[] { "ListenStream=2349", "ListenStream=127.0.0.1:2350" }));

            Assert.That(Program.StationListensOf([ "--local-app-any" ], AnyAddress: false),
                        Is.EqualTo(new[] { "ListenStream=127.0.0.1:2349", "ListenStream=2350" }));

            Assert.That(Program.StationListensOf([ "--no-kiosk", "--no-local-app" ], AnyAddress: true),
                        Is.Empty);
        }

        #endregion

        #region EvaluateCommandLine

        [Test]
        public void EvaluateCommandLine_Help_ReturnsZero_EvenWithUnknownSwitch()
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();

            var code = Program.EvaluateCommandLine([ "--help", "--typo" ], out _, out _, stdout, stderr);

            Assert.That(code, Is.EqualTo(0));
            Assert.That(stdout.ToString(), Does.Contain("ChargingStationCLI"));
            Assert.That(stderr.ToString(), Is.Empty);
        }

        [Test]
        public void EvaluateCommandLine_ValidStationSwitches_ParseCorrectly()
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();

            var code = Program.EvaluateCommandLine(
                           [
                               "--kiosk-port",     "3001",
                               "--local-app-port", "3002",
                               "--local-app-any",
                               "--v2g-interface",  "eth1",
                               "--v2g-port",       "0",
                               "--v2g-loopback",
                               "--slac-udp",       "127.0.0.1:9000",
                               "--evse-id",        "DE*GDF*E0001"
                           ],
                           out _,
                           out var station,
                           stdout,
                           stderr
                       );

            Assert.That(code, Is.Null);
            Assert.That(station, Is.Not.Null);
            Assert.That(station!.KioskPort,      Is.EqualTo(IPPort.Parse(3001)));
            Assert.That(station.LocalAppPort,    Is.EqualTo(IPPort.Parse(3002)));
            Assert.That(station.LocalAppAny,     Is.True);
            Assert.That(station.V2G,             Is.True);
            Assert.That(station.V2GInterface,    Is.EqualTo("eth1"));
            Assert.That(station.V2GPort,         Is.EqualTo(IPPort.Zero));
            Assert.That(station.V2GLoopback,     Is.True);
            Assert.That(station.SlacUDPEndpoint, Is.EqualTo(IPEndPoint.Parse("127.0.0.1:9000")));
            Assert.That(station.EVSEId,          Is.EqualTo("DE*GDF*E0001"));
        }

        [TestCase("--typo")]
        [TestCase("--kiosk-port")]
        [TestCase("--kiosk-port", "0")]
        [TestCase("--kiosk-port", "bad")]
        [TestCase("--kiosk-port", "70000")]
        [TestCase("--local-app-port")]
        [TestCase("--local-app-port", "0")]
        [TestCase("--local-app-port", "bad")]
        [TestCase("--v2g-interface")]
        [TestCase("--v2g-port")]
        [TestCase("--v2g-port", "bad")]
        [TestCase("--v2g-cert")]
        [TestCase("--slac-udp")]
        [TestCase("--slac-udp", "not-an-endpoint")]
        [TestCase("--evse-id")]
        public void EvaluateCommandLine_RefusesInvalidStationArguments_WithExitCode2(params String[] args)
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();

            var code = Program.EvaluateCommandLine(args, out _, out _, stdout, stderr);

            Assert.That(code, Is.EqualTo(2));
            Assert.That(stderr.ToString(), Is.Not.Empty);
        }

        [TestCase("--systemd-unit",   "--typo")]
        [TestCase("--systemd-unit",   "--kiosk-port",     "bad")]
        [TestCase("--systemd-unit",   "--kiosk-port",     "0")]
        [TestCase("--systemd-unit",   "--local-app-port", "0")]
        [TestCase("--systemd-unit",   "--slac-udp",       "not-an-endpoint")]
        [TestCase("--systemd-socket", "--typo")]
        [TestCase("--systemd-socket", "--kiosk-port",     "bad")]
        [TestCase("--systemd-socket", "--kiosk-port",     "0")]
        public void EvaluateCommandLine_RefusesInvalidStationArguments_BeforeWritingSystemdFiles(params String[] args)
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();

            var code = Program.EvaluateCommandLine(args, out _, out _, stdout, stderr);

            Assert.That(code, Is.EqualTo(2));
            Assert.That(stderr.ToString(), Is.Not.Empty);
            Assert.That(stdout.ToString(), Does.Not.Contain("[Service]"));
            Assert.That(stdout.ToString(), Does.Not.Contain("[Socket]"));
        }

        [Test]
        public void EvaluateCommandLine_SystemdUnit_WithEvseId_GrantsRawEthernet()
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();

            var code = Program.EvaluateCommandLine([ "--systemd-unit", "--evse-id", "DE*GDF*E0001" ], out _, out _, stdout, stderr);

            Assert.That(code, Is.EqualTo(0));
            Assert.That(stderr.ToString(), Is.Empty);
            Assert.That(stdout.ToString(), Does.Contain("AF_PACKET"));
            Assert.That(stdout.ToString(), Does.Contain("CAP_NET_RAW"));
        }

        [Test]
        public void EvaluateCommandLine_SystemdUnit_WithV2GCertPath_DoesNotRequireFileLocally()
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();

            var code = Program.EvaluateCommandLine(
                           [ "--systemd-unit", "--v2g-cert", "/etc/chargingstationcli/v2g.p12" ],
                           out _,
                           out _,
                           stdout,
                           stderr
                       );

            Assert.That(code, Is.EqualTo(0));
            Assert.That(stderr.ToString(), Is.Empty);
            Assert.That(stdout.ToString(), Does.Contain("--v2g-cert /etc/chargingstationcli/v2g.p12"));
            Assert.That(stdout.ToString(), Does.Contain("AF_PACKET"));
            Assert.That(stdout.ToString(), Does.Contain("CAP_NET_RAW"));
        }

        [Test]
        public void EvaluateCommandLine_SystemdUnit_WithPrivilegedKioskPort_GrantsBindCapability()
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();

            var code = Program.EvaluateCommandLine([ "--systemd-unit", "--kiosk-port", "80" ], out _, out _, stdout, stderr);

            Assert.That(code, Is.EqualTo(0));
            Assert.That(stdout.ToString(), Does.Contain("CAP_NET_BIND_SERVICE"));
        }

        [Test]
        public void EvaluateCommandLine_SystemdSocket_IncludesDisplayAndLocalAppListeners()
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();

            var code = Program.EvaluateCommandLine([ "--systemd-socket", "--any", "--local-app-any" ], out _, out _, stdout, stderr);

            Assert.That(code, Is.EqualTo(0));
            Assert.That(stdout.ToString(), Does.Contain("ListenStream=2349"));
            Assert.That(stdout.ToString(), Does.Contain("ListenStream=2350"));
        }

        #endregion

        #region WhatToDoAbout / SwitchOf

        [Test]
        public void WhatToDoAbout_AndSwitchOf_CoverDisplayAndLocalAppPorts()
        {
            var cause   = new SocketException((Int32) SocketError.AddressAlreadyInUse);
            var display = new PortUnavailableException(IPPort.Parse(2349), cause, ChargingStation.DisplayPort);
            var app     = new PortUnavailableException(IPPort.Parse(2350), cause, ChargingStation.AppPort);
            var web     = new PortUnavailableException(IPPort.Parse(2348), cause, null);

            Assert.That(Program.SwitchOf(display),      Is.EqualTo("--kiosk-port"));
            Assert.That(Program.WhatToDoAbout(display), Does.Contain("--kiosk-port").And.Contain("--no-kiosk"));

            Assert.That(Program.SwitchOf(app),          Is.EqualTo("--local-app-port"));
            Assert.That(Program.WhatToDoAbout(app),     Does.Contain("--local-app-port").And.Contain("--no-local-app"));

            Assert.That(Program.SwitchOf(web),          Is.Null);
            Assert.That(Program.WhatToDoAbout(web),     Is.Null);
        }

        #endregion

        #region OpensOnlyWithAPassword

        [Test]
        public void OpensOnlyWithAPassword_DistinguishesProtectedAndUnprotectedFiles()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"chargingstationcli-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                using var key  = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                var request    = new CertificateRequest("CN=test-v2g", key, HashAlgorithmName.SHA256);
                using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));

                var protectedP12   = Path.Combine(tempDir, "protected.p12");
                var unprotectedP12 = Path.Combine(tempDir, "unprotected.p12");
                var pemFile        = Path.Combine(tempDir, "cert.pem");
                var missingFile    = Path.Combine(tempDir, "missing.p12");

                File.WriteAllBytes(protectedP12,   cert.Export(X509ContentType.Pkcs12, "secret-password"));
                File.WriteAllBytes(unprotectedP12, cert.Export(X509ContentType.Pkcs12));
                File.WriteAllText (pemFile,        cert.ExportCertificatePem());

                Assert.That(Program.OpensOnlyWithAPassword(protectedP12),   Is.True);
                Assert.That(Program.OpensOnlyWithAPassword(unprotectedP12), Is.False);
                Assert.That(Program.OpensOnlyWithAPassword(pemFile),        Is.False);
                Assert.That(Program.OpensOnlyWithAPassword(missingFile),    Is.False);
            }
            finally
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }

        #endregion

        #region Deploy unit parity

        [Test]
        public void GeneratedSystemdUnit_MatchesCommittedDeployServiceFile()
        {
            var repoRoot    = NodeProgram.RepositoryRoot("ChargingStationCLI.slnx");
            var serviceFile = Path.Combine(repoRoot, "deploy", "chargingstationcli.service");
            var cliDll      = typeof(Program).Assembly.Location;

            Assert.That(File.Exists(serviceFile), Is.True, $"Missing {serviceFile}");
            Assert.That(File.Exists(cliDll),      Is.True, $"Missing {cliDll}");

            var psi = new ProcessStartInfo("dotnet", $"\"{cliDll}\" --systemd-unit") {
                          RedirectStandardOutput = true,
                          RedirectStandardError  = true,
                          UseShellExecute        = false
                      };

            using var process = Process.Start(psi)!;
            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();
            Assert.That(process.WaitForExit(30_000), Is.True, "ChargingStationCLI --systemd-unit timed out");

            Assert.That(process.ExitCode, Is.EqualTo(0), stderr);
            Assert.That(stderr, Is.Empty);

            var expected = File.ReadAllText(serviceFile).Replace("\r\n", "\n");
            var actual   = stdout.Replace("\r\n", "\n");

            Assert.That(actual, Is.EqualTo(expected),
                        "deploy/chargingstationcli.service has drifted from ChargingStationCLI --systemd-unit");
        }

        #endregion

    }

}
