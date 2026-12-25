# Windows x64. Run after building TFTCoach.exe at the project root.
# If -ISCC is omitted, download the pinned compiler to a private temp folder.
param([string] $ISCC, [switch] $CheckOnly)
$ErrorActionPreference = 'Stop'
$project = (Get-Item -LiteralPath $PSScriptRoot).Parent.FullName
$spec = Join-Path $PSScriptRoot 'TFTCoach.iss'
$destination = Join-Path $project 'dist'
$version = [regex]::Match([IO.File]::ReadAllText($spec), '#define ProductVersion "(\d+\.\d+\.\d+)"').Groups[1].Value
if (-not $version) { throw 'Missing package version.' }
$filename = Join-Path $destination "TFTCoach-$version-Windows-x64-Setup.exe"
function Assert-InstallerHash([string]$Path, [string]$Hash) {
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ne $Hash) {
        throw "Unexpected checksum for $Path"
    }
}
$vision = Join-Path $project 'vision'
$checks = 0
foreach ($line in [IO.File]::ReadAllLines((Join-Path $vision 'SHA256.txt'))) {
    if ($line -notmatch '^([a-zA-Z0-9]{64})\s+((?:bin\\)?[\w.-]+)$') { throw 'Unexpected model manifest.' }
    Assert-InstallerHash (Join-Path $vision $Matches[2]) $Matches[1]
    $checks++
}
if ($checks -ne 17) { throw 'Incomplete model manifest.' }
Assert-InstallerHash (Join-Path $project 'detector\onnxruntime.dll') '7788F3F38E9A339003F7D7E1BF47F928287CF409BB5273273149E1282FBF503F'
foreach ($file in [regex]::Matches([IO.File]::ReadAllText($spec), '(?m)^Source: "([^"]+)"')) {
    $path = Join-Path $PSScriptRoot $file.Groups[1].Value
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing $path" }
}
if ($CheckOnly) { Write-Output "Installer inputs verified for $version."; return }
$compilerTemp = $null
try {
    if (-not $ISCC) {
        $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
        $leaf = 'TFTCoach-build-' + [guid]::NewGuid().ToString('N')
        $compilerTemp = (New-Item -ItemType Directory -Path (Join-Path $tempRoot $leaf)).FullName
        $tools = Join-Path $compilerTemp 'compiler'
        $package = Join-Path $compilerTemp 'tools.nupkg'
        Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/6.7.3/tools.innosetup.6.7.3.nupkg' -OutFile $package
        Assert-InstallerHash $package 'F780898E402FF80612CC8D9FCB8C6E02932BD1CB4C900FFDAA31F9341CFB49F4'
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($package, $tools)
        $ISCC = Join-Path $tools 'tools\ISCC.exe'
    }
    & $ISCC $spec
    if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
    $hash = (Get-FileHash -LiteralPath $filename -Algorithm SHA256).Hash
    [IO.File]::WriteAllText("$filename.sha256", $hash + '  ' + [IO.Path]::GetFileName($filename) + [Environment]::NewLine, [Text.Encoding]::ASCII)
    Get-Item -LiteralPath $filename
} finally {
    if ($compilerTemp -and (Test-Path -LiteralPath $compilerTemp)) {
        $dir = Get-Item -LiteralPath $compilerTemp
        $expected = [IO.Path]::GetFullPath((Join-Path $tempRoot $leaf))
        if ($dir.FullName -eq $expected -and $dir.Name -match '^TFTCoach-build-[a-f0-9]{32}$' -and
            !($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) -and
            !(Get-ChildItem -LiteralPath $dir.FullName -Recurse -Force -Attributes ReparsePoint)) {
            Remove-Item -LiteralPath $dir.FullName -Recurse -Force
        }
    }
}
