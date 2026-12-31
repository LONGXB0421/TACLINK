param([Parameter(Mandatory=$true)][string]$OutputDir,[string]$LegacySource='', [ValidateRange(1,10)][int]$Rounds=3)
$ErrorActionPreference='Stop'
$src=Split-Path -Parent $PSScriptRoot
$root=[IO.Path]::GetFullPath($OutputDir)
if(Test-Path -LiteralPath $root){throw '请指定尚不存在的测试输出目录'}
$builds=[ordered]@{}
if($LegacySource){$builds['v1.2.1']=(Resolve-Path -LiteralPath $LegacySource).ProviderPath}
$builds['v1.3.2']=$src
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sdk=Join-Path $env:WINDIR 'System32\WinMetadata'
$fx=Split-Path -Parent $csc
$flags=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/define:APP_TESTS','/target:winexe',
    "/r:$fx\System.Runtime.WindowsRuntime.dll","/r:$fx\System.Runtime.dll","/r:$fx\System.Runtime.InteropServices.WindowsRuntime.dll",
    "/r:$sdk\Windows.Foundation.winmd","/r:$sdk\Windows.Graphics.winmd","/r:$sdk\Windows.Storage.winmd",
    '/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
[void][IO.Directory]::CreateDirectory($root)
$times=@{}
foreach($label in $builds.Keys){
    $times[$label]=@()
    $source=$builds[$label]
    $options=$flags
    if($label -eq 'v1.2.1'){$options+='/define:LEGACY'}
    $other=@()
    if(Test-Path -LiteralPath "$source\WindowIdentity.cs"){$other+="$source\WindowIdentity.cs"}
    & $csc @options "/out:$root\$label.exe" "$PSScriptRoot\ClarityTest.cs" "$source\FrameGrab.cs" "$source\ReportPacket.cs" @other
    if($LASTEXITCODE -ne 0){throw "编译失败 $label"}
}
for($round=1;$round -le $Rounds;$round++){
    foreach($label in $builds.Keys){
        $dir=Join-Path $root "$label-$round"
        [void][IO.Directory]::CreateDirectory($dir)
        $exe=Join-Path $dir 'Measure.exe'
        Copy-Item -LiteralPath "$root\$label.exe" -Destination $exe
        $process=Start-Process -FilePath $exe -WindowStyle Hidden -WorkingDirectory $dir -PassThru
        if(!$process.WaitForExit(30000)){$process.Kill();throw "自绘画面取图超时 $label"}
        if($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$dir\quality.txt")){throw "取图测试失败，请检查 $dir"}
        $result=[IO.File]::ReadAllText("$dir\quality.txt")
        $row=$result.Split(' ')[-1].Substring(8).Split(',')
        if($row.Length -ne 21){throw '取图样本不完整'}
        $times[$label]+=($row|ForEach-Object {[double]::Parse($_,[Globalization.CultureInfo]::InvariantCulture)})
        Write-Output "$label #$round $result"
    }
}
foreach($label in $builds.Keys){
    $all=@($times[$label]|Sort-Object)
    $p50=$all[[Math]::Ceiling($all.Length*.50)-1]
    $p95=$all[[Math]::Ceiling($all.Length*.95)-1]
    Write-Output "$label samples=$($all.Length) p50=$p50 ms p95=$p95 ms"
}
