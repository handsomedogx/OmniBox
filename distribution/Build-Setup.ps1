param([string]$Compiler="makensis.exe",[switch]$TestBuild)
$ErrorActionPreference="Stop"
Set-Location (Split-Path $PSScriptRoot -Parent)
$compilerPath=(Get-Command $Compiler).Source
$v=([xml](Get-Content OmniBox.csproj -Raw)).SelectSingleNode('/Project/PropertyGroup/Version').InnerText
$root=Join-Path $PWD "obj/setup-$([guid]::NewGuid().ToString('N'))"
& "$PSScriptRoot/Build.ps1" -SetupRoot $root
$stage=Join-Path $root OmniBox
if((Get-Item "$stage/OmniBox.exe").VersionInfo.FileVersion -ne "$v.0"){throw 'Version mismatch'}
foreach($file in 'OmniBox.dll','Notices/Components.txt','runtimes/win-x64/whisper.dll','qwen_install.py','qwen_worker.py'){
    if(!(Test-Path -LiteralPath (Join-Path $stage $file) -PathType Leaf)){throw "Missing installer file: $file"}
}
$guide=Join-Path $stage '开始使用.txt'
(Get-Content "$PSScriptRoot/开始使用.txt" -Raw).Replace('{version}',$v) | Set-Content $guide -Encoding utf8BOM -NoNewline
$id=if($TestBuild){"OmniBox-QA-$([guid]::NewGuid().ToString('N').Substring(0,8))"}else{'OmniBox'}
$output=Join-Path $PWD "bin/$id-Setup-$v-x64.exe"
$manifest=Join-Path $root "files.nsh"
$entries=foreach($item in Get-ChildItem $stage -Recurse -Force | Sort-Object FullName -Descending){
    $relative=[IO.Path]::GetRelativePath($stage,$item.FullName)
    if($relative -match '[$*?"]'){throw 'Invalid package file name'}
    $cmd=if($item.PSIsContainer){'RMDir'}else{'Delete'}
    $cmd+' "$INSTDIR\'+$relative+'"'
}
$entries | Set-Content $manifest -Encoding utf8BOM
& $compilerPath /V2 /INPUTCHARSET UTF8 "/DAPPID=$id" "/DVERSION=$v" "/DSOURCE=$stage" "/DOUTPUT=$output" "/DMANIFEST=$manifest" "$PSScriptRoot/OmniBox.nsi"
if($LASTEXITCODE){throw 'Installer build failed'}
$hash=(Get-FileHash $output).Hash
"$hash  $(Split-Path $output -Leaf)" | Set-Content "$output.sha256" -Encoding ascii
$output
$hash
