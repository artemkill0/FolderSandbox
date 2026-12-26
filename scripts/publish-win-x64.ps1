[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$OutputDir = 'artifacts'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..')

Push-Location $repoRoot
try {
    $publishRoot = Join-Path $repoRoot "$OutputDir/publish"
    $releaseDir  = Join-Path $repoRoot $OutputDir

    if (Test-Path $publishRoot) { Remove-Item -Recurse -Force $publishRoot }
    New-Item -ItemType Directory -Force -Path $publishRoot | Out-Null
    New-Item -ItemType Directory -Force -Path $releaseDir  | Out-Null

    $common = @(
        '-c', $Configuration
        '-r', $Runtime
        '--self-contained', 'true'
        '-p:PublishSingleFile=true'
        '-p:IncludeNativeLibrariesForSelfExtract=true'
        '-p:EnableCompressionInSingleFile=true'
        '-p:DebugType=none'
        '-p:DebugSymbols=false'
    )

    Write-Host "==> Publish CLI ($Runtime, $Configuration)"
    dotnet publish 'src/FolderSandbox.Cli/FolderSandbox.Cli.csproj' @common -o (Join-Path $publishRoot 'cli')

    Write-Host "==> Publish GUI ($Runtime, $Configuration)"
    dotnet publish 'src/FolderSandbox.Gui/FolderSandbox.Gui.csproj' @common -o (Join-Path $publishRoot 'gui')

    Write-Host "==> Collect artifacts"
    Copy-Item (Join-Path $publishRoot 'cli/fsb.exe') (Join-Path $releaseDir 'fsb.exe') -Force
    Copy-Item (Join-Path $publishRoot 'gui/FolderSandbox.exe') (Join-Path $releaseDir 'FolderSandbox.exe') -Force

    $hashPath = Join-Path $releaseDir 'SHA256SUMS.txt'
    $names = @('FolderSandbox.exe', 'fsb.exe')
    $hashLines = foreach ($name in $names) {
        $path = Join-Path $releaseDir $name
        $hash = (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $name"
    }
    $hashLines | Set-Content -Path $hashPath -Encoding ascii

    Write-Host "==> Artifacts ready in $releaseDir"
    Get-ChildItem -Path $releaseDir -File | Where-Object { $_.Name -in @('fsb.exe','FolderSandbox.exe','SHA256SUMS.txt') } | Select-Object Name, Length
    Write-Host ""
    Get-Content $hashPath
}
finally {
    Pop-Location
}
