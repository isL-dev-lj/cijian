param(
    [Parameter(Mandatory = $true)]
    [string]$Path,
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9a-fA-F]{40}$')]
    [string]$Thumbprint,
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^https://')]
    [string]$TimestampUrl
)

$ErrorActionPreference = 'Stop'
$certificate = Get-Item -LiteralPath "Cert:\CurrentUser\My\$Thumbprint" -ErrorAction SilentlyContinue
if (!$certificate -or !$certificate.HasPrivateKey -or
    $certificate.EnhancedKeyUsageList.ObjectId -notcontains '1.3.6.1.5.5.7.3.3') {
    throw 'Install the selected code-signing certificate with its private key in CurrentUser\My.'
}
$now = Get-Date
if ($now -lt $certificate.NotBefore -or $now -ge $certificate.NotAfter) {
    throw 'The selected code-signing certificate is outside its validity period.'
}

$tool = Get-Command signtool.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if ($tool) {
    $signtool = $tool.Source
} else {
    $sdkBin = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $signtool = Get-ChildItem -LiteralPath $sdkBin -Directory |
        Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
        Sort-Object { [version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName 'x86\signtool.exe' } |
        Where-Object { Test-Path -LiteralPath $_ } |
        Select-Object -First 1
}
if (!$signtool) { throw 'Install the Windows SDK signing tools (SignTool.exe).' }

$file = (Resolve-Path -LiteralPath $Path).Path
& $signtool sign /sha1 $Thumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $file | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Authenticode signing failed: $file" }
& $signtool verify /pa /all /tw $file | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Authenticode verification failed: $file" }
$signature = Get-AuthenticodeSignature -LiteralPath $file
if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate -or
    $signature.SignerCertificate.Thumbprint -ne $Thumbprint) {
    throw "Expected a valid, timestamped signature from the requested certificate: $file"
}
