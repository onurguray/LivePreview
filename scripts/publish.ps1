# Dağıtılabilir klasörü üretir: dist/LivePreview (.NET 10 Desktop Runtime gerektirir)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..'
if (-not (Test-Path "$root\src\LivePreview\lib\libmpv-2.dll")) { & "$PSScriptRoot\get-libmpv.ps1" }
dotnet publish "$root\src\LivePreview" -c Release -o "$root\dist\LivePreview" --nologo
if ($LASTEXITCODE -ne 0) { throw 'Derleme başarısız.' }
