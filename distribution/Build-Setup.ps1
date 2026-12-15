param([string]$Compiler="makensis.exe",[switch]$TestBuild,[switch]$ReusePackage)
$ErrorActionPreference="Stop"
Set-Location (Split-Path $PSScriptRoot -Parent)
$compilerPath=(Get-Command $Compiler).Source
if(!$ReusePackage){ & "$PSScriptRoot/Build.ps1" }
$v=([xml](Get-Content OmniBox.csproj -Raw)).Project.PropertyGroup.Version
$zip=Get-ChildItem bin -File -Filter "OmniBox-$v-win-x64*.zip" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if(!$zip -or (Get-FileHash $zip.FullName).Hash -ne (Get-Content ($zip.FullName+'.sha256')).Split(' ')[0]){throw 'Package verification failed'}
$root=Join-Path $PWD "obj/setup-$([guid]::NewGuid().ToString('N'))"
[IO.Compression.ZipFile]::ExtractToDirectory($zip.FullName,$root)
$stage=Join-Path $root OmniBox
if((Get-Item "$stage/OmniBox.exe").VersionInfo.FileVersion -ne "$v.0"){throw 'Version mismatch'}
$guide=Join-Path $stage '开始使用.txt'
(Get-Content $guide -Raw).Replace('Windows x64 便携版','Windows x64 安装版').Replace('请先将整个压缩包解压到一个新文件夹，再双击 OmniBox.exe。','从开始菜单启动 OmniBox。升级前请先退出程序，再运行新版安装包。').Replace('可信渠道的压缩包','可信渠道的安装包') | Set-Content $guide -Encoding utf8BOM -NoNewline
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
