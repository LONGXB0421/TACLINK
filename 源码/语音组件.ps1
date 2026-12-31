param([switch]$CheckOnly,[string]$VoiceCache='', [string]$PythonExe='')
$ErrorActionPreference='Stop'
$lib=Join-Path (Split-Path -Parent $PSScriptRoot) '运行库\Voice'
$spec=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'voice-models.json') -Encoding utf8 -Raw|ConvertFrom-Json
$missing=$false
foreach($dep in $spec){
    foreach($item in $dep.items){
        $file=Join-Path $lib $item.name
        if(!(Test-Path -LiteralPath $file -PathType Leaf)){$missing=$true;continue}
        if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $item.sha256){throw "语音依赖校验失败 $file"}
    }
}
if($missing){
    if($CheckOnly){throw '缺少离线语音模型。请先执行 还原依赖.ps1。'}
    $opts=@()
    if(!$PythonExe){
        if(Get-Command py.exe -ErrorAction SilentlyContinue){$PythonExe='py.exe';$opts+='-3'}
        else{$PythonExe='python.exe'}
    }
    $opts+=@('-X','utf8',(Join-Path $PSScriptRoot '还原语音.py'))
    if($VoiceCache){$opts+=$VoiceCache}
    & $PythonExe @opts
    if($LASTEXITCODE -ne 0){throw '语音组件还原失败。开发环境请安装 Python 3.9+ 或指定 -PythonExe。'}
    & $PSCommandPath -CheckOnly
    return
}
Write-Output '离线语音组件已就绪'
