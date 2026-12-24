#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
$to = "$env:ProgramFiles\ControlNodes"
New-Item $to -ItemType Directory -Force | Out-Null
Copy-Item "$PSScriptRoot\ControlNodes.ps1","$PSScriptRoot\control-nodes.html","$PSScriptRoot\Uninstall.ps1" $to -Force
$run = "powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$to\ControlNodes.ps1`""
Set-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run' ControlNodes $run
$key = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ControlNodes'
New-Item $key -Force | Out-Null
$values = @{ DisplayName = 'Control Nodes'; DisplayVersion = '0.2'; Publisher = 'Control Nodes'; InstallLocation = $to
  UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$to\Uninstall.ps1`"" }
foreach ($v in $values.GetEnumerator()) { Set-ItemProperty $key $v.Key $v.Value }
Write-Host 'Installed. Restart Windows to start Control Nodes.'
