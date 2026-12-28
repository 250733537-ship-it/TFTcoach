param([switch]$Local,[switch]$Http,[switch]$Idle)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
if($Local -and $Http){throw 'Choose one provider per run.'}
$dir=Join-Path $PSScriptRoot 'work\jev-tests'
if(!(Test-Path -LiteralPath $dir)){New-Item -ItemType Directory -Path $dir|Out-Null}
Copy-Item -LiteralPath .\TFTCoach.exe -Destination $dir -Force
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /codepage:65001 /platform:x64 /r:System.Web.Extensions.dll /r:System.Drawing.dll "/r:$dir\TFTCoach.exe" "/out:$dir\JevTests.exe" /resource:riotgames.pem,riotgames.pem JevTests.cs Jev.cs JevReview.cs JevLive.cs RiotLocal.cs
if($LASTEXITCODE){throw 'Jev test compilation failed.'}
$flags=@()
if($Local){$flags+='--local'}
if($Http){$flags+='--http'}
if($Idle){$flags+='--idle'}
& "$dir\JevTests.exe" @flags
if($LASTEXITCODE){throw 'Jev test failed.'}
