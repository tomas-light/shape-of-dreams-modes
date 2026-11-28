param(
    [string] $SourceAbout,
    [string] $PackageAbout,
    [string] $Version
)

$description = [System.IO.File]::ReadAllText((Join-Path $SourceAbout 'description.txt'))
$header = "[b]v$Version[/b]"
$newline = [System.Environment]::NewLine
[System.IO.File]::WriteAllText((Join-Path $PackageAbout 'description.txt'), $header + $newline + $newline + $description)
