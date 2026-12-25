param([string]$PackageDir=(Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@('/r:System.Runtime.dll','/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll',
    '/r:System.Drawing.dll','/r:System.IO.Compression.dll','/r:System.Xaml.dll',"/r:$fx\WPF\PresentationCore.dll",
    "/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\WindowsBase.dll",'/r:System.Web.Extensions.dll')
$testDir=Join-Path $PSScriptRoot ('work\release-tests-'+[guid]::NewGuid().ToString('N'))
$packages=(Resolve-Path -LiteralPath $PackageDir).Path
New-Item -ItemType Directory -Path $testDir | Out-Null
try{
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /codepage:65001 "/out:$testDir\Tests.exe" @refs /resource:seed.json,seed Version.cs Data.cs Formations.cs Bridge.cs Tests.cs
    if($LASTEXITCODE){throw 'Could not compile regression tests.'}
    & "$fx\csc.exe" /nologo /optimize+ /platform:x64 /codepage:65001 "/out:$testDir\UpdateTests.exe" @refs Version.cs UpdateFeed.cs UpdateInstaller.cs UpdateWorker.cs UpdateTests.cs
    if($LASTEXITCODE){throw 'Could not compile updater tests.'}
    Push-Location -LiteralPath $testDir
    try{
        & .\Tests.exe
        if($LASTEXITCODE){throw 'Regression test failed.'}
        & .\UpdateTests.exe $packages
        if($LASTEXITCODE){throw 'Updater test failed.'}
    }finally{Pop-Location}
}finally{
    $full=(Get-Item -LiteralPath $testDir -Force).FullName
    $expected=Join-Path $PSScriptRoot 'work\release-tests-'
    if($full.StartsWith($expected,[StringComparison]::OrdinalIgnoreCase) -and $full.Substring($expected.Length) -match '^[a-f0-9]{32}$' -and
        !((Get-Item -LiteralPath $full -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -and
        !(Get-ChildItem -LiteralPath $full -Recurse -Force -Attributes ReparsePoint)){
        Remove-Item -LiteralPath $full -Recurse -Force
    }
}
