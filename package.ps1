param([string]$BinDir=$PSScriptRoot,[string]$Output=(Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$BinDir=(Resolve-Path -LiteralPath $BinDir).Path
$version=[regex]::Match([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Version.cs')), 'Number = "([0-9.]+)"').Groups[1].Value
if($version -notmatch '^\d+\.\d+\.\d+$'){throw "Invalid version"}
if($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -cne "v$version"){throw 'Tag and build version differ.'}
if(!(Test-Path -LiteralPath $Output)){New-Item -ItemType Directory -Path $Output |Out-Null}
$Output=(Resolve-Path -LiteralPath $Output).Path
$zip=Join-Path $Output 'TFTCoach-Windows-x64.zip'
$manifest=Join-Path $Output 'TFTCoach-update.json'
$notesPath=Join-Path $PSScriptRoot "docs\releases\$version.md"
$notes=if(Test-Path -LiteralPath $notesPath){[IO.File]::ReadAllText($notesPath).Trim()}else{"弈册 $version 已发布。完整变更见 GitHub 发布页。"}
if($notes.Length -gt 8000){throw 'Release notes exceed the in-app limit.'}

# Explicit public assets. Never bundle local caches, settings, training data or vision/.
$bins=@('TFTCoach.exe','TFTBridge.exe')
$docs=@('使用指南.md','界面预览.png','小窗预览.png','实时教学预览.png','海克斯教学预览.png','README.md','LICENSE')
$runtime=@('onnxruntime.dll','LICENSE','ThirdPartyNotices.txt','YOLO-LICENSE.txt','README.md') | ForEach-Object {"detector/$_"}
foreach($file in $bins){
    $asm=[Reflection.AssemblyName]::GetAssemblyName((Join-Path $BinDir $file))
    if($asm.Version.ToString(3) -cne $version -or $asm.Name+'.exe' -cne $file){throw "Unexpected build of $file"}
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression
$stream=[IO.File]::Open($zip,[IO.FileMode]::Create)
try {
    $archive=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create,$true,[Text.Encoding]::UTF8)
    try{
        foreach($item in ($bins+$runtime+$docs)){
            $folder=if($docs -contains $item){$PSScriptRoot}else{$BinDir}
            $path=Join-Path $folder $item
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$path,$item,[IO.Compression.CompressionLevel]::Optimal)
        }
    }finally{$archive.Dispose()}
}finally{$stream.Dispose()}
$meta=[ordered]@{
    version=$version
    size=(Get-Item -LiteralPath $zip).Length
    sha256=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    notes=$notes
}
[IO.File]::WriteAllText($manifest,($meta|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
Write-Host "TFTCoach $version : $($meta.size) bytes SHA256 $($meta.sha256)"
