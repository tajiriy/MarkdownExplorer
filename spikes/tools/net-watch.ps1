# Watch TCP connections made by a process and all of its descendants (e.g. msedgewebview2.exe).
# Samples every 300 ms for -Seconds. Prints unique remote endpoints (non-loopback) with the owning process,
# and maps remote IPs to names using the local DNS client cache (no extra network traffic).
param(
    [Parameter(Mandatory = $true)][int]$ProcessId,
    [int]$Seconds = 20
)
$ErrorActionPreference = "Stop"
$seen = @{}
$deadline = (Get-Date).AddSeconds($Seconds)
while ((Get-Date) -lt $deadline) {
    $all = Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, Name
    $tree = @{ $ProcessId = "root" }
    do {
        $added = $false
        foreach ($p in $all) {
            if (-not $tree.ContainsKey([int]$p.ProcessId) -and $tree.ContainsKey([int]$p.ParentProcessId)) {
                $tree[[int]$p.ProcessId] = $p.Name; $added = $true
            }
        }
    } while ($added)
    $conns = Get-NetTCPConnection -ErrorAction SilentlyContinue | Where-Object { $tree.ContainsKey([int]$_.OwningProcess) }
    foreach ($c in $conns) {
        $ip = $c.RemoteAddress
        if ($ip -in @("0.0.0.0", "::", "127.0.0.1", "::1") -or $ip -like "127.*") { continue }
        $key = "$ip`:$($c.RemotePort)"
        if (-not $seen.ContainsKey($key)) { $seen[$key] = "$($tree[[int]$c.OwningProcess]) pid=$($c.OwningProcess) state=$($c.State)" }
    }
    Start-Sleep -Milliseconds 300
}
$cache = @{}
foreach ($d in (Get-DnsClientCache -ErrorAction SilentlyContinue)) { if ($d.Data -and -not $cache.ContainsKey($d.Data)) { $cache[$d.Data] = $d.Entry } }
if ($seen.Count -eq 0) { "no external TCP connections" }
foreach ($k in $seen.Keys) {
    $ip = ($k -split ':(?=\d+$)')[0]
    $name = if ($cache.ContainsKey($ip)) { $cache[$ip] } else { "?" }
    "$k  $name  ($($seen[$k]))"
}
