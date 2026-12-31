param([string]$Target)
$ErrorActionPreference='Stop'
$lib=Join-Path (Split-Path -Parent $PSScriptRoot) '运行库\Voice'
$spec=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'voice-models.json') -Encoding utf8 -Raw|ConvertFrom-Json
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
# Archive only pinned assets. A fresh archive prevents stale or unlisted data in the EXE.
$tmp=$Target+'.'+[Guid]::NewGuid().ToString('N')+'.tmp'
try{
    $zip=[IO.Compression.ZipFile]::Open($tmp,[IO.Compression.ZipArchiveMode]::Create)
    try{
        foreach($dep in $spec){
            foreach($item in $dep.items){
                $file=Join-Path $lib $item.name
                if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $item.sha256){throw "语音组件校验失败 $file"}
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file,$item.name,[IO.Compression.CompressionLevel]::Optimal)
            }
        }
    }finally{$zip.Dispose()}
    if(Test-Path -LiteralPath $Target){[IO.File]::Replace($tmp,$Target,[System.Management.Automation.Language.NullString]::Value)}else{[IO.File]::Move($tmp,$Target)}
}finally{if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp}}
