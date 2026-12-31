param([Parameter(Mandatory=$true)][string]$OutputDir,
      [string]$LegacySource='', [ValidateSet(1,3,5,7,9)][int]$Rounds=5)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($OutputDir)
if(Test-Path -LiteralPath $root){throw '需要不存在的临时输出目录'}
$versions=[ordered]@{}
if($LegacySource){$versions['v1.3.1']=(Resolve-Path -LiteralPath $LegacySource).ProviderPath}
$versions['v1.3.2']=Split-Path -Parent $PSScriptRoot
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
[void][IO.Directory]::CreateDirectory($root)
foreach($version in $versions.Keys){
    $src=$versions[$version]
    $argsList=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/nowarn:0649','/define:APP_TESTS',
        '/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:System.Drawing.dll',
        "/resource:$src\locations.json,maps","/out:$root\$version.exe",
        "$src\Position.cs","$src\Room.cs","$src\Peer.cs","$src\ReportPacket.cs","$PSScriptRoot\FlowTest.cs")
    if($version -eq 'v1.3.1'){$argsList+='/define:LEGACY'}
    else{$argsList+="$src\Outbox.cs"}
    & $csc @argsList
    if($LASTEXITCODE -ne 0){throw "编译失败 $version"}
}
$rows=@()
for($i=1;$i -le $Rounds;$i++){
    foreach($version in $versions.Keys){
        $program=Join-Path $root "$version.exe"
        $lines=& $program --measure
        $result=$LASTEXITCODE
        $lines|Set-Content -LiteralPath "$root\$version-$i.log" -Encoding utf8
        $metric=$lines|Where-Object {$_ -match '^METRIC '}
        if($result -ne 0 -or !$metric -or $metric -notmatch 'healthy_image_ms=(\d+) position_ack_ms=(\d+) before_release=(True|False) jpeg_bytes=(\d+)'){
            throw "弱网验证失败 $version #$i"
        }
        $row=[pscustomobject]@{Version=$version;Round=$i;ReportMs=[int]$Matches[1];PositionMs=[int]$Matches[2];BeforeRelease=($Matches[3] -eq 'True');Bytes=[int]$Matches[4]}
        $rows+=$row
        Write-Output "$version #$i $metric"
        if($version -eq 'v1.3.2' -and !$row.BeforeRelease){throw '正常队友没有在慢链路恢复前完成收图和位置确认'}
    }
}
$rows|Export-Csv -LiteralPath "$root\measurements.csv" -Encoding utf8 -NoTypeInformation
foreach($version in $versions.Keys){
    $all=@($rows|Where-Object Version -eq $version)
    $mid=[int][Math]::Floor($Rounds/2)
    $report=@($all.ReportMs|Sort-Object)[$mid]
    $location=@($all.PositionMs|Sort-Object)[$mid]
    Write-Output "$version n=$Rounds median report=$report ms position=$location ms"
}
