# Builds Setup\out\ErgoWattControl-Setup.exe: publishes the app and ErgoBridgeSetup self-contained (with their own .NET
# runtime in the app folder) and builds the WiX bundle.
#
#   powershell -ExecutionPolicy Bypass -File Setup\build-setup.ps1 [-Version 1.0.0]
param([string]$Version = "1.0.0")
$ErrorActionPreference = "Stop"
$setup = $PSScriptRoot
$root = Split-Path $setup -Parent

# 1. The app, self-contained (win-x64): the .NET runtime lives in the app folder. A machine-wide runtime would be replaced
#    by Windows/Microsoft Update while the app runs, and assemblies loaded only later (export: ZIP, XML) would be gone.
$app = Join-Path $setup "out\app"
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
dotnet publish (Join-Path $root "ErgoWattControl.csproj") -c Release -r win-x64 --self-contained true -o $app -p:Version=$Version
if ($LASTEXITCODE -ne 0) { throw "dotnet publish fehlgeschlagen" }
# ErgoBridgeSetup (settings tool for the ErgoBridge) into the same folder: same SDK, so the same runtime files
dotnet publish (Join-Path $root "ErgoBridgeSetup\ErgoBridgeSetup.csproj") -c Release -r win-x64 --self-contained true -o $app -p:Version=$Version
if ($LASTEXITCODE -ne 0) { throw "dotnet publish ErgoBridgeSetup fehlgeschlagen" }

# 2. MSI + bundle
dotnet build (Join-Path $setup "Bundle\ErgoWattControl.Bundle.wixproj") -c Release -p:Version=$Version -p:AppDir=$app -o (Join-Path $setup "out")
if ($LASTEXITCODE -ne 0) { throw "WiX-Build fehlgeschlagen" }
Get-Item (Join-Path $setup "out\ErgoWattControl-Setup.exe") | Select-Object Name, Length
