[CmdletBinding(DefaultParameterSetName='SingleFile')]
param(
    [Parameter(ParameterSetName='SingleFile')][switch]$SingleFile,
    [Parameter(ParameterSetName='Setup',Mandatory)][string]$SetupRoot
)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
# Build-Setup.ps1 requests a fresh, unpacked directory for NSIS.
$root=if($SetupRoot){$SetupRoot}else{Join-Path $PWD "obj/package-$([guid]::NewGuid().ToString('N'))"}
$publish=Join-Path $root 'OmniBox'
$notices=Join-Path $root 'Notices'
New-Item -ItemType Directory -Path $root | Out-Null
New-Item -ItemType Directory -Path $notices | Out-Null
$options=@('-r','win-x64','-p:SelfContained=true','-p:Configuration=Release','-p:DebugType=None','-p:SatelliteResourceLanguages=zh-Hans')
if(!$SetupRoot){$options+='-p:PublishSingleFile=true'}
dotnet restore OmniBox.csproj @options --source https://api.nuget.org/v3/index.json
if($LASTEXITCODE){throw 'Restore failed'}

# Include the same third-party notices in both distributions.
Copy-Item "$PSScriptRoot/Notices/*" $notices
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

dotnet publish OmniBox.csproj @options --no-restore "-p:DistributionNotices=$notices" -o $publish
if($LASTEXITCODE){throw 'Publish failed'}
if($SetupRoot){return}

$files=@(Get-ChildItem -LiteralPath $publish -Force)
if($files.Count -ne 1 -or $files[0].Name -ne 'OmniBox.exe'){throw 'Expected only OmniBox.exe'}
$exe=Join-Path $PWD 'dist/OmniBox.exe'
New-Item -ItemType Directory -Path dist -Force | Out-Null
Move-Item -LiteralPath $files[0].FullName -Destination $exe -Force
$hash=(Get-FileHash $exe -Algorithm SHA256).Hash
"$hash  OmniBox.exe" | Set-Content 'bin/OmniBox.exe.sha256' -Encoding ascii
$exe
$hash
