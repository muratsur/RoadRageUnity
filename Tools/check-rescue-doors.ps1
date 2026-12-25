# Validate Windows -dispatchcheck captures, including a Canyon -towheavy run.
param([string]$Directory = (Join-Path $PSScriptRoot '../Logs/GripCheck'))
$ErrorActionPreference = 'Stop'
foreach ($name in 'greenwood','canyon','iceland','snow') {
    $log = Get-Content -LiteralPath (Join-Path $Directory "$name.log")
    if ($log -match 'Exception|error|hinge axes separated' -or !($log -match 'RR_QUIT')) {
        throw "$name had a runtime error or did not exit cleanly"
    }
    $events = $log -match 'RR_HINGE|RR_DISPATCH (secured|loading|departing)'
    foreach ($role in 0..3) {
        $contact = $log -match "RR_CONTACT role=$role "
        if ($contact.Count -ne 1 -or $contact[0] -notmatch 'samples=([1-9][0-9]*) maxPalmGap=([0-9.,]+)') {
            throw "Missing handle samples for $name role $role"
        }
        $gap = [double]::Parse($Matches[2].Replace(',', '.'), [Globalization.CultureInfo]::InvariantCulture)
        if ($gap -gt .03) { throw "$name role $role exceeded the 3 cm grip tolerance ($gap m)" }
        if (!($log -match "RR_DOOR role=$role panels=[1-9]")) {
            throw "$name did not split the cab mesh for role $role"
        }
        $sequence = ($events -match "RR_HINGE role=$role |RR_DISPATCH") -join ' '
        if (($events -match "RR_HINGE role=$role ").Count -ne 4 -or
            $sequence -notmatch 'open=True .*open=False .*secured .*open=True .*open=False .*departing boarded=True') {
            throw "Invalid door sequence for $name role $role"
        }
    }
    $flatbed = $name -ne 'canyon'
    if (!($log -match "RR_DISPATCH finish cleared=True .*restored=True flatbed=$flatbed")) {
        throw "$name did not finish the expected recovery"
    }
    Write-Output "$name passed all four door checks and recovery"
}
