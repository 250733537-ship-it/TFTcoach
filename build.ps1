param([string]$OutDir=$PSScriptRoot,[switch]$TestLearning,[switch]$VideoTrainer)
$ErrorActionPreference='Stop'
if($TestLearning -and $VideoTrainer){throw 'Select one build target.'}
Set-Location $PSScriptRoot
if(!(Test-Path -LiteralPath $OutDir)){New-Item -ItemType Directory -Path $OutDir | Out-Null}
$OutDir=(Resolve-Path -LiteralPath $OutDir).Path
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$common=@('/nologo','/optimize+','/codepage:65001','/r:System.Web.Extensions.dll','/resource:seed.json,seed','Version.cs','Data.cs','Formations.cs','Bridge.cs')
$refs=@('/r:System.Runtime.dll','/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll','/r:System.Drawing.dll','/r:System.IO.Compression.dll','/r:System.Xaml.dll',"/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\WindowsBase.dll")
$contracts=@("Windows.winmd","Windows.Foundation.UniversalApiContract.winmd","Windows.Foundation.FoundationContract.winmd")
$refDir=Join-Path $PSScriptRoot 'work\winmd'
if(!(Test-Path "$refDir\Windows.winmd")){
    New-Item -ItemType Directory -Path $refDir -Force | Out-Null
    $sdk=Join-Path $refDir 'contracts.zip'
    Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/microsoft.windows.sdk.contracts/10.0.22621.2428/microsoft.windows.sdk.contracts.10.0.22621.2428.nupkg' -OutFile $sdk
    if ((Get-FileHash $sdk).Hash -ne 'DBEBA07806DACDB38A8F6E4677E2B06C52D79AEAB58E0F5B38191BD41314E416'){throw "Unexpected SDK digest"}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive=[IO.Compression.ZipFile]::OpenRead($sdk)
    try{foreach($contract in $contracts){
        $entry=$archive.Entries|Where-Object Name -eq $contract|Select-Object -First 1
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $refDir $contract),$true)
    }}finally{$archive.Dispose()}
}
foreach($contract in $contracts){$refs+="/r:$refDir\$contract"}
if ((Get-FileHash -LiteralPath 'detector\onnxruntime.dll').Hash -ne '7788F3F38E9A339003F7D7E1BF47F928287CF409BB5273273149E1282FBF503F'){throw "Unexpected ONNX Runtime digest"}
if($OutDir -ne $PSScriptRoot){
    $target=Join-Path $OutDir 'detector'
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    Copy-Item -LiteralPath 'detector\onnxruntime.dll','detector\LICENSE','detector\ThirdPartyNotices.txt','detector\YOLO-LICENSE.txt','detector\README.md' -Destination $target
}
$ui=@('/target:winexe',"/out:$OutDir\TFTCoach.exe")
if($TestLearning){$ui=@('/target:exe','/main:AutoLearnTests',"/out:$OutDir\AutoLearnTests.exe",'training\AutoLearnTests.cs','training\BoardMemoryTests.cs','training\DecisionTests.cs','training\LiveGuideTests.cs','training\SettingsTests.cs')}
if($VideoTrainer){$ui=@('/target:exe','/main:TrainVideoLooks',"/out:$OutDir\TrainVideoLooks.exe",'training\TrainVideoLooks.cs')}
& "$fx\csc.exe" /platform:x64 @ui @refs /r:System.Windows.Forms.dll /resource:Style.xaml,style /resource:icons.zip,icons /resource:trait-minima.json,traits /resource:detector\bars.onnx,bars.onnx /resource:detector\features.bin,features @common /resource:augment-seed.json,augments Augments.cs AugmentUI.cs AugmentMemory.cs Tactics.cs TurnPlan.cs EquipmentPlanner.cs AugmentGuide.cs TraitRules.cs Lineup.cs LineupFit.cs UI.cs Navigation.cs SettingsUI.cs IconBank.cs Views.cs Preview.cs GameWindow.cs Recording.cs RecordingUI.cs VideoReview.cs Hud.cs HudGlyphs.cs LiveCoach.cs LiveEngine.cs VisionHost.cs VisionScan.cs VisionMarks.cs YoloCpu.cs PieceFeatures.cs IdentityModel.cs BoardMemory.cs CpuBoard.cs RosterIcons.cs UnitHistory.cs AutoLooks.cs AutoLearning.cs Calibration.cs CoachPace.cs CoachUI.cs LiveUI.cs UpdateFeed.cs UpdateInstaller.cs UpdateWorker.cs UpdateUI.cs Jev.cs JevReview.cs JevLive.cs JevUI.cs RiotLocal.cs /resource:riotgames.pem,riotgames.pem
if ($LASTEXITCODE) {throw "UI failed"}
if($VideoTrainer){return}
if($TestLearning){
    & "$OutDir\AutoLearnTests.exe"
    if($LASTEXITCODE){throw 'Auto-learning tests failed.'}
    return
}
if(!(Get-Process -Name TFTBridge -ErrorAction SilentlyContinue|Where-Object Path -eq "$OutDir\TFTBridge.exe")){
    & "$fx\csc.exe" /define:CONSOLE "/out:$OutDir\TFTBridge.exe" @common
    if ($LASTEXITCODE) {throw "Bridge failed"}
}
@{mcpServers=@{'tft-coach'=@{command=(Join-Path $OutDir 'TFTBridge.exe');args=@('--mcp')}}} | ConvertTo-Json -Depth 5 | Set-Content -Encoding UTF8 (Join-Path $OutDir mcp.json)
