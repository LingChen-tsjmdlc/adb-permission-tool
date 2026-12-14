param(
    [Parameter(Mandatory = $true)]
    [string]$AdbDirectory,
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$adbSource = (Resolve-Path -LiteralPath $AdbDirectory).Path
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $repo 'artifacts\win-x64' }
$publishTarget = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$files = @('adb.exe', 'AdbWinApi.dll', 'AdbWinUsbApi.dll', 'NOTICE.txt')
foreach ($file in $files) {
    if (-not (Test-Path -LiteralPath (Join-Path $adbSource $file) -PathType Leaf)) {
        throw "Missing Android Platform-Tools file: $file"
    }
}

$project = Join-Path $repo 'src\AdbPermissionTool\AdbPermissionTool.csproj'
dotnet publish $project -c Release -r win-x64 --self-contained true -p:DebugType=none -o $publishTarget
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)." }
$adbTarget = (New-Item -ItemType Directory -Path (Join-Path $publishTarget 'adb') -Force).FullName
foreach ($file in $files) {
    Copy-Item -LiteralPath (Join-Path $adbSource $file) -Destination $adbTarget -Force
}
Write-Output $publishTarget
