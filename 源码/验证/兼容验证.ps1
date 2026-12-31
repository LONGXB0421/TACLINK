param([Parameter(Mandatory=$true)][string]$OutputDir,[Parameter(Mandatory=$true)][string]$LegacySource)
$ErrorActionPreference='Stop'
$dir=[IO.Path]::GetFullPath($OutputDir)
if(Test-Path -LiteralPath $dir){throw '需要尚不存在的临时输出目录'}
$legacy=(Resolve-Path -LiteralPath $LegacySource).ProviderPath
$current=Split-Path -Parent $PSScriptRoot
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
[void][IO.Directory]::CreateDirectory($dir)
foreach($tag in @('v1.3.3','v1.3.4')){
    $src=if($tag -eq 'v1.3.3'){$legacy}else{$current}
    $options=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/nowarn:0649','/define:APP_TESTS',
        '/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:System.Drawing.dll',
        "/resource:$src\locations.json,maps","/out:$dir\$tag.exe",
        "$src\Position.cs","$src\Room.cs","$src\Peer.cs","$src\ReportPacket.cs","$PSScriptRoot\CompatibilityTest.cs")
    if($tag -eq 'v1.3.4'){$options+='/define:REFRESH_TEST'}
    if(Test-Path -LiteralPath "$src\Outbox.cs"){$options+="$src\Outbox.cs"}
    & $csc @options
    if($LASTEXITCODE -ne 0){throw "编译失败 $tag"}
}
& "$dir\v1.3.3.exe" 'v1.3.4.exe'
if($LASTEXITCODE -ne 0){throw "新版客户端验证失败"}
& "$dir\v1.3.4.exe" 'v1.3.3.exe'
if($LASTEXITCODE -ne 0){throw "新版房主验证失败"}
