# Builds a standalone self-contained single-file portable LuaRepaks.exe (win-x64)
# Usage: .\build-portable.ps1
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Join-Path $root "src\LuaRepaks\LuaRepaks.csproj"
$publishDir = Join-Path $root "dist\portable"
$singleExeDest = Join-Path $root "dist\LuaRepaks.exe"
$zipDest = Join-Path $root "dist\LuaRepaks-win-x64-Portable.zip"

Write-Host "Cleaning previous portable build..." -ForegroundColor Cyan
Remove-Item $publishDir -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item $singleExeDest, $zipDest -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path (Join-Path $root "dist") | Out-Null

Write-Host "Publishing self-contained single-file win-x64 release..." -ForegroundColor Cyan
dotnet publish $proj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:IncludeAllContentForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

Copy-Item (Join-Path $publishDir "LuaRepaks.exe") $singleExeDest -Force
Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipDest -Force
Remove-Item $publishDir -Recurse -Force -ErrorAction SilentlyContinue

$exeSize = [Math]::Round((Get-Item $singleExeDest).Length / 1MB, 1)
$zipSize = [Math]::Round((Get-Item $zipDest).Length / 1MB, 1)

Write-Host ""
Write-Host "Portable build complete!" -ForegroundColor Green
Write-Host "  Standalone EXE : $singleExeDest ($exeSize MB)"
Write-Host "  Full Bundle ZIP: $zipDest ($zipSize MB, includes all 29 language packs)"
