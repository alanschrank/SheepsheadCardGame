# Checks a zip built by package.ps1 as a player would get it: unpacks it, starts the game and closes it again.
# The PC has to be able to run that kind of program, so the arm64 zip needs an ARM PC.
# Usage, from the folder above this one: pwsh tools/check-package.ps1 [-Architecture arm64]
param([ValidateSet('x64', 'arm64')][string]$Architecture = 'x64')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = ([xml](Get-Content (Join-Path $root 'src/Sheepshead.App/Sheepshead.App.csproj') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ }
$zip = Join-Path $root "artifacts/Sheepshead-$version-win-$Architecture.zip"
if ((Get-Content "$zip.sha256").Split(' ')[0] -ne (Get-FileHash $zip -Algorithm SHA256).Hash) { throw 'The checksum does not match the zip.' }

$temp = Join-Path ([IO.Path]::GetTempPath()) "sheepshead-check-$([guid]::NewGuid())"
$game = $null
try {
    Expand-Archive $zip $temp
    $exe = Join-Path $temp 'Sheepshead/Sheepshead.exe'
    foreach ($license in 'LICENSE.txt', 'DOTNET-LICENSE.txt', 'DOTNET-THIRD-PARTY-NOTICES.txt') {
        if (-not (Test-Path (Join-Path $temp "Sheepshead/$license"))) { throw "$license is missing." }
    }

    # The program's own header says which processor it is for.
    $bytes = [IO.File]::ReadAllBytes($exe)
    $machine = [BitConverter]::ToUInt16($bytes, [BitConverter]::ToInt32($bytes, 0x3C) + 4)
    if ($machine -ne @{ x64 = 0x8664; arm64 = 0xAA64 }[$Architecture]) { throw "The program is not for $Architecture." }

    # Settings and results go to the temporary folder, not to those of whoever runs this.
    $env:SHEEPSHEAD_DATA = Join-Path $temp 'data'
    New-Item -ItemType Directory $env:SHEEPSHEAD_DATA | Out-Null
    $game = Start-Process $exe -PassThru
    $null = $game.Handle
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (-not $game.HasExited -and $game.MainWindowTitle -ne 'Sheepshead') {
        if ($clock.Elapsed.TotalSeconds -gt 60) { throw 'No game window after 60 seconds.' }
        Start-Sleep -Milliseconds 200
        $game.Refresh()
    }
    if ($game.HasExited) { throw "The game ended by itself with code $($game.ExitCode)." }
    $opened = $clock.Elapsed.TotalSeconds

    # Long enough for the computer players to start bidding.
    Start-Sleep 8
    $game.Refresh()
    if ($game.HasExited) { throw "The game ended by itself with code $($game.ExitCode)." }
    if (-not $game.Responding) { throw 'The game stopped responding.' }
    $null = $game.CloseMainWindow()
    if (-not $game.WaitForExit(15000)) { throw 'The game did not close.' }
    if ($game.ExitCode) { throw "The game closed with code $($game.ExitCode)." }
    Write-Output "$(Split-Path $zip -Leaf): opened in $([math]::Round($opened, 1)) seconds, kept running and closed normally"
}
finally {
    $env:SHEEPSHEAD_DATA = $null
    if ($game -and -not $game.HasExited) { $game.Kill(); $game.WaitForExit() }
    if (Test-Path $temp) { Remove-Item $temp -Recurse -ErrorAction Continue }
}
