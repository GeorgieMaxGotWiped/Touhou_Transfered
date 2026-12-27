param(
    [string]$OutputDirectory,
    [switch]$SkipArchive
)

$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$godot = $env:TOUHOU_GODOT
if (-not $godot) {
    $godot = (Get-Content -LiteralPath (Join-Path $project 'godot_path.txt') -TotalCount 1).Trim()
}
$console = $godot -replace '(?<!_console)\.exe$', '_console.exe'
if (Test-Path -LiteralPath $console) { $godot = $console }
if (-not (Test-Path -LiteralPath $godot -PathType Leaf)) {
    throw "Godot .NET executable not found. Set TOUHOU_GODOT or godot_path.txt."
}
if (-not (Test-Path -LiteralPath (Join-Path $project 'assets/data/items.json') -PathType Leaf)) {
    throw 'The required item data is missing from assets/data/items.json.'
}

if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('dist/TouhouSkyStreet-win-x64-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
}
$package = [System.IO.Path]::GetFullPath($OutputDirectory)
$archive = $package + '.zip'
if ((Test-Path -LiteralPath $package) -or (-not $SkipArchive -and (Test-Path -LiteralPath $archive))) {
    throw "Output already exists: $package"
}
New-Item -Path $package -ItemType Directory -Force | Out-Null

$exe = Join-Path $package 'TouhouSkyStreet.exe'
$log = $package + '.export.log'
& $godot --headless --path $project --export-release 'Windows Desktop' $exe *> $log
$exportExit = $LASTEXITCODE
$errors = Select-String -LiteralPath $log -Pattern '^ERROR:|^SCRIPT ERROR:| error [A-Z]+[0-9]+:' | Select-Object -First 12
if ($exportExit -ne 0 -or $errors) {
    $errors | Write-Output
    throw "Windows export failed. See $log."
}
foreach ($required in @(
    'TouhouSkyStreet.exe', 'TouhouSkyStreet.pck',
    'data_TouhouTransfered_windows_x86_64/TouhouTransfered.dll',
    'data_TouhouTransfered_windows_x86_64/coreclr.dll'
)) {
    if (-not (Test-Path -LiteralPath (Join-Path $package $required) -PathType Leaf)) {
        throw "Export incomplete: $required"
    }
}

# The game opens original audio and image files directly at runtime.
Copy-Item -LiteralPath (Join-Path $project 'assets') -Destination $package -Recurse
Copy-Item -LiteralPath (Join-Path $project 'docs/14-Windows发行说明.md') -Destination (Join-Path $package 'README.md')
$notices = Join-Path $package 'licenses'
New-Item -Path $notices -ItemType Directory | Out-Null
& $godot --headless --path $project --script 'res://tools/package_notices.gd' -- (Join-Path $notices 'Godot.txt')
if ($LASTEXITCODE -ne 0) { throw 'Unable to export Godot license notices.' }

$runtimeConfig = Join-Path $package 'data_TouhouTransfered_windows_x86_64/TouhouTransfered.runtimeconfig.json'
$runtimeVersion = (Get-Content -LiteralPath $runtimeConfig -Raw | ConvertFrom-Json).runtimeOptions.includedFrameworks |
    Where-Object name -eq 'Microsoft.NETCore.App' | Select-Object -ExpandProperty version -First 1
$packages = $env:NUGET_PACKAGES
if (-not $packages) { $packages = Join-Path $env:USERPROFILE '.nuget/packages' }
$runtimePackage = Join-Path $packages "microsoft.netcore.app.runtime.win-x64/$runtimeVersion"
Copy-Item -LiteralPath (Join-Path $runtimePackage 'LICENSE.TXT') -Destination (Join-Path $notices 'DotNet-LICENSE.txt')
Copy-Item -LiteralPath (Join-Path $runtimePackage 'THIRD-PARTY-NOTICES.TXT') -Destination (Join-Path $notices 'DotNet-THIRD-PARTY-NOTICES.txt')

# Check the actual published assembly, including its metadata string heap.
$dll = Join-Path $package 'data_TouhouTransfered_windows_x86_64/TouhouTransfered.dll'
foreach ($artifact in @($dll, (Join-Path $package 'TouhouSkyStreet.pck'))) {
    $metadata = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($artifact))
    foreach ($type in @('SelfTest', 'ParityRunner', 'StageBulletAudit', 'Core.Tests')) {
        if ($metadata.Contains($type)) { throw "Debug test code $type found in $artifact." }
    }
}
Write-Output "Release assembly check passed: $dll"

# Run the packaged main scene from its own directory before creating any archive.
# Keep the logs beside the export, never inside the ZIP.
$smokeLog = $package + '.smoke.log'
$smoke = Start-Process -FilePath $exe -WorkingDirectory $package -WindowStyle Hidden -PassThru `
    -ArgumentList @('--headless', '--quit-after', '8', '--log-file', ('"' + $smokeLog + '"'))
try {
    if (-not $smoke.WaitForExit(60000)) {
        $smoke.Kill()
        $smoke.WaitForExit(5000) | Out-Null
        throw "Release smoke test timed out after 60s. See $smokeLog."
    }
    if ($smoke.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $smokeLog -PathType Leaf)) {
        throw "Release smoke test failed (exit $($smoke.ExitCode)). See $smokeLog."
    }
    $lines = Get-Content -LiteralPath $smokeLog -Encoding UTF8
    $failures = $lines | Select-String -Pattern '^(SCRIPT )?ERROR:|^WARNING: \[(Audio|Assets|Atlas|Config|Font)\]|Unhandled exception|FATAL:'
    if ($failures -or -not ($lines -match '^\[Boot\] Godot ')) {
        $failures | Select-Object -First 12 | Write-Output
        throw "Release smoke test failed or the main scene did not boot. See $smokeLog."
    }
    Write-Output "Release smoke test passed (headless, 8 frames, exit 0): $smokeLog"
} finally {
    $smoke.Dispose()
}

if (-not $SkipArchive) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $package, $archive, [System.IO.Compression.CompressionLevel]::Optimal, $true
    )
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath ($archive + '.sha256') -Value "$hash  $([System.IO.Path]::GetFileName($archive))" -Encoding ascii
    Write-Output "Archive: $archive"
}
Write-Output "Windows release: $package"
