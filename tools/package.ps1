# Builds the download for players: one zip holding the game, with .NET included, and the licenses.
# Usage, from the folder above this one: pwsh tools/package.ps1 [-Architecture arm64]
param([ValidateSet('x64', 'arm64')][string]$Architecture = 'x64')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$project = Join-Path $root 'src/Sheepshead.App/Sheepshead.App.csproj'
$version = ([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version | Where-Object { $_ }
$out = Join-Path $root 'artifacts'
$folder = Join-Path $out "$Architecture/Sheepshead"
$zip = Join-Path $out "Sheepshead-$version-win-$Architecture.zip"
foreach ($old in $folder, $zip, "$zip.sha256") { if (Test-Path $old) { Remove-Item $old -Recurse } }

dotnet publish $project -c Release -r win-$Architecture --self-contained true -o $folder -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none
if ($LASTEXITCODE) { throw 'The build failed.' }
Get-ChildItem $folder -Filter *.pdb | Remove-Item

# The game contains .NET, whose licenses have to come with it.
$packages = (dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', ''
$runtime = Get-ChildItem (Join-Path $packages "microsoft.netcore.app.runtime.win-$Architecture") -Directory | Sort-Object { [version]($_.Name -replace '-.*') } | Select-Object -Last 1
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $folder 'LICENSE.txt')
Copy-Item (Join-Path $runtime 'LICENSE.TXT') (Join-Path $folder 'DOTNET-LICENSE.txt')
Copy-Item (Join-Path $runtime 'THIRD-PARTY-NOTICES.TXT') (Join-Path $folder 'DOTNET-THIRD-PARTY-NOTICES.txt')

Compress-Archive $folder $zip
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $(Split-Path $zip -Leaf)" | Set-Content "$zip.sha256"
Write-Output "$zip ($([math]::Round((Get-Item $zip).Length / 1MB)) MB, SHA-256 $hash)"
