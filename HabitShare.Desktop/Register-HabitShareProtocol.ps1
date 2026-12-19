$ErrorActionPreference = 'Stop'

$applicationPath = Join-Path $PSScriptRoot 'HabitShare.Desktop.exe'
if (-not (Test-Path -LiteralPath $applicationPath -PathType Leaf)) {
    $releaseExe = Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'HabitShare-*-win-x64.exe' -File -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending |
        Select-Object -First 1
    if ($null -ne $releaseExe) {
        $applicationPath = $releaseExe.FullName
    }
}

if (-not (Test-Path -LiteralPath $applicationPath -PathType Leaf)) {
    throw "HabitShare Windows executable was not found beside this script in $PSScriptRoot. Keep this script next to HabitShare-*-win-x64.exe (or HabitShare.Desktop.exe)."
}

$protocolKey = 'HKCU:\Software\Classes\habitshare'
$commandKey = Join-Path $protocolKey 'shell\open\command'
New-Item -Path $protocolKey -Force | Out-Null
Set-Item -Path $protocolKey -Value 'URL:HabitShare Protocol'
New-ItemProperty -Path $protocolKey -Name 'URL Protocol' -Value '' -PropertyType String -Force | Out-Null
New-Item -Path $commandKey -Force | Out-Null
Set-Item -Path $commandKey -Value ('"{0}" "%1"' -f $applicationPath)

Write-Output "HabitShare links will open in this Windows user account using $applicationPath"