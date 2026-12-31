param([Parameter(Mandatory=$true)][string]$OutputDir,[switch]$UsePeerJS)
$ErrorActionPreference='Stop'
if(!$UsePeerJS){throw '这项验收需要实际访问 PeerJS，确认后显式传入 -UsePeerJS。'}
$src=Split-Path -Parent $PSScriptRoot
$dir=[IO.Path]::GetFullPath($OutputDir)
if($dir -match '^[A-Z]:\\Codex\\备份(\\|$)' -or (Test-Path -LiteralPath $dir)){throw '请指定新的专用测试输出目录'}
[void][IO.Directory]::CreateDirectory($dir)
& (Join-Path $src '构建.ps1') -TestSource (Join-Path $PSScriptRoot 'RtcTest.cs') -OutputDir $dir
$previous=$env:WEBVIEW2_USER_DATA_FOLDER
$priorRole=$env:SQUAD_RTC_TEST
$procs=@()
try{
    foreach($role in @('host','guest')){
        $env:WEBVIEW2_USER_DATA_FOLDER=Join-Path $dir ('Profile-'+$role)
        $env:SQUAD_RTC_TEST=$role
        $procs+=Start-Process -FilePath (Join-Path $dir 'AppCheck.exe') -WorkingDirectory $dir -WindowStyle Hidden -PassThru
    }
    $timer=[Diagnostics.Stopwatch]::StartNew()
    do{
        Start-Sleep -Milliseconds 250
        $done=($procs|Where-Object {!$_.HasExited}|Measure-Object).Count
    }while($done -and $timer.Elapsed.TotalSeconds -lt 145)
    $ok=$true
    foreach($role in @('Host','Guest')){
        $log=Join-Path $dir ($role+'Check.txt')
        Write-Output $role
        if(!(Test-Path -LiteralPath $log)){$ok=$false;continue}
        $summary=[IO.File]::ReadAllText($log)
        Write-Output $summary
        if(!$summary.Contains('ALL PASS')){$ok=$false}
    }
    if(!$ok){throw '异地连接验收失败，请检查本轮日志。'}
    Write-Output 'RTC SUITE PASS'
}finally{
    foreach($proc in $procs){if(!$proc.HasExited){$proc.Kill();[void]$proc.WaitForExit(4000)}}
    $env:WEBVIEW2_USER_DATA_FOLDER=$previous
    $env:SQUAD_RTC_TEST=$priorRole
    foreach($generated in @('SyntheticInvite.tmp','PeerReceived.tmp')){
        $file=Join-Path $dir $generated
        if(Test-Path -LiteralPath $file -PathType Leaf){Remove-Item -LiteralPath $file -Force}
    }
}
