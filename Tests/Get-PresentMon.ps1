$ErrorActionPreference = 'Stop'
$out = Join-Path (Split-Path -Parent $PSScriptRoot) 'out'
New-Item -Path $out -ItemType Directory -Force | Out-Null
$name = 'PresentMon-2.3.0-x64.exe'
$path = Join-Path $out $name
$tmp = Join-Path $out ("{0}.exe" -f (New-Guid))
try {
    Invoke-WebRequest "https://github.com/GameTechDev/PresentMon/releases/download/v2.3.0/$name" -OutFile $tmp
    $signature = Get-AuthenticodeSignature $tmp
    if ((Get-FileHash $tmp).Hash -ne '690533CF5C2591EF571A3037AA4C205C8E75860EF3F56927BF3A98ACF7198485' -or
        $signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'CN=Intel Corporation') {
        throw 'PresentMon failed integrity or signature validation.'
    }
    Move-Item -LiteralPath $tmp -Destination $path -Force
} finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp }
}
