<#
.SYNOPSIS
    Feeds a GPS route to a running Android emulator so Location Tracker can be tested without walking.

.DESCRIPTION
    Reads a route CSV (latitude,longitude,dwell_seconds) and sends one "adb emu geo fix" command per
    step to the emulator. Long segments are split into steps of -StepMeters. Where dwell_seconds is
    greater than 0, the simulated walker stays put for that many seconds while the position wobbles
    by a few meters, the way a real GPS fix does when you stand still. Places where the walker stays
    longer end up hotter on the heat map.

    Start the app and tap "Start tracking" first, then run this script.

.EXAMPLE
    .\tools\simulate-route.ps1 -RoundTrip
#>
param(
    [string]$RouteFile = (Join-Path $PSScriptRoot 'demo-route.csv'),
    [double]$StepMeters = 20,
    [double]$SecondsPerStep = 1,
    [switch]$RoundTrip,
    [string]$Adb = (Join-Path $env:LOCALAPPDATA 'Android\Sdk\platform-tools\adb.exe')
)

$ErrorActionPreference = 'Stop'
$inv = [System.Globalization.CultureInfo]::InvariantCulture
$random = [System.Random]::new(533)
$metersPerDegree = 111320.0

function Send-Fix([double]$Latitude, [double]$Longitude) {
    # The emulator console takes longitude first, then latitude.
    & $Adb emu geo fix $Longitude.ToString('F6', $inv) $Latitude.ToString('F6', $inv) | Out-Null
    Start-Sleep -Milliseconds ([int]($SecondsPerStep * 1000))
}

function Get-DistanceMeters($a, $b) {
    $dy = ($b.Lat - $a.Lat) * $metersPerDegree
    $dx = ($b.Lon - $a.Lon) * $metersPerDegree * [Math]::Cos($a.Lat * [Math]::PI / 180)
    [Math]::Sqrt($dx * $dx + $dy * $dy)
}

function Invoke-Dwell($point, [int]$Seconds) {
    $steps = [Math]::Max(1, [int]($Seconds / $SecondsPerStep))
    for ($i = 0; $i -lt $steps; $i++) {
        # Up to about 4 m of jitter in each direction.
        $jitterLat = ($random.NextDouble() - 0.5) * 8 / $metersPerDegree
        $jitterLon = ($random.NextDouble() - 0.5) * 8 / ($metersPerDegree * [Math]::Cos($point.Lat * [Math]::PI / 180))
        Send-Fix ($point.Lat + $jitterLat) ($point.Lon + $jitterLon)
    }
}

function Invoke-Route($points) {
    for ($i = 0; $i -lt $points.Count; $i++) {
        $p = $points[$i]
        if ($i -gt 0) {
            $prev = $points[$i - 1]
            $n = [Math]::Max(1, [int][Math]::Ceiling((Get-DistanceMeters $prev $p) / $StepMeters))
            for ($k = 1; $k -le $n; $k++) {
                $t = $k / $n
                Send-Fix ($prev.Lat + ($p.Lat - $prev.Lat) * $t) ($prev.Lon + ($p.Lon - $prev.Lon) * $t)
            }
        }
        if ($p.Dwell -gt 0) {
            Write-Host ("  staying {0} s at {1:F5}, {2:F5}" -f $p.Dwell, $p.Lat, $p.Lon)
            Invoke-Dwell $p $p.Dwell
        }
    }
}

if (-not (Test-Path $Adb)) { throw "adb not found at $Adb. Pass -Adb with the path to adb.exe." }

$points = @(Get-Content $RouteFile |
    Where-Object { $_.Trim() -and -not $_.StartsWith('#') } |
    ConvertFrom-Csv |
    ForEach-Object {
        [pscustomobject]@{
            Lat   = [double]::Parse($_.latitude, $inv)
            Lon   = [double]::Parse($_.longitude, $inv)
            Dwell = [int]$_.dwell_seconds
        }
    })

Write-Host "Playing $($points.Count) route points from $RouteFile"
Invoke-Route $points

if ($RoundTrip) {
    Write-Host "Walking back to the start"
    $back = @($points[($points.Count - 1)..0])
    $back[0] = [pscustomobject]@{ Lat = $back[0].Lat; Lon = $back[0].Lon; Dwell = 0 } # already stayed here
    Invoke-Route $back
}

Write-Host "Route finished."
