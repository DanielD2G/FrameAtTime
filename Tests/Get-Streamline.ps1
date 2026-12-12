param([string]$Destination=(Join-Path (Split-Path $PSScriptRoot -Parent) 'out'))
$ErrorActionPreference='Stop'
$version='2.14.16'
if ((Test-Path -LiteralPath "$PSScriptRoot\sq.version") -and !$PSBoundParameters.ContainsKey('Destination')) {
    # Velopack replaces the entire current directory on each update.
    $Destination = Join-Path $env:LOCALAPPDATA "FrameAtTime\Streamline\$version"
}
$hash='32041e51db0cab709a271b72a352281b690c2abbd669a827809401a5dd23956b'
$dir=Join-Path $Destination 'streamline'
$bin=Join-Path $Destination 'RTX'
$zip=Join-Path $dir 'sdk.zip'
New-Item -ItemType Directory -Force -Path $dir,$bin | Out-Null
if (!(Test-Path -LiteralPath $zip) -or (Get-FileHash -LiteralPath $zip).Hash -ne $hash) {
    $ProgressPreference='SilentlyContinue'
    Invoke-WebRequest -UseBasicParsing -Uri "https://github.com/NVIDIA-RTX/Streamline/releases/download/v$version/streamline-sdk-v$version.zip" -OutFile $zip
}
if ((Get-FileHash -LiteralPath $zip).Hash -ne $hash) { throw 'Streamline archive SHA-256 mismatch' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $zip).Path)
try {
    $files=@('sl.interposer.dll','sl.common.dll','sl.pcl.dll','sl.reflex.dll','sl.dlss.dll','sl.dlss_g.dll',
             'nvngx_dlss.dll','nvngx_dlssg.dll','reflex.license.txt','nvngx_dlss.license.txt')
    foreach($entry in $archive.Entries) {
        $key=$entry.FullName.Replace('\','/')
        if ($key -match '^include/[\w.-]+\.h$|^lib/x64/sl\.interposer\.lib$') {
            $file=Join-Path $dir $key
            New-Item -ItemType Directory -Force -Path (Split-Path $file -Parent) | Out-Null
        } elseif ($key -in 'license.txt','3rd-party-licenses.md' -or
            ($key -eq "bin/x64/$($entry.Name)" -and $entry.Name -in $files)) {
            $file=Join-Path $bin $entry.Name
        } else { continue }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$file,$true)
    }
    foreach($item in $files) {
        $file=Join-Path $bin $item
        if(!(Test-Path -LiteralPath $file)) {throw "Missing $item"}
        if ($item.EndsWith('.dll')) {
            $signature=Get-AuthenticodeSignature -LiteralPath $file
            if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'NVIDIA Corporation') {
                throw "Invalid NVIDIA signature for $item"
            }
        }
    }
} finally { $archive.Dispose() }
Write-Output "Verified NVIDIA Streamline $version in $bin"
