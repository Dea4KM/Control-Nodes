# Removes Control Nodes. Asks for administrator rights if needed.
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')
if (-not $admin) { Start-Process powershell "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`"" -Verb RunAs; return }
Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" | Where-Object { $_.CommandLine -like '*\ControlNodes.ps1*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
Remove-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run' ControlNodes -ErrorAction SilentlyContinue
Remove-Item 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\ControlNodes' -Recurse -ErrorAction SilentlyContinue
Remove-Item "$env:LOCALAPPDATA\ControlNodes","$env:ProgramFiles\ControlNodes" -Recurse -Force -ErrorAction SilentlyContinue
