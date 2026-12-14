param(
    [string]$AdbDirectory,
    [string]$OutputDirectory,
    [switch]$Standalone,
    [switch]$BundleAdb,
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $releaseName = if ($Standalone) { 'win-x64-standalone' } else { 'win-x64' }
    $OutputDirectory = Join-Path $repo (Join-Path 'artifacts' $releaseName)
}

$files = @('adb.exe', 'AdbWinApi.dll', 'AdbWinUsbApi.dll', 'NOTICE.txt')
$includeAdb = $Standalone -or $BundleAdb
if ($includeAdb -and -not $AdbDirectory) { throw 'Bundling ADB requires -AdbDirectory.' }
if ($AdbDirectory) {
    $adbSource = (Resolve-Path -LiteralPath $AdbDirectory).ProviderPath
    $requiredFiles = if ($includeAdb) { $files } else { @('adb.exe') }
    foreach ($file in $requiredFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $adbSource $file) -PathType Leaf)) {
            throw "Missing Android Platform-Tools file: $file"
        }
    }
}

$publishTarget = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (Test-Path -LiteralPath $publishTarget -PathType Leaf) { throw "Output path is a file: $publishTarget" }
$parent = Split-Path -Parent $publishTarget
$leaf = Split-Path -Leaf $publishTarget
if (-not $leaf) { throw "Select a release folder under $parent." }
$stage = (New-Item -ItemType Directory -Path (Join-Path $parent "$leaf-stage-$([guid]::NewGuid())") -Force).FullName
$project = Join-Path $repo 'src\AdbPermissionTool\AdbPermissionTool.csproj'
$selfContained = $Standalone.IsPresent.ToString().ToLowerInvariant()
$versionProperty = @()
if ($Version) { $versionProperty = @("-p:Version=$Version") }
dotnet publish $project -c Release -r win-x64 --self-contained $selfContained "-p:WindowsAppSDKSelfContained=$selfContained" -p:DebugType=none -o $stage @versionProperty
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE). Staging folder: $stage" }

if ($includeAdb) {
    $adbTarget = (New-Item -ItemType Directory -Path (Join-Path $stage 'adb')).FullName
    foreach ($file in $files) {
        Copy-Item -LiteralPath (Join-Path $adbSource $file) -Destination $adbTarget
    }
} else {
    $previousConfig = Join-Path $publishTarget 'adb-path.txt'
    if ($AdbDirectory) {
        Set-Content -LiteralPath (Join-Path $stage 'adb-path.txt') -Value (Join-Path $adbSource 'adb.exe') -Encoding UTF8
    } elseif (Test-Path -LiteralPath $previousConfig -PathType Leaf) {
        Copy-Item -LiteralPath $previousConfig -Destination $stage
    }
}

$backup = $null
if (Test-Path -LiteralPath $publishTarget -PathType Container) {
    $backupName = "$leaf-backup-$((Get-Date).ToString('yyyyMMdd-HHmmssfff'))"
    Rename-Item -LiteralPath $publishTarget -NewName $backupName
    $backup = Join-Path $parent $backupName
}
try {
    Rename-Item -LiteralPath $stage -NewName $leaf
} catch {
    if ($backup) { Rename-Item -LiteralPath $backup -NewName $leaf }
    throw
}
if ($backup) { Write-Host "Previous release: $backup" }
Write-Output $publishTarget
