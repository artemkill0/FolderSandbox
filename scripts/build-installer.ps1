param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$IsccPath = ""
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")

if (-not $IsccPath) {
    $candidates = @(
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles(x86)\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { $IsccPath = $c; break }
    }
}

if (-not $IsccPath -or -not (Test-Path $IsccPath)) {
    throw "ISCC.exe (Inno Setup Compiler) not found. Install Inno Setup 6 or pass -IsccPath."
}

# Ensure portable publish artifacts exist
$publishScript = Join-Path $root "scripts\publish-win-x64.ps1"
if (-not (Test-Path (Join-Path $root "artifacts\publish\cli\fsb.exe")) -or -not (Test-Path (Join-Path $root "artifacts\publish\gui\FolderSandbox.exe"))) {
    Write-Host "Publish artifacts missing; running publish-win-x64.ps1..." -ForegroundColor Yellow
    & $publishScript -Configuration $Configuration -Runtime $Runtime
}

$iss = Join-Path $root "installer\FolderSandbox.iss"
Write-Host "Building installer with: $IsccPath" -ForegroundColor Cyan
& $IsccPath $iss
if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE" }

$setup = Get-ChildItem (Join-Path $root "artifacts\installer") -Filter "*.exe" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($setup) {
    $hash = (Get-FileHash $setup.FullName -Algorithm SHA256).Hash.ToLower()
    "$hash  $($setup.Name)" | Set-Content -Path (Join-Path $setup.DirectoryName "SHA256SUMS.txt") -Encoding ascii
    Write-Host "Installer ready: $($setup.FullName)" -ForegroundColor Green
    Write-Host "SHA256: $hash"
}
