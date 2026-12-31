param([Parameter(Mandatory=$true)][string]$OutputDir,[string]$LegacySource='')
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($OutputDir)
if(Test-Path -LiteralPath $root){throw '请指定空白的新验证目录'}
$versions=[ordered]@{}
if($LegacySource){$versions['v1.3.3']=(Resolve-Path -LiteralPath $LegacySource).ProviderPath}
$versions['v1.3.4']=Split-Path -Parent $PSScriptRoot
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sdk=Join-Path $env:WINDIR 'System32\WinMetadata'
$fx=Split-Path -Parent $csc
$flags=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/define:APP_TESTS',
    "/r:$fx\System.Runtime.WindowsRuntime.dll","/r:$fx\System.Runtime.dll","/r:$fx\System.Runtime.InteropServices.WindowsRuntime.dll",
    "/r:$sdk\Windows.Foundation.winmd","/r:$sdk\Windows.Graphics.winmd","/r:$sdk\Windows.Storage.winmd",
    '/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
foreach($tag in $versions.Keys){
    $folder=Join-Path $root $tag
    [void][IO.Directory]::CreateDirectory($folder)
    $src=$versions[$tag]
    & $csc @flags "/out:$folder\JpegTest.exe" "$PSScriptRoot\JpegTest.cs" "$src\FrameGrab.cs" "$src\ReportPacket.cs" "$src\WindowIdentity.cs"
    if($LASTEXITCODE -ne 0){throw "无法编译 $tag"}
    $result=& "$folder\JpegTest.exe"
    if($LASTEXITCODE -ne 0){throw "编码失败 $tag"}
    $result | Set-Content -LiteralPath "$folder\metrics.txt" -Encoding utf8
    Write-Output $tag
    Write-Output $result
}
if($LegacySource){
    $cases=Get-ChildItem -LiteralPath "$root\v1.3.4" -Filter '*.jpg' -File
    if($cases.Count -ne 12){throw '缺少压缩样本'}
    foreach($file in $cases){
        $old=Get-FileHash -LiteralPath (Join-Path "$root\v1.3.3" $file.Name)
        if($old.Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash){throw "编码结果有差异 $($file.Name)"}
    }
    Write-Output 'PASS 12 of 12 JPEG files match byte for byte'
}
