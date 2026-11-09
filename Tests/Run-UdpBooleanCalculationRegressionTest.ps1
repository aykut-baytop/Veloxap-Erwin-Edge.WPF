param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$workspace = Split-Path $PSScriptRoot -Parent
if (-not $SkipBuild) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $visualStudio = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
    if (-not $visualStudio) { throw 'Visual Studio MSBuild is required.' }
    $project = Join-Path $workspace 'Veloxap.AddIn.Erwin\Veloxap.AddIn.Erwin.csproj'
    & (Join-Path $visualStudio 'MSBuild\Current\Bin\MSBuild.exe') $project /t:Build "/p:Configuration=$Configuration" /p:Platform=x64 /p:RegisterForComInterop=false /nologo /verbosity:quiet /clp:ErrorsOnly
    if ($LASTEXITCODE -ne 0) { throw 'Add-in build failed.' }
}

$outputDirectory = Join-Path $workspace 'Veloxap.AddIn.Erwin\obj\UdpBooleanCalculationTest'
New-Item -ItemType Directory -Force -Path $outputDirectory | Out-Null
$testExecutable = Join-Path $outputDirectory 'UdpBooleanCalculationRegressionTest.exe'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
& (Join-Path $framework 'csc.exe') /nologo /target:exe /platform:x64 "/out:$testExecutable" (Join-Path $PSScriptRoot 'UdpBooleanCalculationRegressionTest.cs')
if ($LASTEXITCODE -ne 0) { throw 'UDP boolean calculation test build failed.' }
$addin = Join-Path $workspace "Veloxap.AddIn.Erwin\bin\x64\$Configuration\Veloxap.AddIn.Erwin.dll"
& $testExecutable $addin
if ($LASTEXITCODE -ne 0) { throw 'UDP boolean calculation regression test failed.' }
