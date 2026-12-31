#requires -Version 5.1
#requires -PSEdition Desktop
# Local developer check. Use only TACLINK builds you trust. No network access.
param(
    [Parameter(Mandatory=$true)][string]$MapData,
    [string]$ExePath='',
    [string]$PreviousExe='',
    [switch]$Details
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Web.Extensions
$parser=[Web.Script.Serialization.JavaScriptSerializer]::new()
$parser.MaxJsonLength=67108864

function Get-TaclinkAuditBuild([string]$FileName) {
    $path=(Resolve-Path -LiteralPath $FileName).ProviderPath
    $asm=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($path))
    $at=$asm.GetType('Squad.FloorGuide',$true).GetMethod('At',[Reflection.BindingFlags]'NonPublic,Static')
    $reader=[IO.StreamReader]::new($asm.GetManifestResourceStream('maps'),[Text.Encoding]::UTF8)
    try { $maps=$parser.DeserializeObject($reader.ReadToEnd()) } finally { $reader.Dispose() }
    $ids=@{}
    foreach($m in $maps){$ids[$m.key]=[int]$m.id}
    [PSCustomObject]@{Maps=$maps;Ids=$ids;Lookup=$at}
}

function Get-TaclinkSampleLabel($Build,[string]$Key,[double]$X,[double]$Y,[double]$Z) {
    if(!$Build -or !$Build.Ids.ContainsKey($Key)){return ''}
    return $Build.Lookup.Invoke($null,[object[]]@($Build.Ids[$Key],$X,$Y,$Z))
}

if(!$ExePath){$ExePath=Join-Path $PSScriptRoot '..\..\TACLINK.exe'}
$current=Get-TaclinkAuditBuild $ExePath
$previous=if($PreviousExe){Get-TaclinkAuditBuild $PreviousExe}
$raw=[IO.File]::ReadAllText((Resolve-Path -LiteralPath $MapData).ProviderPath)
$source=$parser.DeserializeObject($raw).data.maps
if($source -isnot [Collections.IDictionary]){throw '需要包含 data.maps 的公开地图 JSON。'}
$byName=@{}
foreach($m in $source.Values){
    if(!$current.Ids.ContainsKey([string]$m.normalizedName)){continue}
    if($byName.ContainsKey($m.normalizedName)){throw "地图名称重复 $($m.normalizedName)"}
    $byName[$m.normalizedName]=$m
}
foreach($m in $current.Maps){
    $rawMap=$byName[$m.key]
    if(!$rawMap -or !$rawMap.ContainsKey('locks')){throw "缺少 $($m.key) 的锁具数据，无法进行同口径比较。"}
    $total=0;$before=0;$now=0;$added=0;$changed=0;$lost=0
    foreach($door in $rawMap.locks){
        $p=$door.position
        if($null -eq $p){continue}
        $coords=foreach($axis in 'x','y','z'){
            if($null -eq $p[$axis]){throw "缺少 $($m.key) 的 $axis 坐标。"}
            # Same 0.1 m rounding as Position.cs.
            [Math]::Round([double]$p[$axis]*10)/10
        }
        $x,$y,$z=$coords
        $a=Get-TaclinkSampleLabel $previous $m.key $x $y $z
        $b=Get-TaclinkSampleLabel $current $m.key $x $y $z
        $total++
        if($a){$before++}
        if($b){$now++}
        if($previous){
            if(!$a -and $b){$added++}
            elseif($a -and !$b){$lost++}
            elseif($a -ne $b){$changed++}
        }
        if($Details){
            [PSCustomObject]@{Map=$m.name;Type=$door.lockType;X=$x;Y=$y;Z=$z;Previous=$a;Current=$b}
        }
    }
    if(!$Details){
        $row=[ordered]@{Map=$m.name;Samples=$total;Matched=$now;Blank=$total-$now}
        if($previous){
            $row.Previous=$before;$row.Added=$added;$row.Changed=$changed;$row.Lost=$lost
        }
        [PSCustomObject]$row
    }
}
