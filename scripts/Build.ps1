[CmdletBinding()]
param(
    [switch]$Installer,
    [switch]$FetchInstallerCompiler,
    [string]$IsccPath,
    [string]$Version = '1.0.0',
    [switch]$SkipTests
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$artifacts = Join-Path $repo 'artifacts'
$portable = Join-Path $artifacts 'portable'
Push-Location $repo
try {
    if ($Version -notmatch '^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?$') { throw 'Version must be a semantic version.' }
    & (Join-Path $PSScriptRoot 'Bootstrap.ps1') -WithInstallerCompiler:$FetchInstallerCompiler
    if (-not $SkipTests) {
        & dotnet run --project 'tests/CasioMidiBridge.Tests' -c Release
        if ($LASTEXITCODE -ne 0) { throw 'Core tests failed.' }
    }
    New-Item -ItemType Directory -Force -Path $portable | Out-Null
    & dotnet publish 'src/CasioBridge/CasioBridge.csproj' -c Release --self-contained true -p:Version=$Version -o $portable --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Application publish failed.' }
    Copy-Item -LiteralPath (Join-Path $repo 'README.md'),(Join-Path $repo 'LICENSE'),(Join-Path $repo 'NOTICE.md') -Destination $portable -Force
    Copy-Item -LiteralPath (Join-Path $repo 'docs') -Destination $portable -Recurse -Force

    $licenseDirectory = Join-Path $portable 'third-party-licenses'
    New-Item -ItemType Directory -Force -Path $licenseDirectory | Out-Null
    Copy-Item -Path (Join-Path $repo 'third-party-licenses/*') -Destination $licenseDirectory -Force
    $cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages' }
    foreach ($package in @('microsoft.windows.sdk.net.ref/10.0.26100.57','microsoft.windows.cswinrt/2.2.0')) {
        $directory = Join-Path $cache $package
        if (Test-Path -LiteralPath $directory) {
            Get-ChildItem -LiteralPath $directory -File | Where-Object { $_.Name -match 'license|thirdparty|notice' } | ForEach-Object {
                Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $licenseDirectory (($package -replace '/','-') + '-' + $_.Name)) -Force
            }
        }
    }
    # Runtime packs carry the .NET redistribution notices.
    Get-ChildItem -LiteralPath $cache -Directory -Filter 'microsoft.*.runtime.win-x64' | ForEach-Object {
        Get-ChildItem -LiteralPath $_.FullName -Recurse -File | Where-Object { $_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES|ThirdPartyNotices)' } | ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $licenseDirectory ($_.Directory.Parent.Name + '-' + $_.Name)) -Force
        }
    }

    $portableZip = Join-Path $artifacts "CasioMidiBridge-$Version-win-x64.zip"
    Compress-Archive -Path (Join-Path $portable '*') -DestinationPath $portableZip -CompressionLevel Optimal -Force
    if ($Installer) {
        if (-not $IsccPath) {
            $candidates = @((Join-Path $repo '.tools/inno/ISCC.exe'),(Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'))
            $IsccPath = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        }
        if (-not $IsccPath -or -not (Test-Path -LiteralPath $IsccPath)) { throw 'Set -IsccPath or use -FetchInstallerCompiler to obtain the verified portable compiler.' }
        & $IsccPath '/Qp' ('/DAppVersion=' + $Version) ('/DSourceDir=' + $portable) ('/DOutputDir=' + $artifacts) (Join-Path $repo 'installer/CasioMidiBridge.iss')
        if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
    }
    Get-ChildItem -LiteralPath $artifacts -File | Where-Object { $_.Extension -in @('.exe','.zip') } | Sort-Object Name | ForEach-Object {
        ((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()) + '  ' + $_.Name
    } | Set-Content -LiteralPath (Join-Path $artifacts 'SHA256SUMS.txt') -Encoding ascii
    Write-Output "Build complete: $artifacts"
}
finally { Pop-Location }
