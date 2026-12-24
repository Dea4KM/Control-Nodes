# Runs at sign-in: opens the viewer, then records installed programs. -NoWindow skips the viewer.
param([switch]$NoWindow)
$ErrorActionPreference = 'SilentlyContinue'
$data = "$env:LOCALAPPDATA\ControlNodes"
New-Item $data -ItemType Directory -Force | Out-Null
Copy-Item "$PSScriptRoot\control-nodes.html" $data -Force
function Open-Viewer { Start-Process msedge "--app=`"$(([Uri]"$data\control-nodes.html").AbsoluteUri)`"" }
$first = $false
$mutex = New-Object Threading.Mutex($true, 'ControlNodesTracker', [ref]$first)
if (-not $first) { Open-Viewer; return }

function Get-Programs {
  Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*',
    'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*',
    'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' |
    Where-Object { $_.DisplayName -and -not $_.SystemComponent }
}
function Get-Drivers { (Get-ChildItem "$env:windir\System32\DriverStore\FileRepository" -Directory).Name }
function Get-Record($p) {
  $dir = "$($p.InstallLocation)".Trim('"').TrimEnd('\')
  $files = @(); $needs = @{}
  # A drive root or missing folder is not listed.
  if ($dir.Length -gt 3 -and (Test-Path -LiteralPath $dir)) {
    $all = @(Get-ChildItem -LiteralPath $dir -Recurse -File | Where-Object { $_.FullName.Substring($dir.Length) -notlike '*\steamapps\common\*' })
    $files = @($all | Select-Object -First 200 -ExpandProperty FullName)
    if ($all.Count -gt 200) { $files += "...and $($all.Count - 200) more" }
    foreach ($f in $all | Where-Object { $_.Extension -in '.exe','.dll' -and $_.Length -lt 60MB } | Select-Object -First 40) {
      $text = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($f.FullName))
      foreach ($m in [regex]::Matches($text, '(?i)\b(msvc[rp]\d{2,3}|vcruntime\d{3}|d3d9|d3d1[12]|d3dx\d+_\d+|xinput\d_\d|nvapi(64)?|vulkan-1|opengl32|mscoree)\.dll')) { $needs[$m.Value.ToLower()] = 1 }
    }
  }
  @{ key = $p.PSPath; name = $p.DisplayName; publisher = $p.Publisher; folder = $dir; when = (Get-Date -Format 'yyyy-MM-dd HH:mm')
     files = $files; needs = @($needs.Keys | Sort-Object); created = @(); drivers = @(); also = @() }
}
$list = New-Object Collections.ArrayList
if (Test-Path "$data\programs.json") { foreach ($r in (Get-Content "$data\programs.json" -Raw -Encoding UTF8 | ConvertFrom-Json)) { [void]$list.Add($r) } }
function Save-List {
  $json = ConvertTo-Json -InputObject @($list.ToArray()) -Depth 5 -Compress
  Set-Content "$data\programs.json" $json -Encoding UTF8
  Set-Content "$data\programs.js" "window.PROGRAMS=$json;" -Encoding UTF8
}
$known = @{}; foreach ($r in $list) { $known[$r.key] = 1 }
$firstRun = $list.Count -eq 0
$drivers = @(Get-Drivers)

$watch = New-Object IO.FileSystemWatcher 'C:\'
$watch.IncludeSubdirectories = $true; $watch.InternalBufferSize = 65536
Register-ObjectEvent $watch Created -SourceIdentifier new | Out-Null
$watch.EnableRaisingEvents = $true
$recent = New-Object Collections.ArrayList

# First run: record what is already installed.
if ($firstRun) { foreach ($p in Get-Programs) { [void]$list.Add((Get-Record $p)); $known[$p.PSPath] = 1 } }
Save-List
if (-not $NoWindow) { Open-Viewer }

while ($true) {
  Start-Sleep 5
  foreach ($e in Get-Event -SourceIdentifier new) {
    $path = $e.SourceEventArgs.FullPath
    if ($path -notmatch '\\(Temp|\$Recycle\.Bin|Prefetch|WinSxS|Logs|Cache|ControlNodes)\\') { [void]$recent.Add(@{ p = $path; t = $e.TimeGenerated }) }
    Remove-Event -EventIdentifier $e.EventIdentifier
  }
  while ($recent.Count -and ($recent[0].t -lt (Get-Date).AddMinutes(-30) -or $recent.Count -gt 5000)) { $recent.RemoveAt(0) }
  $new = @(Get-Programs | Where-Object { -not $known[$_.PSPath] })
  if (-not $new) { continue }
  Start-Sleep 60   # let the installer finish
  $new = @(Get-Programs | Where-Object { -not $known[$_.PSPath] })
  foreach ($e in Get-Event -SourceIdentifier new) { [void]$recent.Add(@{ p = $e.SourceEventArgs.FullPath; t = $e.TimeGenerated }); Remove-Event -EventIdentifier $e.EventIdentifier }
  $now = @(Get-Drivers)
  foreach ($p in $new) {
    $r = Get-Record $p
    $r.created = @($recent | ForEach-Object { $_.p } | Select-Object -Unique -Last 300)
    $r.drivers = @($now | Where-Object { $drivers -notcontains $_ })
    $r.also = @($new | Where-Object { $_.PSPath -ne $p.PSPath } | ForEach-Object { $_.DisplayName })
    [void]$list.Add($r); $known[$p.PSPath] = 1
  }
  $drivers = $now; $recent.Clear(); Save-List
}
