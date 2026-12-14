# Smoke test for a built ChargingStationCLI binary on Windows (used by ci.yml and nightly.yml).
# Mirrors scripts/smoke-test.sh: starts the station against a temporary directory and verifies:
#   - GET /              -> 200 with the embedded web interface
#   - GET /api/v1/status -> 401 (JSON API shut to unauthenticated requests)
#   - GET /api/v1/clock  -> 401 (route exists and requires authentication)
#   - SSH on 22126       -> SSH-2.0-* banner

param(
    [string]$Binary = "ChargingStationCLI/bin/Release/net11.0/cloud.charging.open.ChargingStation.dll"
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot

$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("chargingstation-smoke-" + [System.Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmp | Out-Null

$stdoutLog = Join-Path $tmp "stdout.log"
$stderrLog = Join-Path $tmp "stderr.log"
$proc = $null
$http = $null

try {
    $args = @(
        $Binary,
        "--port",      "18126",
        "--ssh-port",  "22126",
        "--accounts",  (Join-Path $tmp "accounts"),
        "--config",    (Join-Path $tmp "configuration.json"),
        "--log-file",  (Join-Path $tmp "logs"),
        "--no-kiosk",
        "--no-local-app"
    )

    $proc = Start-Process -FilePath "dotnet" `
                          -ArgumentList $args `
                          -RedirectStandardOutput $stdoutLog `
                          -RedirectStandardError  $stderrLog `
                          -NoNewWindow `
                          -PassThru

    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.UseProxy = $false
    $http = [System.Net.Http.HttpClient]::new($handler)
    $http.Timeout = [TimeSpan]::FromSeconds(5)

    $rootCode = 0
    $rootBody = ""
    for ($i = 0; $i -lt 60; $i++) {
        try {
            $resp = $http.GetAsync("http://127.0.0.1:18126/").GetAwaiter().GetResult()
            $rootCode = [int]$resp.StatusCode
            $rootBody = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult()
            $resp.Dispose()
            if ($rootCode -ne 0) { break }
        }
        catch {
            if ($proc.HasExited) { break }
            Start-Sleep -Seconds 1
        }
    }

    $apiCode = 0
    try {
        $resp = $http.GetAsync("http://127.0.0.1:18126/api/v1/status").GetAwaiter().GetResult()
        $apiCode = [int]$resp.StatusCode
        $resp.Dispose()
    }
    catch { }

    $clockCode = 0
    try {
        $resp = $http.GetAsync("http://127.0.0.1:18126/api/v1/clock").GetAwaiter().GetResult()
        $clockCode = [int]$resp.StatusCode
        $resp.Dispose()
    }
    catch { }

    $sshBanner = ""
    try {
        $tcp = [System.Net.Sockets.TcpClient]::new()
        try {
            $cts = [System.Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(5))
            try {
                $null = $tcp.ConnectAsync("127.0.0.1", 22126, $cts.Token).AsTask().GetAwaiter().GetResult()
                $reader = [System.IO.StreamReader]::new($tcp.GetStream(), [System.Text.Encoding]::ASCII)
                $line = $reader.ReadLineAsync($cts.Token).AsTask().GetAwaiter().GetResult()
                if ($null -ne $line) { $sshBanner = $line.TrimEnd("`r") }
            }
            finally {
                $cts.Dispose()
            }
        }
        finally {
            $tcp.Dispose()
        }
    }
    catch { }

    $running = -not $proc.HasExited

    if ($running) {
        Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
        $null = $proc.WaitForExit(10000)
    }

    Write-Host ("GET /                -> {0:D3}" -f $rootCode)
    Write-Host ("GET /api/v1/status   -> {0:D3}" -f $apiCode)
    Write-Host ("GET /api/v1/clock    -> {0:D3}" -f $clockCode)
    Write-Host ("SSH 22126            -> {0}"    -f $(if ($sshBanner) { $sshBanner } else { "nothing" }))

    # Print the "built from" block from the banner in every run, so a stamp
    # reading "unknown" or "-dirty" is visible even when everything else is green.
    if (Test-Path $stdoutLog) {
        $inBuiltFrom = $false
        foreach ($line in (Get-Content $stdoutLog)) {
            if ($line -match '^  built from') {
                $inBuiltFrom = $true
            }
            elseif ($inBuiltFrom -and $line -notmatch '^                 ') {
                $inBuiltFrom = $false
            }
            if ($inBuiltFrom) {
                Write-Host $line
            }
        }
    }

    $fault = $false
    if ($rootCode -ne 200) {
        Write-Host "The web interface did not answer."
        $fault = $true
    }
    elseif ($rootBody -notmatch '<title>Charging Station</title>') {
        Write-Host "Something answered, but it is not the embedded web interface."
        $fault = $true
    }
    if ($apiCode -ne 401) {
        Write-Host "The JSON API answered $apiCode where 401 was expected: it is supposed to be shut to anyone not signed in."
        $fault = $true
    }
    if ($clockCode -ne 401) {
        Write-Host "The clock answered $clockCode where 401 was expected: a 404 means the route has gone missing, a 200 that it is open to anyone."
        $fault = $true
    }
    if ($sshBanner -notlike 'SSH-2.0-*') {
        Write-Host "The SSH server did not answer on 22126."
        $fault = $true
    }

    if ($fault) {
        Write-Host ""
        if ($running) {
            Write-Host "It was still running when it was asked."
        }
        else {
            Write-Host "It was no longer running when it was asked."
        }
        Write-Host "What it said, without the first-start password:"
        $printed = $false
        foreach ($logFile in @($stdoutLog, $stderrLog)) {
            if (Test-Path $logFile) {
                Get-Content $logFile | Where-Object { $_ -notmatch 'password' } | ForEach-Object {
                    Write-Host $_
                    $printed = $true
                }
            }
        }
        if (-not $printed) {
            Write-Host "(nothing at all)"
        }
        exit 1
    }
}
finally {
    if ($null -ne $http) { $http.Dispose() }
    if ($null -ne $proc -and -not $proc.HasExited) {
        Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
        $null = $proc.WaitForExit(10000)
    }
    Pop-Location
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
