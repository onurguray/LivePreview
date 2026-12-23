# Downloads libmpv-2.dll, verifies its SHA-256 hash and puts it in src/LivePreview/lib.
# If the pinned build is gone from the source, falls back to the latest one and checks the hash reported by GitHub.
param(
    [string]$Url = 'https://github.com/zhongfly/mpv-winbuild/releases/download/2026-12-23-af4a2cd749/mpv-dev-lgpl-x86_64-20261223-git-af4a2cd749.7z',
    [string]$Sha256 = '832335f33d41f659cd246e0497b931c7ce3c315dd6cb76718ba999bedf9c7774'
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue' # the progress bar makes downloads very slow in Windows PowerShell
$lib = Join-Path $PSScriptRoot '..\src\LivePreview\lib'
$temp = Join-Path ([IO.Path]::GetTempPath()) ('livepreview-' + [guid]::NewGuid())
New-Item -ItemType Directory $temp, $lib -Force | Out-Null
try {
    $archive = Join-Path $temp 'mpv.7z'
    Write-Host "Downloading: $Url"
    try { Invoke-WebRequest $Url -OutFile $archive -UseBasicParsing }
    catch {
        if ($_.Exception.Response.StatusCode -ne 404) { throw }
        $release = Invoke-RestMethod "https://api.github.com/repos/zhongfly/mpv-winbuild/releases/latest"
        $asset = $release.assets | Where-Object name -match "^mpv-dev-lgpl-x86_64-\d{8}-.*\.7z$" | Select-Object -First 1
        if (-not $asset.digest) { throw "Could not find a current libmpv build." }
        Write-Warning "The pinned build is gone; using the latest one, which is untested: $($asset.name)"
        $Sha256 = $asset.digest -replace "^sha256:"
        Invoke-WebRequest $asset.browser_download_url -OutFile $archive -UseBasicParsing
    }
    $actual = (Get-FileHash $archive -Algorithm SHA256).Hash
    if ($actual -ne $Sha256) { throw "SHA-256 mismatch. Expected: $Sha256, got: $actual" }
    & "$env:SystemRoot\System32\tar.exe" -xf $archive -C $temp libmpv-2.dll
    if ($LASTEXITCODE -ne 0) { throw 'Could not extract the archive.' }
    Copy-Item (Join-Path $temp 'libmpv-2.dll') $lib -Force
    Write-Host 'Done: src\LivePreview\lib\libmpv-2.dll'
}
finally { Remove-Item $temp -Recurse -Force }
