param([string]$Directory = "Logs/CityTransit")
$ErrorActionPreference = 'Stop'
foreach ($route in 'fdr','manhattan') {
    $lines = Get-Content (Join-Path $Directory "$route.log")
    $events = @($lines -match 'RR_TRANSIT phase=')
    $order = ($events -replace '^.*phase=(\d+).*$', '$1') -join ','
    if ($order -ne '0,1,2,3,4,5,6') { throw "$route incomplete stop sequence $order" }
    if ($lines -match 'Exception|error' -or !($lines -match 'RR_QUIT')) { throw "$route runtime failure" }
    foreach ($phase in 2,3) {
        if ($events[$phase] -notmatch 'open=1.00 leaves=4 riders=True brake=True') {
            throw "$route boarding interlock failed at phase $phase"
        }
    }
    if ($events[5] -notmatch 'open=0.00 .*brake=True' -or $events[6] -notmatch 'open=0.00 .*brake=False') {
        throw "$route released brakes before the doors closed"
    }
    Write-Output "$route passed boarding, door closure and departure checks"
}
