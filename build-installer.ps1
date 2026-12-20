# Builds the LuaRepaks Windows Setup Wizard (Inno Setup 6)
# Usage: .\build-installer.ps1
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Join-Path $root "src\LuaRepaks\LuaRepaks.csproj"
$iss  = Join-Path $root "installer\LuaRepaks.iss"
$distDir = Join-Path $root "dist"
$payloadDir = Join-Path $distDir "installer-payload"

# Read <Version> from LuaRepaks.csproj so installer always stays in sync
[xml]$csprojXml = Get-Content $proj
$appVersion = ($csprojXml.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if ([string]::IsNullOrWhiteSpace($appVersion)) {
    $appVersion = "2.0.0"
}

# Locate Inno Setup 6 compiler (ISCC.exe)
$iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
if (-not $iscc) {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe"
    )
    $iscc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) not found. Install it via: winget install JRSoftware.InnoSetup"
}

Write-Host "Cleaning previous installer staging directory..." -ForegroundColor Cyan
Remove-Item $payloadDir -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $distDir | Out-Null

# Publish framework-dependent Release build (installer auto-checks & installs .NET 8.0 Desktop Runtime x64)
Write-Host "Publishing LuaRepaks v$appVersion (win-x64, framework-dependent)..." -ForegroundColor Cyan
dotnet publish $proj `
    -c Release `
    -r win-x64 `
    --self-contained false `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $payloadDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

Write-Host "Compiling Windows Setup Wizard with Inno Setup 6..." -ForegroundColor Cyan
& $iscc `
    "/DAppVersion=$appVersion" `
    "/DPublishDir=$payloadDir" `
    "/DOutputDirPath=$distDir" `
    $iss

if ($LASTEXITCODE -ne 0) {
    throw "ISCC.exe failed with exit code $LASTEXITCODE"
}

Remove-Item $payloadDir -Recurse -Force -ErrorAction SilentlyContinue

$setupExe = Join-Path $distDir "LuaRepaks-Setup-v$appVersion-x64.exe"
$setupSize = [Math]::Round((Get-Item $setupExe).Length / 1MB, 2)

Write-Host ""
Write-Host "Setup Wizard build complete!" -ForegroundColor Green
Write-Host "  Installer EXE : $setupExe ($setupSize MB)"
