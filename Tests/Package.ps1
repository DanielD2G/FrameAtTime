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
    'FrameAtTime.exe', 'FrameAtTime.dll', 'FrameAtTime.runtimeconfig.json',
    'FrameAtTime.deps.json', 'FrameAtTime.Probe.exe', 'FrameAtTime.Output.exe',
    'RTX/FrameAtTime.RTX.exe', 'PresentMon-2.3.0-x64.exe'
)) {
    $files[$name] = Join-Path $out $name
}
foreach ($name in @('LICENSE','README.md','README.es.md','docs/PresentMon-LICENSE.txt')) {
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
} finally {
    if ((Resolve-Path -LiteralPath $temp).Path.StartsWith("$release\", [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
}
