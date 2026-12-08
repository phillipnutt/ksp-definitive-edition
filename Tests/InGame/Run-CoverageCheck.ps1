# Runs the RemoteTech contract coverage in-game check (CoverageCheck.cs) once on a test install, then puts the install
# back exactly as it was. Same clean-up as Run-RouteCheck.ps1 (the fastest-route check).
#   - Refuses to start if KSP is running, if it's pointed at the main install, or if anything it adds already exists.
#   - Notes every file in the install (size and time) and keeps copies of the files KSP rewrites on a launch,
#     plus whole copies of PluginData and KSP_x64_Data\Plugins.
#   - Adds, for this run only: the mods the check needs that the install lacks (copied from the main install, the files
#     CKAN lists, md5-checked; see -FileList: RemoteTech, Contract Configurator and its RemoteTech contracts), the new
#     DETweaks.dll with the new CoverageProbe.cfg, the check plugin and its test parts, and the test save's own
#     RemoteTech_Settings.cfg (RemoteTechSettingsTest.cfg: not RemoteTech's defaults), put in saves\zz_Coverage before
#     KSP starts, with a copy for the check to compare against; the file as KSP left it is archived.
#   - Launches KSP once and waits for the check to quit it. Closes only the KSP it started: after a timeout, or at once
#     if any other KSP starts meanwhile (Phil's main game).
#   - Archives results, screenshots and logs in out\<time>.
#   - Removes everything it added, puts back the rewritten files, deletes any other new file, and reports any file that
#     differs from before.
# Build first: MSBuild on ..\..\DETweaks.csproj (with -p:SkipInstall=true) and on CoverageCheck.csproj.
param(
  [Parameter(Mandatory = $true)][string]$KspRoot,
  [string]$MainRoot = 'C:\Program Files (x86)\Steam\steamapps\common\Kerbal Space Program',
  [Parameter(Mandatory = $true)][string]$FileList,   # tab-separated: module, file (relative to the KSP root), bytes, md5
  [Parameter(Mandatory = $true)][string[]]$SettingsFiles,   # the new Settings\CoverageProbe.cfg
  [string]$SaveSettings,   # the test save's RemoteTech_Settings.cfg (default: RemoteTechSettingsTest.cfg here)
  [int]$TimeoutMinutes = 20,
  [int]$StartMinutes = 10
)
$ErrorActionPreference = 'Stop'
$K = (Resolve-Path $KspRoot).Path.TrimEnd('\')
$here = $PSScriptRoot
if (-not $SaveSettings) { $SaveSettings = Join-Path $here 'RemoteTechSettingsTest.cfg' }
$repo = (Resolve-Path (Join-Path $here '..\..')).Path
$arch = Join-Path $here ('out\' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-coverage')

if ($K -eq (Resolve-Path $MainRoot).Path.TrimEnd('\')) { 'ABORT: never on the main install'; exit 2 }
if (Get-Process KSP_x64 -ErrorAction SilentlyContinue) { 'ABORT: KSP is running'; exit 2 }
foreach ($s in @($SettingsFiles) + $SaveSettings) { if (-not (Test-Path $s)) { "ABORT: no settings file $s"; exit 2 } }
$rows = Import-Csv $FileList -Delimiter "`t"
$tempTop = @($rows | ForEach-Object { ($_.file -split '/')[0..1] -join '\' } | Sort-Object -Unique) + @('GameData\zzz_DefinitiveEdition', 'GameData\zz_CoverageCheck', 'CoverageCheck', 'saves\zz_Coverage')
foreach ($t in $tempTop) { if (Test-Path "$K\$t") { "ABORT: $t already exists in $K"; exit 3 } }
New-Item -ItemType Directory -Force $arch, "$arch\kept" | Out-Null
"Temporary folders: $($tempTop -join ', ')"

function Snapshot { Get-ChildItem $K -Recurse -File -Force | ForEach-Object { [pscustomobject]@{ Path = $_.FullName.Substring($K.Length + 1); Len = $_.Length; Time = $_.LastWriteTimeUtc.Ticks } } }
$before = @{}; foreach ($f in Snapshot) { $before[$f.Path] = $f }
$dirsBefore = @{}; Get-ChildItem $K -Recurse -Directory -Force | ForEach-Object { $dirsBefore[$_.FullName.Substring($K.Length + 1)] = 1 }
"Install has $($before.Count) files and $($dirsBefore.Count) folders before the run"

$keptFiles = @('settings.cfg', 'PartDatabase.cfg', 'KSP.log') + (Get-ChildItem "$K\GameData" -File -Filter 'ModuleManager.*' | Where-Object { $_.Extension -ne '.dll' } | ForEach-Object { 'GameData\' + $_.Name })
$keptFiles += Get-ChildItem $K -Recurse -File -Force | Where-Object {
    $_.Length -lt 2MB -and $_.Extension -in '.cfg', '.xml', '.log', '.txt', '.json', '.dat', '.settings', '.ksp' -and
    $_.FullName -notlike "$K\saves\*" -and $_.FullName -notlike "$K\KSP_x64_Data\*" } | ForEach-Object { $_.FullName.Substring($K.Length + 1) }
$keptFiles = @($keptFiles | Sort-Object -Unique)
$keptHash = @{}
foreach ($f in $keptFiles) { if (Test-Path "$K\$f") { $dst = "$arch\kept\$f"; New-Item -ItemType Directory -Force (Split-Path $dst) | Out-Null; Copy-Item "$K\$f" $dst -Force; $keptHash[$f] = (Get-FileHash "$K\$f" -Algorithm MD5).Hash } }
"Kept $($keptHash.Count) files KSP may rewrite"
$wholeDirs = @(@('PluginData', 'KSP_x64_Data\Plugins') | Where-Object { Test-Path "$K\$_" })
foreach ($d in $wholeDirs) {
  robocopy "$K\$d" "$arch\whole\$d" /E /COPY:DAT /DCOPY:T /R:1 /W:1 /NP /NFL /NDL /NJH /NJS | Out-Null
  if ($LASTEXITCODE -ge 8) { "ABORT: couldn't copy $d whole (robocopy $LASTEXITCODE)"; exit 4 }
}
"Copied whole: $($wholeDirs -join ', ')"

try {
  $bad = 0
  foreach ($r in $rows) {
    $src = Join-Path $MainRoot ($r.file -replace '/', '\'); $dst = Join-Path $K ($r.file -replace '/', '\')
    New-Item -ItemType Directory -Force (Split-Path $dst) | Out-Null
    Copy-Item $src $dst -Force
    if ((Get-FileHash $dst -Algorithm MD5).Hash.ToLower() -ne $r.md5) { $bad++; "MD5 MISMATCH $($r.file)" }
  }
  "Copied $($rows.Count) files for the run ($bad md5 mismatches)"
  if ($bad) { throw 'copy mismatch' }
  if (Test-Path "$K\GameData\KSPCommunityFixes") {
    New-Item -ItemType Directory -Force "$K\GameData\KSPCommunityFixes\PluginData" | Out-Null
    Set-Content "$K\GameData\KSPCommunityFixes\PluginData\PNGTextureCache.cfg" "userOptInChoiceDone = True`r`ntextureCacheEnabled = False" -Encoding ascii
  }
  # The pack's plugin (new build) and its settings; the check and its test parts.
  New-Item -ItemType Directory -Force "$K\GameData\zzz_DefinitiveEdition\Plugins", "$K\GameData\zzz_DefinitiveEdition\Settings", "$K\GameData\zz_CoverageCheck\Plugins", "$K\CoverageCheck" | Out-Null
  Copy-Item "$repo\bin\Release\DETweaks.dll" "$K\GameData\zzz_DefinitiveEdition\Plugins\" -Force
  foreach ($s in $SettingsFiles) { Copy-Item $s "$K\GameData\zzz_DefinitiveEdition\Settings\" -Force; "Setting: $(Split-Path $s -Leaf) md5 $((Get-FileHash $s -Algorithm MD5).Hash.ToLower())" }
  Copy-Item "$here\bin\CoverageCheck.dll" "$K\GameData\zz_CoverageCheck\Plugins\" -Force
  Copy-Item "$here\CoverageTest.cfg" "$K\GameData\zz_CoverageCheck\" -Force
  Set-Content "$K\CoverageCheck\run.flag" 'run' -Encoding ascii
  New-Item -ItemType Directory -Force "$K\saves\zz_Coverage" | Out-Null
  Copy-Item $SaveSettings "$K\saves\zz_Coverage\RemoteTech_Settings.cfg" -Force
  Copy-Item $SaveSettings "$K\CoverageCheck\expected-RemoteTech_Settings.cfg" -Force
  "Test save's RemoteTech_Settings.cfg md5 $((Get-FileHash "$K\saves\zz_Coverage\RemoteTech_Settings.cfg" -Algorithm MD5).Hash.ToLower())"
  "DETweaks DLL md5 " + (Get-FileHash "$K\GameData\zzz_DefinitiveEdition\Plugins\DETweaks.dll" -Algorithm MD5).Hash.ToLower()

  if (Get-Process KSP_x64 -ErrorAction SilentlyContinue) { throw 'a KSP started while the files were copied' }
  $p = Start-Process -FilePath "$K\KSP_x64.exe" -WorkingDirectory $K -PassThru
  $t0 = Get-Date; "Started KSP pid $($p.Id) at $($t0.ToString('HH:mm:ss'))"
  $res = "$K\CoverageCheck\results.log"; $stuck = $null
  while (-not $p.HasExited) {
    Start-Sleep -Seconds 5
    $age = ((Get-Date) - $t0).TotalMinutes
    $other = @(Get-Process KSP_x64 -ErrorAction SilentlyContinue | Where-Object { $_.Id -ne $p.Id })
    if ($other) { $stuck = "another KSP started (pid $($other[0].Id)): closing the test KSP at once" }
    elseif (-not (Test-Path $res)) { if ($age -gt $StartMinutes) { $stuck = "the check never started ($StartMinutes min)" } }
    elseif (((Get-Date) - (Get-Item $res).LastWriteTime).TotalMinutes -gt 6) { $stuck = 'no progress for 6 min' }
    if ($age -gt $TimeoutMinutes) { $stuck = "over $TimeoutMinutes min" }
    if ($stuck) {
      "GIVING UP: $stuck; closing the KSP this script started"
      [void]$p.CloseMainWindow(); if (-not $p.WaitForExit(60000)) { Stop-Process -Id $p.Id -Force }
      break
    }
  }
  "KSP exited after $([int]((Get-Date) - $t0).TotalSeconds)s"
  Copy-Item "$K\KSP.log" "$arch\KSP.log" -Force
  if (Test-Path "$K\Logs\ModuleManager") { Copy-Item "$K\Logs\ModuleManager" "$arch\MM-logs" -Recurse -Force }
  Get-ChildItem "$K\CoverageCheck" -File | Where-Object { $_.Name -ne 'run.flag' } | Copy-Item -Destination $arch -Force
  if (Test-Path "$K\saves\zz_Coverage\RemoteTech_Settings.cfg") {
    Copy-Item "$K\saves\zz_Coverage\RemoteTech_Settings.cfg" "$arch\RemoteTech_Settings-after.cfg" -Force
    "Test save's RemoteTech_Settings.cfg after the run: md5 $((Get-FileHash "$arch\RemoteTech_Settings-after.cfg" -Algorithm MD5).Hash.ToLower())"
  } else { "Test save's RemoteTech_Settings.cfg: MISSING after the run" }
}
finally {
  foreach ($t in $tempTop) { if (Test-Path "$K\$t") { Remove-Item "$K\$t" -Recurse -Force } }
  foreach ($d in $wholeDirs) {
    robocopy "$arch\whole\$d" "$K\$d" /MIR /COPY:DAT /DCOPY:T /R:1 /W:1 /NP /NFL /NDL /NJH /NJS | Out-Null
    "Mirrored back whole: $d (robocopy $LASTEXITCODE$(if ($LASTEXITCODE -ge 8) { ', FAILED' }))"
  }
  $putBack = 0
  foreach ($f in $keptFiles) {
    try {
      if (Test-Path -LiteralPath "$arch\kept\$f") {
        if (-not (Test-Path -LiteralPath "$K\$f") -or (Get-FileHash -LiteralPath "$K\$f" -Algorithm MD5).Hash -ne $keptHash[$f]) {
          New-Item -ItemType Directory -Force (Split-Path "$K\$f") | Out-Null
          Copy-Item -LiteralPath "$arch\kept\$f" "$K\$f" -Force; $putBack++; "Put back: $f"
        }
        if ($before.ContainsKey($f)) { (Get-Item -LiteralPath "$K\$f" -Force).LastWriteTimeUtc = [DateTime]::new($before[$f].Time, [DateTimeKind]::Utc) }
      } elseif (Test-Path -LiteralPath "$K\$f") { Remove-Item -LiteralPath "$K\$f" -Force }
    } catch { "COULDN'T PUT BACK $f : $($_.Exception.Message)" }
  }
  $kbad = @($keptHash.Keys | Where-Object { -not (Test-Path "$K\$_") -or (Get-FileHash "$K\$_" -Algorithm MD5).Hash -ne $keptHash[$_] })
  "Rewritten files put back: $($keptHash.Count); md5 mismatches: " + $(if ($kbad) { $kbad -join ', ' } else { 'none' })
  $after = Snapshot
  $new = @($after | Where-Object { -not $before.ContainsKey($_.Path) })
  foreach ($n in $new) { "Removing new file: $($n.Path)"; try { Remove-Item -LiteralPath "$K\$($n.Path)" -Force } catch { "COULDN'T REMOVE $($n.Path) : $($_.Exception.Message)" } }
  $changed = @($after | Where-Object { $before.ContainsKey($_.Path) -and -not $keptHash.ContainsKey($_.Path) -and ($before[$_.Path].Len -ne $_.Len -or $before[$_.Path].Time -ne $_.Time) })
  $afterPaths = @{}; foreach ($a in $after) { $afterPaths[$a.Path] = 1 }
  $missing = @($before.Keys | Where-Object { -not $afterPaths.ContainsKey($_) })
  "Other files changed: " + $(if ($changed) { ($changed | ForEach-Object Path) -join ', ' } else { 'none' })
  "Files missing: " + $(if ($missing) { $missing -join ', ' } else { 'none' })
  Get-ChildItem $K -Recurse -Directory -Force | Sort-Object { $_.FullName.Length } -Descending | ForEach-Object {
    $rel = $_.FullName.Substring($K.Length + 1)
    if (-not $dirsBefore.ContainsKey($rel) -and -not (Get-ChildItem -LiteralPath $_.FullName -Force)) { "Removing new empty folder: $rel"; Remove-Item -LiteralPath $_.FullName -Force } }
  $dirsGone = @($dirsBefore.Keys | Where-Object { -not (Test-Path -LiteralPath "$K\$_") })
  "Folders missing: " + $(if ($dirsGone) { $dirsGone -join ', ' } else { 'none' })
  $files = @(Get-ChildItem $K -Recurse -File -Force).Count; $dirs = @(Get-ChildItem $K -Recurse -Directory -Force).Count
  "Install now: $files files / $dirs folders (before: $($before.Count) / $($dirsBefore.Count))"
  "Saves now: " + ((Get-ChildItem "$K\saves" -Directory | ForEach-Object Name) -join ', ')
  "KSP running: " + [bool](Get-Process KSP_x64 -ErrorAction SilentlyContinue)
  "Archive: $arch"
}
Get-Content "$arch\results.log" -ErrorAction SilentlyContinue | Select-String 'FAIL|DONE|FATAL'
