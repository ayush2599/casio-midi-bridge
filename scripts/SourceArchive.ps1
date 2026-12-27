[CmdletBinding()]
param([string]$Version = '1.0.0')
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
Add-Type -AssemblyName System.IO.Compression
$destination = Join-Path $repo "artifacts/CasioMidiBridge-$Version-source.zip"
New-Item -ItemType Directory -Force -Path (Split-Path $destination -Parent) | Out-Null
Push-Location $repo
try {
    $files = @(& git ls-files)
    if ($LASTEXITCODE -ne 0 -or $files.Count -eq 0) { throw 'Stage the source files with git add before creating the source archive.' }
    $stream = [System.IO.File]::Open($destination,[System.IO.FileMode]::Create)
    $archive = [System.IO.Compression.ZipArchive]::new($stream,[System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($relative in $files) {
            if ($relative -match '\.(mid|midi|recording|log|exe|dll|zip|nupkg)$') { throw "Unexpected private or binary file in source index: $relative" }
            $path = [IO.Path]::GetFullPath((Join-Path $repo $relative))
            if (-not $path.StartsWith($repo + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) { throw 'Source path escaped repository.' }
            $entry = $archive.CreateEntry($relative.Replace('\','/'),[IO.Compression.CompressionLevel]::Optimal)
            $input = [IO.File]::OpenRead($path); $output = $entry.Open()
            try { $input.CopyTo($output) } finally { $input.Dispose(); $output.Dispose() }
        }
    } finally { $archive.Dispose(); $stream.Dispose() }
    Write-Output $destination
} finally { Pop-Location }
