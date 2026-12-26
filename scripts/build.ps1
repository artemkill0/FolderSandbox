[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..')

Push-Location $repoRoot
try {
    Write-Host "==> dotnet restore"
    dotnet restore FolderSandbox.slnx

    Write-Host "==> dotnet build ($Configuration)"
    dotnet build FolderSandbox.slnx -c $Configuration --no-restore

    if (-not $SkipTests) {
        Write-Host "==> dotnet test ($Configuration)"
        dotnet test FolderSandbox.slnx -c $Configuration --no-build --verbosity normal
    }

    Write-Host "Build completed."
}
finally {
    Pop-Location
}
