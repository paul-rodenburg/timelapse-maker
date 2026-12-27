<#
.SYNOPSIS
Builds Timelapse Maker into a setup program and a portable version.
.DESCRIPTION
The results are placed in artifacts\release\<version>:
  PaulRodenburg.TimelapseMaker-win-Setup.exe      installs the app
  PaulRodenburg.TimelapseMaker-win-Portable.zip   runs without installing
.EXAMPLE
.\build.ps1 -Version 1.2.0
#>
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[A-Za-z0-9.-]+)?$')]
    [string]$Version = '1.1.0'
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $root = Join-Path $PSScriptRoot 'artifacts'
    $releaseRoot = Join-Path $root 'release'
    $release = Join-Path $releaseRoot $Version
    $stage = Join-Path $root ("publish-" + $Version + "-" + [Guid]::NewGuid().ToString('N'))
    $tools = Join-Path $root 'vpk-tools'
    $vpk = Join-Path $tools 'vpk.exe'
    # Different from the folder with the user's projects (TimelapseMaker), because uninstalling deletes this one.
    $packId = 'PaulRodenburg.TimelapseMaker'

    # Never write or delete through a link that leads somewhere else.
    foreach ($directory in $root, $releaseRoot, $release) {
        if (Test-Path -LiteralPath $directory) {
            $item = Get-Item -LiteralPath $directory -Force
            if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "Expected a regular directory at $directory"
            }
        }
    }

    if (!(Test-Path -LiteralPath $vpk)) {
        dotnet tool install vpk --version 1.2.161 --tool-path $tools
        if ($LASTEXITCODE -ne 0) { throw 'Velopack installation failed.' }
    }

    dotnet publish src/TimelapseMaker/TimelapseMaker.csproj -c Release -r win-x64 -p:Platform=x64 "-p:Version=$Version" --self-contained true -o $stage
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    foreach ($file in 'TimelapseMaker.exe', 'TimelapseMaker.pri', 'Microsoft.Graphics.Canvas.dll', 'libSkiaSharp.dll', 'Assets\AppIcon.ico') {
        if (!(Test-Path -LiteralPath (Join-Path $stage $file))) { throw "Missing $file" }
    }

    # The compiled screens are inside the .pri file; without them the app cannot start.
    $resources = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes((Join-Path $stage 'TimelapseMaker.pri')))
    foreach ($page in 'MainWindow.xbf', 'ProjectPage.xbf', 'DesignerPage.xbf') {
        if (!$resources.Contains($page)) { throw "Missing $page in TimelapseMaker.pri" }
    }

    # The new version has been built, so an earlier build of the same version can go.
    if (Test-Path -LiteralPath $release) { Remove-Item -LiteralPath $release -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $release | Out-Null
    & $vpk pack --runtime win-x64 --packId $packId --packTitle 'Timelapse Maker' --packAuthors 'Paul Rodenburg' --packVersion $Version --packDir $stage --mainExe TimelapseMaker.exe --icon src/TimelapseMaker/Assets/AppIcon.ico --outputDir $release
    if ($LASTEXITCODE -ne 0) { throw 'Velopack packaging failed.' }
    $setup = Join-Path $release "$packId-win-Setup.exe"
    $portable = Join-Path $release "$packId-win-Portable.zip"
    foreach ($package in $setup, $portable) {
        if (!(Test-Path -LiteralPath $package -PathType Leaf)) { throw "Missing $package" }
    }
    Write-Output "Setup: $setup"
    Write-Output "Portable: $portable"
    Write-Output "App without installer: $(Join-Path $stage 'TimelapseMaker.exe')"
}
finally {
    Pop-Location
}
