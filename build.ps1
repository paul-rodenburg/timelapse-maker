<#
.SYNOPSIS
Builds Timelapse Maker into the files for a GitHub release.
.DESCRIPTION
The version and its release notes come from the first heading in versions.md. The results are placed in releases\<version>:
  TimelapseMaker-<version>-Setup-x64.exe                  installs the app
  TimelapseMaker-<version>-Portable-x64.zip               runs without installing
  TimelapseMakerApp-<version>-full.nupkg                  the update for installed apps
  releases.win.json                                       tells installed apps about the update
  TimelapseMaker-<version>-notes.md                       the text for the release
.EXAMPLE
.\build.ps1
#>
param(
    [ValidatePattern('^\d+\.\d+(\.\d+)?$')]
    [string]$Version
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$artifacts = Join-Path $root 'artifacts'
$publish = Join-Path $artifacts 'TimelapseMaker'
$releases = Join-Path $root 'releases'
$stage = Join-Path $artifacts ('vpk-' + [Guid]::NewGuid().ToString('N'))
$tools = Join-Path $artifacts 'vpk-tools'
$vpk = Join-Path $tools 'vpk.exe'
# Never change these two: installed apps look for updates with this name and channel. The name also differs from the
# folder with the user's projects (TimelapseMaker), because uninstalling deletes the folder with this name.
$packId = 'TimelapseMakerApp'
$channel = 'win'

# Each level-two version heading starts a new GitHub release. Velopack uses three numbers.
function Get-PackageVersion([string]$number) {
    if ($number.Split('.').Length -eq 2) { return "$number.0" }
    return $number
}
$history = Get-Content -LiteralPath (Join-Path $root 'versions.md') -Raw -Encoding UTF8
$headings = [regex]::Matches($history, '(?m)^##[ \t]+(\d+\.\d+(?:\.\d+)?)[ \t]*\r?$')
if (!$headings.Count) { throw 'Add a version heading such as ## 1.0 to versions.md.' }
if (!$Version) { $Version = $headings[0].Groups[1].Value }
$Version = Get-PackageVersion $Version
$release = Join-Path $releases $Version
$entries = @{}
for ($i = 0; $i -lt $headings.Count; $i++) {
    $key = Get-PackageVersion $headings[$i].Groups[1].Value
    if ($entries.ContainsKey($key)) { throw "Duplicate release notes for $key in versions.md." }
    $start = $headings[$i].Index + $headings[$i].Length
    $end = if ($i + 1 -lt $headings.Count) { $headings[$i + 1].Index } else { $history.Length }
    $entries[$key] = $history.Substring($start, $end - $start).Trim()
}
if (!$entries[$Version]) { throw "Missing release notes for $Version in versions.md." }

# Never write or delete through a link that leads somewhere else.
function Assert-RegularDirectory {
    foreach ($directory in $artifacts, $publish, $releases, $release) {
        if (Test-Path -LiteralPath $directory) {
            $item = Get-Item -LiteralPath $directory -Force
            if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "Expected a regular directory at $directory"
            }
        }
    }
}
Assert-RegularDirectory

Push-Location -LiteralPath $root
try {
    if (!(Test-Path -LiteralPath $vpk)) {
        dotnet tool install vpk --version 1.2.161 --tool-path $tools
        if ($LASTEXITCODE -ne 0) { throw 'Velopack installation failed.' }
    }

    if (Test-Path -LiteralPath $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $publish, $releases, $stage | Out-Null
    $notesName = "TimelapseMaker-$Version-notes.md"
    $notes = Join-Path $stage $notesName
    [IO.File]::WriteAllText($notes, $entries[$Version], [Text.UTF8Encoding]::new($false))

    dotnet publish src/TimelapseMaker/TimelapseMaker.csproj -c Release -r win-x64 -p:Platform=x64 "-p:Version=$Version" --self-contained true -o $publish
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    foreach ($file in 'TimelapseMaker.exe', 'TimelapseMaker.pri', 'Microsoft.Graphics.Canvas.dll', 'libSkiaSharp.dll', 'OpenCvSharpExtern.dll',
        'raw_r.dll', 'Magick.Native-Q8-x64.dll', 'coreclr.dll', 'Microsoft.WindowsAppRuntime.dll', 'Markdig.dll', 'Velopack.dll', 'versions.md', 'Assets\AppIcon.ico') {
        if (!(Test-Path -LiteralPath (Join-Path $publish $file) -PathType Leaf)) { throw "Missing $file" }
    }

    # LibRaw needs Microsoft's Visual C++ runtime, which not every computer has. Bundle the copies that Visual Studio
    # provides for this, so that people do not have to install anything else.
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $runtime = if (Test-Path -LiteralPath $vswhere) {
        & $vswhere -products * -property installationPath |
            ForEach-Object { Get-ChildItem -Path (Join-Path $_ 'VC\Redist\MSVC\14.*\x64') -Directory -ErrorAction SilentlyContinue } |
            Where-Object { (Test-Path (Join-Path $_.FullName '*.CRT\msvcp140.dll')) -and (Test-Path (Join-Path $_.FullName '*.OpenMP\vcomp140.dll')) } |
            Sort-Object { [version]$_.Parent.Name } | Select-Object -Last 1
    }
    if (!$runtime) { throw 'Install the C++ build tools of Visual Studio, which contain the Visual C++ runtime to bundle.' }
    Copy-Item -Path (Join-Path $runtime.FullName '*.CRT\*.dll'), (Join-Path $runtime.FullName '*.OpenMP\vcomp140.dll') -Destination $publish

    # Stop when any file still needs a part of that runtime that is not there.
    foreach ($file in Get-ChildItem -LiteralPath $publish -Recurse -File | Where-Object Extension -in '.dll', '.exe') {
        $text = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($file.FullName))
        foreach ($match in [regex]::Matches($text, '(?i)(?<![\w.-])(msvcp|vcruntime|vcomp|concrt|vccorlib|mfc)\d+(_\w+)?\.dll(?=\0)')) {
            if (!(Test-Path -LiteralPath (Join-Path $publish $match.Value))) { throw "$($file.Name) needs $($match.Value), which is missing." }
        }
    }

    # The compiled screens are inside the .pri file; without them the app cannot start.
    $resources = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes((Join-Path $publish 'TimelapseMaker.pri')))
    foreach ($page in 'MainWindow.xbf', 'ProjectPage.xbf', 'DesignerPage.xbf') {
        if (!$resources.Contains($page)) { throw "Missing $page in TimelapseMaker.pri" }
    }

    & $vpk pack --runtime win-x64 --channel $channel --packId $packId --packTitle 'Timelapse Maker' --packAuthors 'Timelapse Maker' --packVersion $Version --packDir $publish --mainExe TimelapseMaker.exe --icon src/TimelapseMaker/Assets/AppIcon.ico --releaseNotes $notes --outputDir $stage
    if ($LASTEXITCODE -ne 0) { throw 'Velopack packaging failed.' }

    $package = "$packId-$Version-full.nupkg"
    $assets = [ordered]@{
        "$packId-$channel-Setup.exe"    = "TimelapseMaker-$Version-Setup-x64.exe"
        "$packId-$channel-Portable.zip" = "TimelapseMaker-$Version-Portable-x64.zip"
        $package                        = $package
        "releases.$channel.json"        = "releases.$channel.json"
        $notesName                      = $notesName
    }
    foreach ($asset in $assets.Keys) {
        if ((Get-Item -LiteralPath (Join-Path $stage $asset)).Length -eq 0) { throw "Empty package: $asset" }
    }
    $entry = (Get-Content -Raw -LiteralPath (Join-Path $stage "releases.$channel.json") | ConvertFrom-Json).Assets |
        Where-Object { $_.FileName -eq $package -and $_.Version -eq $Version }
    if (!$entry -or $entry.SHA256 -ne (Get-FileHash -LiteralPath (Join-Path $stage $package)).Hash) {
        throw 'The update feed does not match the package.'
    }
    if (!$entry.NotesMarkdown -or $entry.NotesMarkdown.Trim().Replace("`r", '') -cne $entries[$Version].Replace("`r", '')) {
        throw 'The update feed does not contain the release notes.'
    }

    # Everything is complete, so an earlier build of the same version can go.
    Assert-RegularDirectory
    if (Test-Path -LiteralPath $release) { Remove-Item -LiteralPath $release -Recurse -Force }
    New-Item -ItemType Directory -Path $release | Out-Null
    foreach ($asset in $assets.Keys) {
        $destination = Join-Path $release $assets[$asset]
        Move-Item -LiteralPath (Join-Path $stage $asset) -Destination $destination
        Write-Output "Release file: $destination"
    }
    Write-Output "App without installer: $(Join-Path $publish 'TimelapseMaker.exe')"
}
finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    Pop-Location
}
