param([string]$TestSource = '', [string]$OutputDir = '')
$ErrorActionPreference='Stop'
$src=$PSScriptRoot
$release=Split-Path -Parent $src
if(!$OutputDir){$OutputDir=$release}
$lib=Join-Path $release '运行库'
& (Join-Path $src '还原依赖.ps1') -CheckOnly
if((Get-FileHash -LiteralPath (Join-Path $src 'peerjs.min.js') -Algorithm SHA256).Hash -ne '7604D8C31BEC4F134B0D15C2D80B1D095EA18AF005354F439F14291FCD7B4168'){throw 'PeerJS 文件校验失败'}
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$utf8=New-Object System.Text.UTF8Encoding($false)
function Get-SourceText([string]$FileName) {
    return [IO.File]::ReadAllText((Join-Path $src $FileName))
}
$maps=Join-Path $src 'locations.json'
$webFile=Join-Path $src '界面.html'
$head=(Get-SourceText 'screen-styles.html').Replace('</style>',((Get-SourceText 'team.css')+"`n"+(Get-SourceText 'live.css')+"`n"+(Get-SourceText 'window.css')+"`n</style>"))
$body=(Get-SourceText 'screen-body.html').Replace('<main id="reportRoot">',((Get-SourceText 'atlas-body.html')+"`n"+(Get-SourceText 'team-body.html')+"`n"+'<main id="reportRoot">'+"`n"+(Get-SourceText 'window-body.html')))
$page=$head+"`n"+$body+"`n"+(Get-SourceText 'peerjs.min.js')+"`n;</script><script>`n'use strict';`n"+(Get-SourceText 'rtc.js')+"`n"+(Get-SourceText 'scene.js')+"`n"+(Get-SourceText 'feed.js')+"`n"+(Get-SourceText 'room.js')+"`nconst terrainPalette="+(Get-SourceText '地图\图例.json')+";`nconst squadMaps="+(Get-SourceText 'locations.json')+";`nconst floorAtlas="+(Get-SourceText '地图\楼层.json')+";`n"+(Get-SourceText 'map.js')+"`n"+(Get-SourceText 'atlas.js')+"`n"+(Get-SourceText 'team.js')+"`n"+(Get-SourceText 'window.js')+"`n"+(Get-SourceText 'live.js')+"`n</script></body></html>"
[IO.File]::WriteAllText($webFile,$page,$utf8)
$flags=@('/nologo','/target:winexe','/codepage:65001','/platform:x64','/optimize+','/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll',"/r:$lib\Microsoft.Web.WebView2.Core.dll","/r:$lib\Microsoft.Web.WebView2.WinForms.dll","/resource:$maps,maps","/resource:$webFile,application")
$flags+="/resource:$src\地图\图例.json,terrainPalette"
$flags+="/resource:$src\地图\楼层.json,floorAtlas"
foreach($id in 1..13){
    $shape=Join-Path $src ('地图\{0:00}.json' -f $id)
    $flags+="/resource:$shape,terrain$id"
}
$sdk=Join-Path $env:WINDIR 'System32\WinMetadata'
$fx=(Split-Path $csc -Parent)
& (Join-Path $src '打包语音.ps1') -Target "$lib\Voice.zip"
$flags+=@("/r:$fx\System.Runtime.WindowsRuntime.dll","/r:$fx\System.Runtime.dll","/r:$fx\System.Runtime.InteropServices.WindowsRuntime.dll","/r:$sdk\Windows.Foundation.winmd","/r:$sdk\Windows.Graphics.winmd","/r:$sdk\Windows.Storage.winmd",'/r:System.IO.Compression.dll',"/resource:$lib\Voice.zip,voiceBundle","/resource:$src\voice-models.json,voiceManifest","/resource:$src\普通话读音.txt,mandarin")
$flags+=@("/win32manifest:$src\应用清单.manifest","/resource:$lib\Microsoft.Web.WebView2.Core.dll,Microsoft.Web.WebView2.Core","/resource:$lib\Microsoft.Web.WebView2.WinForms.dll,Microsoft.Web.WebView2.WinForms","/resource:$lib\WebView2Loader.dll,WebView2Loader","/resource:$lib\LICENSE.txt,WVLicense","/resource:$lib\NOTICE.txt,WVNotice","/resource:$lib\PeerJS-LICENSE.txt,PeerLicense","/resource:$lib\地图数据许可.txt,MapLicense","/resource:$release\使用说明.md,QuickGuide")
foreach($license in @('语音组件许可','ONNXRUNTIME-LICENSE','ONNXRUNTIME-NOTICES','PYPINYIN-LICENSE','SHERPA-LICENSE','SILERO-LICENSE')){
    $flags+="/resource:$lib\$license.txt,$license"
}
$files=@("$src\AssemblyInfo.cs","$src\Bundle.cs","$src\Application.cs","$src\WindowSource.cs","$src\WindowIdentity.cs","$src\Position.cs","$src\Room.cs","$src\Outbox.cs","$src\Peer.cs","$src\RtcNetwork.cs","$src\FileSafety.cs","$src\Capture.cs","$src\Live.cs","$src\Overlay.cs","$src\TeamMap.cs","$src\FloorGuide.cs","$src\ReportPacket.cs","$src\FrameGrab.cs","$src\SpeechTrigger.cs","$src\Microphones.cs","$src\Preferences.cs")
foreach($part in @('AimClick','VoiceNative','VoiceModel','VoiceAssets','VoiceEngine','VoiceSession','VoiceLead')){
    $files+="$src\$part.cs"
}
if(Test-Path -LiteralPath "$src\标志.ico"){$flags+="/win32icon:$src\标志.ico"}
$exe='TACLINK.exe'
if($TestSource){
    if($OutputDir -eq $release){throw '测试构建应指定临时输出目录'}
    $flags+='/define:APP_TESTS'
    if((Split-Path $TestSource -Leaf) -eq 'UITest.cs'){
        $speech=(Get-ChildItem -Path "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4*\System.Speech.dll"|Select-Object -First 1).FullName
        $flags+="/r:$speech"
    }
    $files+=$TestSource
    # Verification uses the same single-file resource loader as the release.
    $exe='AppCheck.exe'
}
$output=Join-Path $OutputDir $exe
& $csc @flags "/out:$output" @files
if($LASTEXITCODE -ne 0){throw '构建失败'}
if(!$TestSource){
    # All previews use the same atlas as the EXE. The distributable EXE already
    # contains its per-map resources and loads them only on demand.
    $data='['+((1..13 | ForEach-Object {Get-SourceText ('地图\{0:00}.json' -f $_)}) -join ',')+']'
    $browserPage=$page.Replace('const terrainPalette=',("const localCharts="+$data+";`nconst terrainPalette="))
    [IO.File]::WriteAllText($webFile,$browserPage,$utf8)
    $styles=(Get-SourceText 'screen-styles.html').Split([string[]]@('<style>','</style>'),[StringSplitOptions]::None)[1]
    $preview=(Get-SourceText 'atlas-preview.html').Replace('{{styles}}',($styles+"`n"+(Get-SourceText 'team.css')))
    $preview=$preview.Replace('{{maps}}',(Get-SourceText 'locations.json')).Replace('{{charts}}',$data)
    $preview=$preview.Replace('{{palette}}',(Get-SourceText '地图\图例.json')).Replace('{{dialog}}',(Get-SourceText 'atlas-body.html'))
    $preview=$preview.Replace('{{renderer}}',(Get-SourceText 'map.js')).Replace('{{atlas}}',(Get-SourceText 'atlas.js'))
    [IO.File]::WriteAllText((Join-Path $OutputDir 'TACLINK_地图册预览.html'),$preview,$utf8)
    $floorPage=(Get-SourceText 'floor-preview.html').Replace('{{palette}}',(Get-SourceText '地图\图例.json'))
    $floorPage=$floorPage.Replace('{{maps}}',(Get-SourceText 'locations.json')).Replace('{{charts}}',$data)
    $floorPage=$floorPage.Replace('{{floors}}',(Get-SourceText '地图\楼层.json')).Replace('{{renderer}}',(Get-SourceText 'map.js'))
    [IO.File]::WriteAllText((Join-Path $OutputDir 'TACLINK_楼层核对.html'),$floorPage,$utf8)
}
Write-Output $output
