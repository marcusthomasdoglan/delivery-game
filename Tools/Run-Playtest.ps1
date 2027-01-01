# Runs the automated playtest against Logs/PlaytestBuild (see PlaytestBuild.Build).
# coop: host, client and 3 extra players on the flat course. forestcoop: host and client in the rainforest.
# boat: four players on the river boat, the whole river, getting in and out, New Run.
# daynight: a whole day in seconds, with a player who joins at dusk.
# lights: flashlights and lantern at night, seen by two players, with timing.
# stalker: the bamboo monster and two players: hiding, waking, catching, escaping, walking, everyone caught.
# chase: six maps, one player each who freezes, walks, sprints or hides from the bamboo monster, and six patrols without players near.
# film: pictures of the bamboo monster walking, hunting and catching, 30 a second, to judge how it moves.
# steps: footsteps on every kind of ground, heard by two players. Saves what they heard as own-steps.wav and other-steps.wav.
# pool: full check of the maps given with -Seeds, spread over 12 processes. GOOD lines are safe for RainforestCoopSetup.CheckedSeeds.
# beach: rams the boat into the banks of eight maps, gets out and back in, and checks it always gets away again.
# limits: one player tries to climb the ridge around the map on all four sides.
# vines: up every ramp, over every vine across the river, with a package and with a second player who watches.
# drown: the deep river: slipping in at the bank, saved by the boat, going under in the middle, seen by a second player.
# forest: rainforest scene; run it alone so its frame rate is meaningful. seeds: 48 random maps and 7 fixed ones. colors: ground color comparison.
param([ValidateSet("coop","forest","forestcoop","seeds","colors","boat","beach","daynight","lights","pool","stalker","chase","film","steps","limits","vines","drown")][string]$Mode = "coop", [int]$TimeoutSeconds = 300, [int[]]$Seeds = @())
$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$exe = Join-Path $root "Logs\PlaytestBuild\DeliveryPlaytest.exe"
if (!(Test-Path -LiteralPath $exe)) { throw "Build the playtest first: $exe" }
$out = Join-Path $root ("Logs\Playtest-{0}-{1:yyyyMMdd-HHmmss}" -f $Mode, (Get-Date))
New-Item -ItemType Directory -Path $out | Out-Null
$roles = @(switch ($Mode) {
    "coop" { "host", "client", "extra1", "extra2", "extra3" }
    "forestcoop" { "fhost", "fclient" }
    "daynight" { "nhost", "nclient", "nlate" }
    "lights" { "lhost", "lclient" }
    "stalker" { "shost", "sclient" }
    "steps" { "whost", "wclient" }
    "vines" { "vhost", "vclient" }
    "drown" { "dhost", "dclient" }
    "chase" { 1..12 | ForEach-Object { "chase$_" } }
    "film" { "film1", "film2", "film3" }
    "pool" { 1..12 | ForEach-Object { "seeds$_" } }
    "boat" { "bhost", "brider1", "brider2", "brider3" }
    "beach" { "beach1", "beach2", "beach3", "beach4", "beach5", "beach6", "beach7", "beach8" }
    "seeds" { "seeds1", "seeds2", "seeds3", "seeds4", "seeds5", "seeds6", "seeds7" }
    default { $Mode }
})
$players = foreach ($role in $roles) {
    $extra = ""
    if ($Mode -eq "pool") {
        $first = [int]$role.Substring(5) - 1
        $mine = for ($i = $first; $i -lt $Seeds.Count; $i += 12) { $Seeds[$i] }
        if (!$mine) { continue }
        $extra = " -ptseeds " + ($mine -join ",")
    }
    elseif ($Seeds.Count -gt 0) { $extra = " -ptseeds " + $Seeds[0] }
    $graphics = if ($role -in "host", "forest", "fhost", "fclient", "colors", "bhost", "brider1", "limits", "nhost", "lhost", "shost", "sclient", "film1", "film2", "film3", "vhost", "vclient", "dhost") { "" } else { "-nographics" }
    $p = Start-Process -FilePath $exe -PassThru -WindowStyle Hidden -ArgumentList "-batchmode $graphics -ptrole $role -ptdir `"$out`" -logFile `"$out\$role.log`"$extra"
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
