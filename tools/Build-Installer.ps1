param(
    [Parameter(Mandatory = $true)]
    [string]$AdbDirectory,
    [string]$OutputDirectory,
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $repo 'artifacts' }
$output = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$work = (New-Item -ItemType Directory -Path (Join-Path $output ('.msi-build-' + [guid]::NewGuid()))).FullName
try {
    $payload = Join-Path $work 'payload'
    $publishOptions = @{ AdbDirectory = $AdbDirectory; BundleAdb = $true; OutputDirectory = $payload }
    if ($Version) { $publishOptions.Version = $Version }
    & (Join-Path $PSScriptRoot 'Publish.ps1') @publishOptions | Out-Host
    $app = Get-Item -LiteralPath (Join-Path $payload 'AdbPermissionTool.exe')
    $version = '{0}.{1}.{2}' -f $app.VersionInfo.FileMajorPart, $app.VersionInfo.FileMinorPart, $app.VersionInfo.FileBuildPart
    $installer = Join-Path $PSScriptRoot 'installer\Installer.wixproj'
    $build = Join-Path $work 'build'
    dotnet build $installer -c Release -o $build "-p:InstallerPayload=$payload" "-p:ProductVersion=$version"
    if ($LASTEXITCODE -ne 0) { throw "WiX build failed ($LASTEXITCODE)." }

    $name = "ADB-Permission-Tool-$version-win-x64.msi"
    $msi = Join-Path $output $name
    Copy-Item -LiteralPath (Join-Path $build $name) -Destination $msi -Force
    Write-Output $msi
} finally {
    $resolvedWork = (Resolve-Path -LiteralPath $work).ProviderPath
    if ($resolvedWork -eq $work -and (Split-Path -Parent $resolvedWork) -eq $output) {
        Remove-Item -LiteralPath $resolvedWork -Recurse -Force
    }
}
