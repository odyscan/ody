# Installs ody on Windows: downloads the binary for this
# architecture from the latest GitHub release, checks its SHA-256 and puts it on PATH.
#
# Environment overrides:
#   ODY_VERSION          pin a version (default: latest v* release)
#   ODY_REPO             GitHub <owner>/<repo>  (default: odyscan/ody)
#   ODY_RELEASE_PREFIX   release tag prefix     (default: v)
#   ODY_INSTALL_DIR      install directory      (default: %USERPROFILE%\.ody\bin)
[CmdletBinding()]
param(
    [string] $Version = $env:ODY_VERSION
)

$ErrorActionPreference = 'Stop'
# Windows PowerShell 5.1 draws a progress bar per chunk, which makes the ~80 MB
# download many times slower.
$ProgressPreference = 'SilentlyContinue'

$Repo = if ($env:ODY_REPO) { $env:ODY_REPO } else { 'odyscan/ody' }
$Prefix = if ($env:ODY_RELEASE_PREFIX) { $env:ODY_RELEASE_PREFIX } else { 'v' }
$InstallDir = if ($env:ODY_INSTALL_DIR) { $env:ODY_INSTALL_DIR } else { Join-Path $env:USERPROFILE '.ody\bin' }

switch ($env:PROCESSOR_ARCHITECTURE) {
    'AMD64' { $Arch = 'x64' }
    'ARM64' { $Arch = 'arm64' }
    default { throw "ody installer: unsupported architecture '$($env:PROCESSOR_ARCHITECTURE)'" }
}

if (-not $Version) {
    # Other projects release from this repo too, so "latest" may not carry our
    # prefix. Then take the first prefixed tag from the newest-first listing.
    $latest = Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases/latest"
    if (-not $latest.tag_name -or $latest.tag_name -notlike "$Prefix*") {
        $latest = Invoke-RestMethod -Uri "https://api.github.com/repos/$Repo/releases?per_page=100" |
            Where-Object { $_.tag_name -like "$Prefix*" } |
            Select-Object -First 1
    }
    if (-not $latest) { throw "ody installer: no release tagged '$Prefix*' found in $Repo" }
    $Version = $latest.tag_name.Substring($Prefix.Length)
}

$Tag = "$Prefix$Version"
$Asset = "ody-win-$Arch.zip"
$Base = "https://github.com/$Repo/releases/download/$Tag"

$Tmp = Join-Path ([IO.Path]::GetTempPath()) ("ody-install-" + [IO.Path]::GetRandomFileName())
New-Item -ItemType Directory -Path $Tmp | Out-Null

Write-Host "==> installing ody $Version (win-$Arch)"

try {
    try {
        Invoke-WebRequest -UseBasicParsing -Uri "$Base/$Asset" -OutFile (Join-Path $Tmp $Asset)
        Invoke-WebRequest -UseBasicParsing -Uri "$Base/$Asset.sha256" -OutFile (Join-Path $Tmp "$Asset.sha256")
    } catch {
        throw "ody installer: download failed from $Base ($($_.Exception.Message))"
    }

    $expected = (Get-Content (Join-Path $Tmp "$Asset.sha256") -Raw).Trim().Split()[0]
    $actual = (Get-FileHash (Join-Path $Tmp $Asset) -Algorithm SHA256).Hash.ToLower()
    if ($actual -ne $expected) { throw "ody installer: checksum mismatch: expected $expected, got $actual" }

    Expand-Archive -Path (Join-Path $Tmp $Asset) -DestinationPath $Tmp -Force
    if (-not (Test-Path (Join-Path $Tmp 'ody.exe'))) {
        throw "ody installer: archive did not contain 'ody.exe'"
    }

    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
    Move-Item -Path (Join-Path $Tmp 'ody.exe') -Destination (Join-Path $InstallDir 'ody.exe') -Force
} finally {
    Remove-Item -Path $Tmp -Recurse -Force -ErrorAction SilentlyContinue
}

$userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
if (($userPath -split ';') -notcontains $InstallDir) {
    # A new profile may have no user Path value at all.
    $newPath = if ($userPath) { $userPath.TrimEnd(';') + ';' + $InstallDir } else { $InstallDir }
    [Environment]::SetEnvironmentVariable('Path', $newPath, 'User')
    Write-Host "==> added $InstallDir to the user PATH; open a new terminal to use it"
}

& (Join-Path $InstallDir 'ody.exe') --version
if ($LASTEXITCODE -ne 0) { throw "ody installer: 'ody --version' failed with exit code $LASTEXITCODE" }
Write-Host "==> ody $Version installed to $(Join-Path $InstallDir 'ody.exe')"
