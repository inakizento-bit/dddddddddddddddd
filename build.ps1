# Compila, prueba y publica LoL Optimizer. Requiere .NET 8 SDK (https://dotnet.microsoft.com/download/dotnet/8.0)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

dotnet restore
dotnet test tests/LolOptimizer.Tests -c Release
if ($LASTEXITCODE -ne 0) { Write-Error "Las pruebas fallaron. No se publica."; exit 1 }

# Ejecutable único, autocontenido (no requiere instalar .NET)
dotnet publish src/LolOptimizer.App -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
Write-Host "Listo: dist\LolOptimizer.exe"
