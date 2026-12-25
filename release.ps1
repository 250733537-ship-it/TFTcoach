param(
    [Parameter(Mandatory = $true, Position = 0)][string]$Version,
    [switch]$NoPush,
    [switch]$SkipTests
)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
if($Version -notmatch '^(0|[1-9][0-9]{0,3})(\.(0|[1-9][0-9]{0,3})){2}$'){throw '请输入 x.y.z 格式的版本号'}
$issText=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'installer\TFTCoach.iss'))
$old=[regex]::Match($issText,'#define ProductVersion "(\d+\.\d+\.\d+)"').Groups[1].Value
if(!$old -or [version]$Version -le [version]$old){throw "新版本须高于 $old"}
$dirty=(& git status --porcelain) -join [Environment]::NewLine
if($LASTEXITCODE -or $dirty){throw "请先提交或清理工作区内的改动 $dirty"}
$branch=(& git branch --show-current) -join ''
if($LASTEXITCODE -or $branch -cne 'main'){throw '请先切换到 main'}
if((& git tag --list "v$Version")){throw "标签 v$Version 已存在"}

# Only replace the first (current) version. Leave historical upgrade notes alone.
$targets='Version.cs','README.md','使用指南.md','installer\TFTCoach.iss','installer\安装说明.txt'
$pattern=[regex]::new([regex]::Escape($old))
$original=@{}
foreach($f in $targets){
    $path=Join-Path $PSScriptRoot $f
    $original[$path]=[IO.File]::ReadAllBytes($path)
    $text=[IO.File]::ReadAllText($path)
    if(!$pattern.IsMatch($text)){throw "$f 中没有找到 $old"}
}
try{
    foreach($path in $original.Keys){
        $bytes=$original[$path]
        $bom=$bytes[0] -eq 239 -and $bytes[1] -eq 187 -and $bytes[2] -eq 191
        $text=$pattern.Replace([IO.File]::ReadAllText($path),$Version,1)
        [IO.File]::WriteAllText($path,$text,[Text.UTF8Encoding]::new($bom))
    }
    # A live MCP server may have the root TFTBridge.exe open. Always build a clean copy.
    $bin=Join-Path $PSScriptRoot 'work\release-bin'
    & "$PSScriptRoot\build.ps1" -OutDir $bin
    & "$PSScriptRoot\package.ps1" -BinDir $bin
    if(!$SkipTests){& "$PSScriptRoot\test-release.ps1"}
}catch{
    foreach($path in $original.Keys){[IO.File]::WriteAllBytes($path,$original[$path])}
    throw
}
& git add -- @targets
if($LASTEXITCODE){throw '暂存失败'}
& git commit -m "release: v$Version" -- @targets
if($LASTEXITCODE){throw '提交失败'}
& git tag "v$Version"
if($LASTEXITCODE){throw '打标签失败'}
if($NoPush){Write-Host "已在本地提交并创建 v$Version，尚未推送。";exit 0}
& git push --atomic origin main "refs/tags/v$Version"
if($LASTEXITCODE){throw "推送失败。本地标签已保留，请检查网络与登录后重试 git push --atomic origin main refs/tags/v$Version"}
Write-Host "已提交发布任务 https://github.com/250733537-ship-it/TFTcoach/actions"
