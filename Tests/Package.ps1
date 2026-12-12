# Package an existing release build. Set Version in the environment before build.cmd.
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'out'
$release = Join-Path $out 'release'
$zipName = 'FrameAtTime-win-x64.zip'
$zipPath = Join-Path $release $zipName
$actual = (Get-Item -LiteralPath "$out\FrameAtTime.dll").VersionInfo.ProductVersion.Split('+')[0]
if ($actual -cne $Version) { throw "Expected version $Version, built $actual" }

# Allow only the app, its helpers and documentation. Never ship the SDK, tests,
# third-party RTX runtime DLLs, raw user traces or local build intermediates.
$files = [ordered]@{}
foreach ($name in @(
    'FrameAtTime.exe', 'FrameAtTime.dll', 'FrameAtTime.Advice.dll', 'Velopack.dll', 'FrameAtTime.runtimeconfig.json',
    'FrameAtTime.deps.json', 'FrameAtTime.Probe.exe', 'FrameAtTime.Output.exe',
    'RTX/FrameAtTime.RTX.exe', 'PresentMon-2.3.0-x64.exe'
)) {
    $files[$name] = Join-Path $out $name
}
foreach ($name in @('LICENSE','README.md','README.es.md','docs/PresentMon-LICENSE.txt','docs/Velopack-LICENSE.txt')) {
    $files[$name] = Join-Path $root $name
}
$files['Get-Streamline.ps1'] = Join-Path $PSScriptRoot 'Get-Streamline.ps1'
foreach ($item in Get-ChildItem -LiteralPath "$root\docs" -File) {
    if ($item.Extension -in '.png','.svg','.csv','.md') { $files["docs/$($item.Name)"] = $item.FullName }
}
foreach ($file in $files.Values) {
    if ((Get-Item -LiteralPath $file).Length -eq 0) { throw "Empty distribution file $file" }
}

New-Item -Path $release -ItemType Directory -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$temp = Join-Path $release ("package-" + [guid]::NewGuid())
New-Item -Path $temp -ItemType Directory | Out-Null
try {
    $archive = [IO.Compression.ZipFile]::Open("$temp\$zipName", 'Create')
    try {
        foreach ($entry in $files.GetEnumerator()) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$entry.Value,$entry.Key) | Out-Null
        }
    } finally { $archive.Dispose() }

    [IO.Compression.ZipFile]::ExtractToDirectory("$temp\$zipName","$temp\check")
    foreach ($entry in $files.GetEnumerator()) {
        $copy = Join-Path "$temp\check" $entry.Key
        if ((Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $entry.Value).Hash) {
            throw "ZIP verification failed for $($entry.Key)"
        }
    }
    $hash = (Get-FileHash -LiteralPath "$temp\$zipName" -Algorithm SHA256).Hash.ToLowerInvariant()
    Copy-Item -LiteralPath "$temp\$zipName" -Destination $zipPath -Force
    [IO.File]::WriteAllText("$zipPath.sha256", "$hash  $zipName`n", [Text.Encoding]::ASCII)
    Write-Output "Verified $($files.Count) files for $Version, SHA-256 $hash"

    # Use the verified portable payload for Setup and the full update package.
    # A fresh output folder keeps old versions out of the update manifest.
    $vpk = Join-Path $out 'tools\vpk.exe'
    & $vpk pack --packId FrameAtTimeDesktop --packTitle 'Frame At Time' --packAuthors 'Frame At Time contributors' `
        --packVersion $Version --packDir "$temp\check" --outputDir "$temp\installer" --mainExe FrameAtTime.exe `
        --runtime win-x64 --framework net8-x64-desktop --icon "$root\App\FrameAtTime.ico" --delta None
    if ($LASTEXITCODE) { throw 'Velopack packaging failed' }
    $feed = "$temp\installer\releases.win.json"
    $manifest = Get-Content -LiteralPath $feed -Raw | ConvertFrom-Json
    $package = "FrameAtTimeDesktop-$Version-full.nupkg"
    if ($manifest.Assets.Count -ne 1 -or $manifest.Assets[0].FileName -cne $package -or
        $manifest.Assets[0].SHA256 -ne (Get-FileHash -LiteralPath "$temp\installer\$package").Hash) {
        throw 'Unexpected Velopack release manifest'
    }
    & "$out\tests\Tests.exe" update "$temp\installer" $Version
    if ($LASTEXITCODE) { throw 'Update feed verification failed' }
    $setup = 'FrameAtTime-Setup.exe'
    Copy-Item -LiteralPath "$temp\installer\FrameAtTimeDesktop-win-Setup.exe" -Destination "$release\$setup" -Force
    Copy-Item -LiteralPath $feed,"$temp\installer\$package" -Destination $release -Force
    $setupHash = (Get-FileHash -LiteralPath "$release\$setup").Hash.ToLowerInvariant()
    [IO.File]::WriteAllText("$release\$setup.sha256", "$setupHash  $setup`n", [Text.Encoding]::ASCII)
    Write-Output "Built $setup for $Version, SHA-256 $setupHash"
} finally {
    if ((Resolve-Path -LiteralPath $temp).Path.StartsWith("$release\", [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
}
