param(
    [Parameter(Mandatory = $true, Position = 0)][string]$Version,
    [switch]$NoPush,
    [switch]$SkipTests
)
# 一键发布：统一更新版本号 -> 编译 -> 运行测试 -> 提交 -> 打 tag -> 推送。
# 推送 tag 后 GitHub Actions 会自动编译、打包并创建 Release。
$ErrorActionPreference = 'Continue'
Set-Location $PSScriptRoot

if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "版本号格式应为 x.y.z，例如 3.8.0" }

$issPath = Join-Path $PSScriptRoot 'installer\TFTCoach.iss'
$issText = [IO.File]::ReadAllText($issPath, [Text.Encoding]::UTF8)
$m = [regex]::Match($issText, '#define ProductVersion "([0-9]+\.[0-9]+\.[0-9]+)"')
if (-not $m.Success) { throw "未能从 installer\TFTCoach.iss 读取当前版本号" }
$old = $m.Groups[1].Value
if ($Version -eq $old) { throw "当前版本已经是 $Version" }
if ([version]$Version -le [version]$old) { throw "新版本 $Version 必须大于当前版本 $old" }

$dirty = (& git status --porcelain) -join "`n"
if ($dirty.Trim()) { throw "工作区不干净，请先提交或清理：`n$dirty" }
$branch = ((& git branch --show-current) -join '').Trim()
if ($branch -ne 'main') { throw "当前分支是 $branch，请先切回 main" }

# 只更新当前版本标识；training\本局训练与验证.md 是历史测试记录，不改。
$targets = 'UI.cs', 'README.md', '使用指南.md', 'installer\TFTCoach.iss', 'installer\安装说明.txt'
foreach ($f in $targets) {
    $path = Join-Path $PSScriptRoot $f
    $text = [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8)
    if ($text.IndexOf($old) -lt 0) { throw "$f 中没有找到版本号 $old" }
    $text = $text.Replace($old, $Version)
    [IO.File]::WriteAllText($path, $text, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "版本号已更新: $f"
}

Write-Host "构建中..."
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'build.ps1')
if ($LASTEXITCODE -ne 0) { throw "构建失败" }

if (-not $SkipTests) {
    Write-Host "运行单元测试..."
    $fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $refs = @(
        '/r:System.Runtime.dll',
        '/r:System.Runtime.WindowsRuntime.dll',
        '/r:System.Runtime.InteropServices.WindowsRuntime.dll',
        '/r:System.Drawing.dll',
        '/r:System.IO.Compression.dll',
        '/r:System.Xaml.dll',
        "/r:$fx\WPF\PresentationCore.dll",
        "/r:$fx\WPF\PresentationFramework.dll",
        "/r:$fx\WPF\WindowsBase.dll"
    )
    $testDir = Join-Path $PSScriptRoot 'work\ci-test'
    if (Test-Path $testDir) { Remove-Item $testDir -Recurse -Force }
    New-Item -ItemType Directory -Path $testDir -Force | Out-Null
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /codepage:65001 "/out:$testDir\Tests.exe" /r:System.Web.Extensions.dll @refs /resource:seed.json,seed Data.cs Formations.cs Bridge.cs Tests.cs
    if ($LASTEXITCODE -ne 0) { throw "测试编译失败" }
    Push-Location $testDir
    & .\Tests.exe
    $testCode = $LASTEXITCODE
    Pop-Location
    if ($testCode -ne 0) { throw "单元测试失败" }
}

& git add -A
& git commit -m "release: v$Version"
if ($LASTEXITCODE -ne 0) { throw "提交失败" }
& git tag "v$Version"
if ($LASTEXITCODE -ne 0) { throw "打 tag 失败" }

if ($NoPush) {
    Write-Host "已提交并打 tag v$Version（-NoPush 未推送）。"
    exit 0
}

& git push origin main
if ($LASTEXITCODE -ne 0) { throw "push main 失败（确认飞鸟代理 7890 已连通）" }
& git push origin "v$Version"
if ($LASTEXITCODE -ne 0) { throw "push tag 失败" }

Write-Host "已推送 main 与 tag v$Version。GitHub Actions 会自动构建并创建 Release："
Write-Host "https://github.com/250733537-ship-it/TFTcoach/actions"
Write-Host "完成后 Release 页面：https://github.com/250733537-ship-it/TFTcoach/releases"
