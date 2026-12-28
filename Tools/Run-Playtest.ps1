# Runs the automated playtest against Logs/PlaytestBuild (see PlaytestBuild.Build).
# coop: host, client and 3 extra players on the flat course. forestcoop: host and client in the rainforest.
# forest: rainforest scene; run it alone so its frame rate is meaningful. seeds: 48 random maps. colors: ground color comparison.
param([ValidateSet("coop","forest","forestcoop","seeds","colors")][string]$Mode = "coop", [int]$TimeoutSeconds = 300)
$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$exe = Join-Path $root "Logs\PlaytestBuild\DeliveryPlaytest.exe"
if (!(Test-Path -LiteralPath $exe)) { throw "Build the playtest first: $exe" }
$out = Join-Path $root ("Logs\Playtest-{0}-{1:yyyyMMdd-HHmmss}" -f $Mode, (Get-Date))
New-Item -ItemType Directory -Path $out | Out-Null
$roles = @(switch ($Mode) {
    "coop" { "host", "client", "extra1", "extra2", "extra3" }
    "forestcoop" { "fhost", "fclient" }
    "seeds" { "seeds1", "seeds2", "seeds3", "seeds4", "seeds5", "seeds6" }
    default { $Mode }
})
$players = foreach ($role in $roles) {
    $graphics = if ($role -in "host", "forest", "fhost", "fclient", "colors") { "" } else { "-nographics" }
    $p = Start-Process -FilePath $exe -PassThru -WindowStyle Hidden -ArgumentList "-batchmode $graphics -ptrole $role -ptdir `"$out`" -logFile `"$out\$role.log`""
    $null = $p.Handle
    [pscustomobject]@{ Role = $role; Process = $p }
}
$watch = [Diagnostics.Stopwatch]::StartNew()
foreach ($player in $players) {
    $left = [Math]::Max(1, $TimeoutSeconds * 1000 - $watch.ElapsedMilliseconds)
    if (!$player.Process.WaitForExit([int]$left)) { $player.Process.Kill(); Write-Output "FAIL $($player.Role) did not exit and was stopped" }
    elseif ($player.Process.ExitCode -ne 0) { Write-Output "FAIL $($player.Role) exit code $($player.Process.ExitCode)" }
}
Write-Output "Finished in $([int]$watch.Elapsed.TotalSeconds)s. Results: $out"
foreach ($role in $roles) {
    Write-Output "== $role"
    $file = Join-Path $out "$role.txt"
    if (Test-Path -LiteralPath $file) { Get-Content -LiteralPath $file } else { Write-Output "FAIL no results written" }
}
