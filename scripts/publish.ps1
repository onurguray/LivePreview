# Builds the distributable folder: dist/LivePreview (requires the .NET 10 Desktop Runtime)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..'
if (-not (Test-Path "$root\src\LivePreview\lib\libmpv-2.dll")) { & "$PSScriptRoot\get-libmpv.ps1" }
dotnet publish "$root\src\LivePreview" -c Release -o "$root\dist\LivePreview" --nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
