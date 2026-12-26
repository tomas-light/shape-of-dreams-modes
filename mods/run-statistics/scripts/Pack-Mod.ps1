param(
    [string] $GameDir = $env:SOD_GAME_DIR,
    [switch] $SkipTestRoom
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    $GameDir = "${env:ProgramFiles(x86)}\Steam\steamapps\common\Shape of Dreams"
}
$modRoot = Split-Path -Parent $PSScriptRoot
$repoRoot = Split-Path -Parent (Split-Path -Parent $modRoot)
$artifacts = Join-Path $repoRoot 'artifacts'

function Pack-Mod([string] $ProjectName, [string] $PackageName, [string] $AboutPath) {
    $source = Join-Path $modRoot "src\$ProjectName"
    $project = Join-Path $source "$ProjectName.csproj"
    $assembly = Join-Path $source "bin\Release\netstandard2.1\$ProjectName.dll"
    $metadata = Join-Path $modRoot $AboutPath

    dotnet build $project --configuration Release "-p:GameDir=$GameDir"
    if ($LASTEXITCODE -ne 0) { throw "$ProjectName build failed." }

    $mod = Join-Path $artifacts $PackageName
    $about = Join-Path $mod 'about'
    $library = Join-Path $mod 'lib'
    New-Item -ItemType Directory -Force -Path $about, $library | Out-Null
    Copy-Item -LiteralPath (Join-Path $metadata 'metadata.json') -Destination $about
    if ($ProjectName -eq 'RunStatistics') {
        Copy-Item -LiteralPath (Join-Path $metadata 'publishedfileid.txt') -Destination $about
    }
    $version = (Get-Content -LiteralPath (Join-Path $about 'metadata.json') -Raw | ConvertFrom-Json).modVer
    & (Join-Path $repoRoot 'mods/scripts/Write-ModDescription.ps1') -SourceAbout $metadata -PackageAbout $about -Version $version
    foreach ($file in @('preview.png', 'icon.png')) {
        $image = Join-Path $metadata $file
        if (Test-Path -LiteralPath $image -PathType Leaf) {
            Copy-Item -LiteralPath $image -Destination $about
        }
    }
    Copy-Item -LiteralPath $assembly -Destination $library

    $zip = Join-Path $artifacts "$PackageName-$version.zip"
    Compress-Archive -LiteralPath $mod -DestinationPath $zip -Force
    Write-Output $zip
}

Pack-Mod 'RunStatistics' 'RunStatistics' 'mod\about'
if (-not $SkipTestRoom) {
    Pack-Mod 'RunStatistics.QaRoom' 'RunStatisticsTestRoom' 'mod\qa-room\about'
}
