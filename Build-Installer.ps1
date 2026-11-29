param(
    [Parameter(Mandatory = $true)]
    [string]$WordList,
    [string]$FrequencyList,
    [string]$Repository = 'isL-dev-lj/cijian',
    [string]$SigningThumbprint,
    [string]$TimestampUrl,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist')
)

$ErrorActionPreference = 'Stop'
$sdkBin = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
$sdk = Get-ChildItem -LiteralPath $sdkBin -Directory |
    Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
    Sort-Object { [version]$_.Name } -Descending |
    ForEach-Object { Join-Path $_.FullName 'x86' } |
    Where-Object { Test-Path (Join-Path $_ 'MsiDb.exe') } |
    Select-Object -First 1
if (!$sdk) { throw 'Install the Windows SDK MSI tools (MsiDb.exe).' }

$outputPath = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$stageRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$stage = (New-Item -ItemType Directory -Path (Join-Path $stageRoot ('CijianInstaller-' + [guid]::NewGuid().ToString('N')))).FullName
$msiDb = Join-Path $sdk 'MsiDb.exe'

function Write-InstallerTable($Name, $Columns, $Types, $Keys, [string[]]$Rows) {
    $header = @($Columns, $Types, "$Name|$Keys")
    ($header + $Rows).Replace('|', "`t") |
        Set-Content -LiteralPath (Join-Path $stage "$Name.idt") -Encoding Ascii
}

try {
    $buildArgs = @{ Repository = $Repository; WordList = $WordList; OutputDirectory = $stage }
    if ($FrequencyList) { $buildArgs.FrequencyList = $FrequencyList }
    if ($SigningThumbprint) { $buildArgs.SigningThumbprint = $SigningThumbprint }
    if ($TimestampUrl) { $buildArgs.TimestampUrl = $TimestampUrl }
    $zip = & (Join-Path $PSScriptRoot 'Build-Release.ps1') @buildArgs
    Expand-Archive -LiteralPath $zip.FullName -DestinationPath $stage
    $exe = Get-Item -LiteralPath (Join-Path $stage 'Cijian.exe')
    $fileVersion = [Reflection.AssemblyName]::GetAssemblyName($exe.FullName).Version
    $version = $fileVersion.ToString(3)

    $upgradeCode = '{801624FC-FF74-4DDC-9E8D-7C4FB1A58C36}'
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        # Rebuilding the same version must keep its ProductCode.
        $hash = $sha.ComputeHash([Text.Encoding]::ASCII.GetBytes("$upgradeCode/$version"))
        $productCode = ([guid]::new([byte[]]$hash[0..15])).ToString('B').ToUpperInvariant()
    } finally { $sha.Dispose() }

    Write-InstallerTable Property 'Property|Value' 's72|l0' 'Property' @(
        "ProductCode|$productCode"
        'ProductName|Cijian'
        "ProductVersion|$version"
        'ProductLanguage|1033'
        'Manufacturer|Cijian'
        "UpgradeCode|$upgradeCode"
        'SecureCustomProperties|CIJIANOLDER;CIJIANNEWER'
        'LIMITUI|1'
        'ARPNOMODIFY|1'
        'ARPPRODUCTICON|Cijian.exe'
        "ARPURLINFOABOUT|https://github.com/$Repository"
    )
    Write-InstallerTable Directory 'Directory|Directory_Parent|DefaultDir' 's72|S72|l255' 'Directory' @(
        'TARGETDIR||SourceDir'
        'LocalAppDataFolder|TARGETDIR|.'
        'INSTALLFOLDER|LocalAppDataFolder|Cijian'
        'ProgramMenuFolder|TARGETDIR|.'
    )
    Write-InstallerTable Component 'Component|ComponentId|Directory_|Attributes|Condition|KeyPath' 's72|S38|s72|i2|S255|S72' 'Component' @(
        'App|{4A5BB7D2-E5DB-4F22-9B0B-39E6F8A76951}|INSTALLFOLDER|4||AppRegistry'
        'StartMenu|{CC9D708A-83B4-4568-8E85-BE79BE983885}|ProgramMenuFolder|4||ShortcutRegistry'
    )
    Write-InstallerTable Registry 'Registry|Root|Key|Name|Value|Component_' 's72|i2|l255|L255|L0|s72' 'Registry' @(
        'AppRegistry|1|Software\Cijian\Installer|Path|[INSTALLFOLDER]|App'
        'ShortcutRegistry|1|Software\Cijian\Installer|StartMenu|#1|StartMenu'
    )
    Write-InstallerTable Feature 'Feature|Feature_Parent|Title|Description|Display|Level|Directory_|Attributes' 's38|S38|L64|L255|I2|i2|S72|i2' 'Feature' @(
        'Main||Cijian||1|1|INSTALLFOLDER|0'
    )
    Write-InstallerTable FeatureComponents 'Feature_|Component_' 's38|s72' 'Feature_|Component_' @(
        'Main|App'
        'Main|StartMenu'
    )
    Write-InstallerTable File 'File|Component_|FileName|FileSize|Version|Language|Attributes|Sequence' 's72|s72|l255|i4|S72|S20|I2|i4' 'File' @(
        "Cijian.exe|App|Cijian.exe|$($exe.Length)|$fileVersion||512|1"
    )
    Write-InstallerTable Media 'DiskId|LastSequence|DiskPrompt|Cabinet|VolumeLabel|Source' 'i2|i4|L64|S255|S32|S72' 'DiskId' @(
        '1|1||#Cijian.cab||'
    )
    Write-InstallerTable Icon 'Name|Data' 's72|v0' 'Name' @('Cijian.exe|Cijian.exe')
    New-Item -ItemType Directory -Path (Join-Path $stage 'Icon') | Out-Null
    Copy-Item -LiteralPath $exe.FullName -Destination (Join-Path $stage 'Icon\Cijian.exe')
    Write-InstallerTable Shortcut 'Shortcut|Directory_|Name|Component_|Target|Arguments|Description|Hotkey|Icon_|IconIndex|ShowCmd|WkDir|DisplayResourceDLL|DisplayResourceId|DescriptionResourceDLL|DescriptionResourceId' 's72|s72|l128|s72|s72|S255|L255|I2|S72|I2|I2|S72|S255|I2|S255|I2' 'Shortcut' @(
        'OpenCijian|ProgramMenuFolder|Cijian|StartMenu|[#Cijian.exe]||Open Cijian||Cijian.exe|0|1|INSTALLFOLDER||||'
    )
    Write-InstallerTable Upgrade 'UpgradeCode|VersionMin|VersionMax|Language|Attributes|Remove|ActionProperty' 's38|S20|S20|S255|i4|S255|s72' 'UpgradeCode|VersionMin|VersionMax|Language|Attributes' @(
        "$upgradeCode||$version||0||CIJIANOLDER"
        "$upgradeCode|$version|||2||CIJIANNEWER"
    )
    Write-InstallerTable LaunchCondition 'Condition|Description' 's255|l255' 'Condition' @(
        'Installed OR NOT CIJIANNEWER|A newer version of Cijian is already installed.'
    )
    Write-InstallerTable InstallExecuteSequence 'Action|Condition|Sequence' 's72|S255|I2' 'Action' @(
        'FindRelatedProducts||25'
        'LaunchConditions||100'
        'ValidateProductID||700'
        'CostInitialize||800'
        'FileCost||900'
        'CostFinalize||1000'
        'InstallValidate||1400'
        'InstallInitialize||1500'
        'RemoveExistingProducts||1550'
        'ProcessComponents||1600'
        'UnpublishFeatures||1800'
        'RemoveRegistryValues||2600'
        'RemoveShortcuts||3200'
        'RemoveFiles||3500'
        'RemoveFolders||3600'
        'InstallFiles||4000'
        'CreateShortcuts||4500'
        'WriteRegistryValues||5000'
        'RegisterUser||6000'
        'RegisterProduct||6100'
        'PublishFeatures||6300'
        'PublishProduct||6400'
        'InstallFinalize||6600'
    )

    $cab = Join-Path $stage 'Cijian.cab'
    & makecab.exe /D CompressionType=MSZIP $exe.FullName $cab | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Cabinet creation failed.' }
    $msi = Join-Path $stage "Cijian-$version-Setup.msi"
    $tables = Get-ChildItem -LiteralPath $stage -Filter '*.idt' | Select-Object -ExpandProperty Name
    $database = Start-Process -FilePath $msiDb -ArgumentList (@('-d', ('"' + $msi + '"'), '-c', '-f', ('"' + $stage + '"'), '-i') + $tables) -Wait -PassThru -WindowStyle Hidden
    if ($database.ExitCode -ne 0) { throw "MSI table import failed ($($database.ExitCode))." }
    $stream = Start-Process -FilePath $msiDb -ArgumentList @('-d', ('"' + $msi + '"'), '-a', ('"' + $cab + '"')) -Wait -PassThru -WindowStyle Hidden
    if ($stream.ExitCode -ne 0) { throw "MSI cabinet import failed ($($stream.ExitCode))." }
    $packageCode = [guid]::NewGuid().ToString('B').ToUpperInvariant()
    if (!('CijianMsiSummary' -as [type])) {
        Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class CijianMsiSummary {
    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    public static extern uint MsiGetSummaryInformation(uint database, string path, uint updates, out uint summary);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    public static extern uint MsiSummaryInfoSetProperty(uint summary, uint property, uint type, int number, IntPtr time, string value);
    [DllImport("msi.dll")]
    public static extern uint MsiSummaryInfoPersist(uint summary);
    [DllImport("msi.dll")]
    public static extern uint MsiCloseHandle(uint handle);
}
'@
    }
    [uint32]$summary = 0
    $status = [CijianMsiSummary]::MsiGetSummaryInformation(0, $msi, 20, [ref]$summary)
    if ($status -ne 0) { throw "Cannot open MSI summary information ($status)." }
    try {
        $properties = @{
            1 = 1252; 2 = 'Installation Database'; 3 = 'Cijian'; 4 = 'Cijian'
            7 = 'Intel;1033'; 9 = $packageCode; 14 = 400; 15 = 10; 18 = 'Windows Installer'; 19 = 2
        }
        foreach ($id in $properties.Keys) {
            $value = $properties[$id]
            if ($value -is [string]) {
                $status = [CijianMsiSummary]::MsiSummaryInfoSetProperty($summary, $id, 30, 0, [IntPtr]::Zero, $value)
            } else {
                $type = if ($id -eq 1) { 2 } else { 3 }
                $status = [CijianMsiSummary]::MsiSummaryInfoSetProperty($summary, $id, $type, $value, [IntPtr]::Zero, $null)
            }
            if ($status -ne 0) { throw "Cannot write MSI summary property $id ($status)." }
        }
        $status = [CijianMsiSummary]::MsiSummaryInfoPersist($summary)
        if ($status -ne 0) { throw "Cannot save MSI summary information ($status)." }
    } finally { [void][CijianMsiSummary]::MsiCloseHandle($summary) }
    if ($SigningThumbprint) {
        & (Join-Path $PSScriptRoot 'Sign-ReleaseFile.ps1') -Path $msi -Thumbprint $SigningThumbprint -TimestampUrl $TimestampUrl
        Copy-Item -LiteralPath $zip.FullName -Destination $outputPath -Force -PassThru
    }
    Copy-Item -LiteralPath $msi -Destination $outputPath -Force -PassThru
} finally {
    $resolvedStage = Get-Item -LiteralPath $stage
    if ($resolvedStage.Parent.FullName.TrimEnd('\') -eq $stageRoot.TrimEnd('\') -and
        $resolvedStage.Name -match '^CijianInstaller-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $resolvedStage.FullName -Recurse -Force
    }
}
