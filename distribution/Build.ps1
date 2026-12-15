$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$version=([xml](Get-Content OmniBox.csproj -Raw)).Project.PropertyGroup.Version
$name="OmniBox-$version-win-x64"
$root=Join-Path $PWD "bin/package-$([guid]::NewGuid().ToString('N'))"
$publish=Join-Path $root 'publish'
$stage=Join-Path $root 'OmniBox'
$notices=Join-Path $stage 'Notices'
New-Item -ItemType Directory -Path $notices -Force | Out-Null
dotnet publish OmniBox.csproj -r win-x64 --self-contained true -c Release -p:DebugType=None -p:SatelliteResourceLanguages=zh-Hans -o $publish --source https://api.nuget.org/v3/index.json
if($LASTEXITCODE){throw "Publish failed"}
Get-ChildItem $publish -File | Where-Object {$_.Extension -ne '.pdb'} | Copy-Item -Destination $stage
foreach($sub in @('zh-Hans','runtimes/win-x64')){
    $dest=Join-Path $stage $sub
    New-Item -Type Directory -Path $dest -Force | Out-Null
    Get-ChildItem (Join-Path $publish $sub) -File | Where-Object {$_.Extension -ne '.pdb'} | Copy-Item -Destination $dest
}
Copy-Item "$PSScriptRoot/Notices/*" $notices
(Get-Content "$PSScriptRoot/开始使用.txt" -Raw).Replace("0.1.0",$version) | Set-Content "$stage/开始使用.txt" -Encoding utf8BOM
$assets=Get-Content obj/project.assets.json -Raw | ConvertFrom-Json -AsHashtable
$cache=@($assets.packageFolders.Keys)[0]
$packages=@($assets.libraries.Keys | Where-Object {$_ -notmatch 'linux|android|ios|macOS|Metal|maccatalyst|tvos|wasm'})
$packages+=@($assets.project.frameworks.Values.downloadDependencies | Where-Object {$_.name -like '*.Runtime.win-x64'} | ForEach-Object {$_.name+'/'+($_.version.TrimStart('[').Split(',')[0])})
foreach($p in $packages){
    $folder=Join-Path $cache $p
    $label=$p.Replace('/','-')
    $meta=([xml](Get-Content "$folder/*.nuspec" -Raw)).package.metadata
    "$p   $($meta.license.InnerText)   $($meta.copyright)   $($meta.projectUrl)" | Add-Content "$notices/Components.txt"
    foreach($f in Get-ChildItem $folder -File | Where-Object {$_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)(\.txt)?$'}){
        Copy-Item $f.FullName (Join-Path $notices "$label-$($f.Name)")
    }
}
if(!(Get-ChildItem $notices -Filter 'Microsoft.NETCore.App.Runtime.win-x64*LICENSE*')){throw 'Missing .NET runtime notices'}
$zip=Join-Path $PWD "bin/$name.zip"
if(Test-Path $zip){$zip=Join-Path $PWD "bin/$name-$(Get-Date -Format yyyyMMdd-HHmmss).zip"}
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$zip,[IO.Compression.CompressionLevel]::Optimal,$true)
$hash=(Get-FileHash $zip -Algorithm SHA256).Hash
"$hash  $(Split-Path $zip -Leaf)" | Set-Content "$zip.sha256" -Encoding ascii
$zip
$hash
