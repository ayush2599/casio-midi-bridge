[CmdletBinding()]
param([switch]$WithInstallerCompiler)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent

function Get-VerifiedFile([string]$Uri, [string]$Destination, [string]$Sha256) {
    if (-not (Test-Path -LiteralPath $Destination)) {
        $temporary = $Destination + '.download'
        Invoke-WebRequest -Uri $Uri -OutFile $temporary
        if ((Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash -ne $Sha256) {
            throw "Download checksum mismatch for $Uri. The package was not used."
        }
        Move-Item -LiteralPath $temporary -Destination $Destination -Force
    }
    if ((Get-FileHash -LiteralPath $Destination -Algorithm SHA256).Hash -ne $Sha256) {
        throw "Cached package checksum mismatch: $Destination"
    }
}

$packages = Join-Path $repo '.packages'
New-Item -ItemType Directory -Force -Path $packages | Out-Null
Get-VerifiedFile `
    -Uri 'https://github.com/microsoft/MIDI/releases/download/inbox-preview-15/Windows.Devices.Midi2.0.99.107-preview.15.nupkg' `
    -Destination (Join-Path $packages 'Windows.Devices.Midi2.0.99.107-preview.15.nupkg') `
    -Sha256 '267A321F3D07AB4C6702684C674CF001F4198A91CC73D5D061DD03F160FF5C3F'

if ($WithInstallerCompiler) {
    $tools = Join-Path $repo '.tools'
    New-Item -ItemType Directory -Force -Path $tools | Out-Null
    $setup = Join-Path $tools 'innosetup-6.4.3.exe'
    Get-VerifiedFile `
        -Uri 'https://github.com/jrsoftware/issrc/releases/download/is-6_4_3/innosetup-6.4.3.exe' `
        -Destination $setup `
        -Sha256 'F3C42116542C4CC57263C5BA6C4FEABFC49FE771F2F98A79D2F7628B8762723B'
    if ((Get-AuthenticodeSignature -LiteralPath $setup).Status -ne 'Valid') { throw 'Inno Setup package signature verification failed.' }
    $compiler = Join-Path $tools 'inno'
    if (-not (Test-Path -LiteralPath (Join-Path $compiler 'ISCC.exe'))) {
        $process = Start-Process -FilePath $setup -ArgumentList @('/PORTABLE=1','/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/CURRENTUSER','/NOICONS',('/DIR="' + $compiler + '"')) -WindowStyle Hidden -Wait -PassThru
        if ($process.ExitCode -ne 0) { throw "Portable Inno Setup extraction failed: $($process.ExitCode)" }
    }
    Write-Output (Join-Path $compiler 'ISCC.exe')
}
Write-Output 'Verified Windows MIDI SDK dependency is ready.'
