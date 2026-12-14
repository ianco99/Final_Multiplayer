param(
    [string]$OutputFolder = (Join-Path $PSScriptRoot 'Release'),
    [switch]$SkipZip
)

$ErrorActionPreference = 'Stop'
$repository = $PSScriptRoot
$unityBuilds = Join-Path $repository 'Multijugador-2026\Builds'
$staging = Join-Path $OutputFolder 'staging'
$runtime = 'win-x64'

function Publish-ConsoleApp([string]$projectPath, [string]$destination) {
    dotnet publish $projectPath -c Release -r $runtime --self-contained true -o $destination --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $projectPath" }
}

function Copy-Folder([string]$source, [string]$destination) {
    if (-not (Test-Path $source)) { throw "Missing $source. Build it first (Unity: Shooter/Build/All Three)." }
    New-Item -ItemType Directory -Force $destination | Out-Null
    Copy-Item -Path (Join-Path $source '*') -Destination $destination -Recurse -Force
}

if (Test-Path $OutputFolder) { Remove-Item -Recurse -Force $OutputFolder }
New-Item -ItemType Directory -Force $staging | Out-Null

$library = Join-Path $staging '1-LibreriaBase'
dotnet build (Join-Path $repository 'BaseDLL_Standalone\BaseDLL\BaseDLL.csproj') -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'BaseDLL build failed' }
New-Item -ItemType Directory -Force $library | Out-Null
Copy-Item (Join-Path $repository 'BaseDLL_Standalone\BaseDLL\bin\Release\netstandard2.1\BaseDLL.dll') $library
Copy-Item (Join-Path $repository 'BaseDLL_Standalone\lib\Steamworks\Windows-x64\*') $library
Copy-Item (Join-Path $repository 'Multijugador-2026\Assets\Plugins\0Harmony.dll') $library
Copy-Item (Join-Path $repository 'Multijugador-2026\Assets\Plugins\LiteDB.dll') $library

$relayUdp = Join-Path $staging '4-ServidorNoAutoritativoUDP'
$relaySteam = Join-Path $staging '6-ServidorNoAutoritativoSteam'
Publish-ConsoleApp (Join-Path $repository 'RelayServer\RelayServer.Udp\RelayServer.Udp.csproj') $relayUdp
Publish-ConsoleApp (Join-Path $repository 'RelayServer\RelayServer.Steam\RelayServer.Steam.csproj') $relaySteam

$authoritativeUdp = Join-Path $staging '3-ServidorAutoritativoUDP'
$authoritativeSteam = Join-Path $staging '5-ServidorAutoritativoSteam'
Copy-Folder (Join-Path $unityBuilds 'Matchmaker\Servers\AuthoritativeServer') $authoritativeUdp
Copy-Folder (Join-Path $unityBuilds 'Matchmaker\Servers\AuthoritativeServer') $authoritativeSteam

Copy-Folder (Join-Path $unityBuilds 'ClientClientAuthoritative') (Join-Path $staging '7-ClienteAutoritativo')
Copy-Folder (Join-Path $unityBuilds 'ClientServerAuthoritative') (Join-Path $staging '8-ClienteNoAutoritativo')

$matchmaker = Join-Path $staging '2-Matchmaker'
Publish-ConsoleApp (Join-Path $repository 'Matchmaker\Matchmaker\Matchmaker.csproj') $matchmaker
Copy-Folder $authoritativeUdp (Join-Path $matchmaker 'Servers\AuthoritativeServer')
Copy-Folder $relayUdp (Join-Path $matchmaker 'Servers\RelayServerUdp')
Copy-Folder $relaySteam (Join-Path $matchmaker 'Servers\RelayServerSteam')

if ($SkipZip) {
    Write-Output "Unpacked release ready in $staging"
    return
}

foreach ($folder in Get-ChildItem $staging -Directory) {
    $zipPath = Join-Path $OutputFolder ($folder.Name + '.zip')
    Compress-Archive -Path (Join-Path $folder.FullName '*') -DestinationPath $zipPath -Force
    Write-Output "packed $zipPath"
}

Copy-Item (Join-Path $repository 'Docs\NetBanana-UserGuide.pdf') $OutputFolder
Remove-Item -Recurse -Force $staging
Write-Output "Release ready in $OutputFolder"
