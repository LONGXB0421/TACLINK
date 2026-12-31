param([Parameter(Mandatory=$true)][string]$OutputDir)
$ErrorActionPreference='Stop'
$src=Split-Path -Parent $PSScriptRoot
$tempFolder=[IO.Path]::GetFullPath($OutputDir)
if($tempFolder -match '^[A-Z]:\\Codex\\备份(\\|$)' -or $tempFolder.TrimEnd('\') -match '^[A-Z]:\\Codex$'){throw '请指定本次验证的专用临时子目录'}
if(Test-Path -LiteralPath $tempFolder){throw '请指定新的空白临时目录，避免覆盖旧结果'}
[void][IO.Directory]::CreateDirectory($tempFolder)
$oldTemp=$env:TEMP2
$env:TEMP2=$tempFolder
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$flags=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/nowarn:0649','/define:APP_TESTS','/r:System.Web.Extensions.dll','/r:System.Security.dll',"/resource:$src\locations.json,maps")
$flags+="/resource:$src\地图\图例.json,terrainPalette"
$flags+="/resource:$src\地图\楼层.json,floorAtlas"
foreach($id in 1..13){
    $shape=Join-Path $src ('地图\{0:00}.json' -f $id)
    $flags+="/resource:$shape,terrain$id"
}
$sdk=Join-Path $env:WINDIR 'System32\WinMetadata'
$fx=(Split-Path $csc -Parent)
$speech=(Get-ChildItem -Path "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4*\System.Speech.dll"|Select-Object -First 1).FullName
$flags+=@("/r:$fx\System.Runtime.WindowsRuntime.dll","/r:$fx\System.Runtime.dll","/r:$fx\System.Runtime.InteropServices.WindowsRuntime.dll","/r:$sdk\Windows.Foundation.winmd","/r:$sdk\Windows.Graphics.winmd","/r:$sdk\Windows.Storage.winmd","/r:$speech",'/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
$base=@("$src\WindowIdentity.cs","$src\Position.cs","$src\Room.cs","$src\Outbox.cs","$src\Peer.cs","$src\ReportPacket.cs")
$capture=$base+@("$src\FileSafety.cs","$src\Capture.cs")
function Invoke-SquadCheck([string]$Unit,[string[]]$Files){
    $target=Join-Path $tempFolder ($Unit+'.exe')
    & $csc @flags /target:exe "/out:$target" @Files "$PSScriptRoot\$Unit.cs"
    if($LASTEXITCODE -ne 0){throw "编译失败 $Unit"}
    & $target
    if($LASTEXITCODE -ne 0){throw "检查失败 $Unit"}
}
function Invoke-WindowCheck([string]$Target,[string]$LogName,[string]$Expected){
    $program=Join-Path $tempFolder $Target
    $process=Start-Process -FilePath $program -WindowStyle Hidden -WorkingDirectory $tempFolder -PassThru
    if(!$process.WaitForExit(160000)){$process.Kill();throw "自测超时 $Target"}
    $log=[IO.File]::ReadAllText((Join-Path $tempFolder $LogName))
    Write-Output $log
    if($process.ExitCode -ne 0 -or !$log.Contains($Expected)){throw "自测失败 $Target"}
}
try{
    Invoke-SquadCheck 'IdentityTest' @("$src\WindowIdentity.cs")
    Invoke-SquadCheck 'RoomTest' $base
    Invoke-SquadCheck 'FlowTest' $base
    Invoke-SquadCheck 'ChannelTest' ($base+@("$src\RtcNetwork.cs"))
    Invoke-SquadCheck 'CaptureTest' $capture
    Invoke-SquadCheck 'ScheduleTest' $capture
    $lib=Join-Path (Split-Path $src -Parent) '运行库'
    & (Join-Path $src '还原依赖.ps1') -CheckOnly
    & (Join-Path $src '打包语音.ps1') -Target "$lib\Voice.zip"
    $oldFlags=$flags
    $flags+=@('/r:System.IO.Compression.dll',"/win32manifest:$src\应用清单.manifest","/resource:$src\voice-models.json,voiceManifest","/resource:$src\普通话读音.txt,mandarin","/resource:$lib\Voice.zip,voiceBundle")
    $voice=@("VoiceNative","VoiceAssets","VoiceEngine","VoiceModel","Preferences","Position","Microphones","ReportPacket","Overlay","TeamMap","FloorGuide","SpeechTrigger")|ForEach-Object {"$src\$_.cs"}
    Invoke-SquadCheck 'MicTest' $voice
    $flags=$oldFlags
    Invoke-SquadCheck 'TeamTest' ($base+@("$src\Overlay.cs","$src\TeamMap.cs","$src\FloorGuide.cs"))
    Invoke-SquadCheck 'MediaTest' ($base+@("$src\Overlay.cs","$src\TeamMap.cs","$src\FloorGuide.cs","$src\FrameGrab.cs"))
    & $csc @flags /target:winexe "/out:$tempFolder\GrabTest.exe" "$PSScriptRoot\GrabTest.cs" "$src\WindowIdentity.cs" "$src\FrameGrab.cs" "$src\ReportPacket.cs"
    if($LASTEXITCODE -ne 0){throw '窗口采集验证编译失败'}
    Invoke-WindowCheck 'GrabTest.exe' 'grab-test.txt' 'packet valid True'
    & (Join-Path $src '构建.ps1') -TestSource (Join-Path $PSScriptRoot 'UITest.cs') -OutputDir $tempFolder
    Invoke-WindowCheck 'AppCheck.exe' 'UI-result.txt' 'ALL PASS'
    Write-Output 'SUITE PASS'
}finally{$env:TEMP2=$oldTemp}
