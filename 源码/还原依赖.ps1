param([string]$PackagePath='',[switch]$CheckOnly,[string]$VoiceCache='', [string]$PythonExe='')
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot '语音组件.ps1') -CheckOnly:$CheckOnly -VoiceCache $VoiceCache -PythonExe $PythonExe
$version='1.0.4443.33'
$expected='A570CB0767DB31C525040C4F889AA32CEDBD71FF92D5FC2E0E98B85F9530D44B'
$target=Join-Path (Split-Path -Parent $PSScriptRoot) '运行库'
$files=[ordered]@{
  'lib/net462/Microsoft.Web.WebView2.Core.dll'='93698A7F03AD4EB61E011223BB705E3C1A2A8B8D0585208B0DB3FB09C6367816'
  'lib/net462/Microsoft.Web.WebView2.WinForms.dll'='EF557532DBB4C668CB3A0D56B8AAE45266EC7A2E175DA6C20180ABF9A97787E0'
  'runtimes/win-x64/native/WebView2Loader.dll'='DD047A017443D2464760E48A135908E95A87D4B2A08E12E2B60CE54D94596044'
}
$needed=@()
foreach($path in $files.Keys){
    $dest=Join-Path $target ([IO.Path]::GetFileName($path))
    if(!(Test-Path -LiteralPath $dest -PathType Leaf)){$needed+=$path;continue}
    if((Get-FileHash -Algorithm SHA256 -LiteralPath $dest).Hash -ne $files[$path]){throw "已有文件校验失败，请先核对 $dest"}
}
if($needed.Count -eq 0){Write-Output "WebView2 SDK $version 已就绪";return}
if($CheckOnly){throw '请先运行 源码\还原依赖.ps1 准备开发依赖。'}
$download=''
try{
    if(!$PackagePath){
        $download=Join-Path ([IO.Path]::GetTempPath()) ('TACLINK-'+[guid]::NewGuid().ToString('N')+'.nupkg')
        $url="https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
        [Net.ServicePointManager]::SecurityProtocol=[Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        Write-Output "从微软 NuGet 获取 WebView2 SDK $version"
        Invoke-WebRequest -Uri $url -UseBasicParsing -OutFile $download -TimeoutSec 120
        $PackagePath=$download
    }
    $pkg=(Resolve-Path -LiteralPath $PackagePath).ProviderPath
    if((Get-FileHash -LiteralPath $pkg -Algorithm SHA256).Hash -ne $expected){throw 'NuGet 包摘要不符，已停止。'}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive=[IO.Compression.ZipFile]::OpenRead($pkg)
    try{
        foreach($path in $needed){
            $item=$archive.GetEntry($path)
            if(!$item){throw "NuGet 包缺少 $path"}
            $stream=$item.Open()
            try{$hash=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash}finally{$stream.Dispose()}
            if($hash -ne $files[$path]){throw "包内组件校验失败 $path"}
            $dest=Join-Path $target ([IO.Path]::GetFileName($path))
            [IO.Compression.ZipFileExtensions]::ExtractToFile($item,$dest,$false)
            Write-Output "已还原 $($item.Name)"
        }
    }finally{$archive.Dispose()}
}finally{if($download -and (Test-Path -LiteralPath $download -PathType Leaf)){Remove-Item -LiteralPath $download -Force}}
