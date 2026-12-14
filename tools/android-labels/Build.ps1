param(
    [Parameter(Mandatory = $true)]
    [string]$AndroidJar,
    [Parameter(Mandatory = $true)]
    [string]$R8Jar,
    [string]$JavaHome = $env:JAVA_HOME
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$build = (New-Item -ItemType Directory -Path (Join-Path $repo 'artifacts\labels') -Force).FullName
$android = (Resolve-Path -LiteralPath $AndroidJar).Path
$r8 = (Resolve-Path -LiteralPath $R8Jar).Path
$javac = if ($JavaHome) { Join-Path $JavaHome 'bin\javac.exe' } else { 'javac' }
$java = if ($JavaHome) { Join-Path $JavaHome 'bin\java.exe' } else { 'java' }

& $javac --release 8 -Xlint:-options -cp $android -d $build (Join-Path $PSScriptRoot 'AppLabels.java')
if ($LASTEXITCODE -ne 0) { throw "javac failed ($LASTEXITCODE)." }
& $java -cp $r8 com.android.tools.r8.D8 --min-api 23 --lib $android --output $build (Join-Path $build 'AppLabels.class')
if ($LASTEXITCODE -ne 0) { throw "D8 failed ($LASTEXITCODE)." }
Copy-Item -LiteralPath (Join-Path $build 'classes.dex') -Destination (Join-Path $repo 'src\AdbPermissionTool\app-labels.dex') -Force
