param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$PublishDir,
    [Parameter(Mandatory)][string]$OutputDir,
    [Parameter(Mandatory)][string]$InnoSetup,
    [string]$Wix = 'wix.exe'
)

$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot
$publishPath = (Resolve-Path $PublishDir).Path
$outputPath = (New-Item -ItemType Directory -Force $OutputDir).FullName
$nugetPackages = $env:NUGET_PACKAGES
if (-not $nugetPackages) {
    $nugetPackages = Join-Path $env:USERPROFILE '.nuget/packages'
}

foreach ($architecture in 'x64', 'arm64') {
    $appPath = Join-Path $publishPath $architecture
    Copy-Item (Join-Path $project 'LICENSE') (Join-Path $appPath 'LICENSE.txt')
    Copy-Item (Join-Path $project 'THIRD-PARTY-NOTICES.md') $appPath

    $noticesPath = (New-Item -ItemType Directory -Force (Join-Path $appPath 'licenses')).FullName
    $deps = Get-Content -Raw (Join-Path $appPath 'ContextMenuStudio.deps.json') | ConvertFrom-Json
    foreach ($library in $deps.libraries.PSObject.Properties) {
        $package, $packageVersion = $library.Name -split '/', 2
        $package = $package -replace '^runtimepack\.', ''
        $packagePath = Join-Path $nugetPackages "$($package.ToLowerInvariant())/$packageVersion"
        if (Test-Path $packagePath) {
            foreach ($notice in Get-ChildItem (Join-Path $packagePath '*') -File -Include 'LICENSE*','THIRD-PARTY-NOTICES*','NOTICE*') {
                Copy-Item $notice.FullName (Join-Path $noticesPath "$package-$($notice.Name)")
            }
        }
    }

    $zipPath = Join-Path $outputPath "ContextMenuStudio-$Version-$architecture-portable.zip"
    Compress-Archive -Path "$appPath/*" -DestinationPath $zipPath -Force
}

$x64Path = Join-Path $publishPath 'x64'
& $InnoSetup /Qp "/O$outputPath" "/DAppVersion=$Version" "/DSourceDir=$x64Path" (Join-Path $project 'installer/installer.iss')
if ($LASTEXITCODE) { throw 'Inno Setup packaging failed.' }

& $Wix extension add -g WixToolset.UI.wixext/5.0.2
if ($LASTEXITCODE) { throw 'Could not install the WiX UI extension.' }

$msi = Join-Path $outputPath "ContextMenuStudio-$Version-x64.msi"
& $Wix build -arch x64 -define "SourceDir=$x64Path" -define "AppVersion=$Version" -o $msi `
    (Join-Path $project 'installer/msi/ContextMenuStudio.wxs') -ext WixToolset.UI.wixext/5.0.2
if ($LASTEXITCODE) { throw 'WiX packaging failed.' }
