param([string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4')
$ErrorActionPreference='Stop'
$project=[IO.Path]::GetFullPath("$PSScriptRoot\..\..")
$drop=Join-Path $project outputs
$run=Join-Path $project ("work\verify5\scratch\rehearsal-"+[guid]::NewGuid().ToString("N"))
$prefix='BepInEx/plugins'
$kit="$prefix/DoW4.ModKit.Packs/BlackTemplars"
$plugin="$prefix/BlackTemplars"
$items=[ordered]@{
    "$plugin/BlackTemplars.dll"="$PSScriptRoot\bin\BlackTemplars.dll"
    "$plugin/SharpGLTF.Core.dll"="$PSScriptRoot\lib\SharpGLTF.Core.dll"
    "$plugin/SharpGLTF-LICENSE.txt"="$PSScriptRoot\lib\SharpGLTF-LICENSE.txt"
    "$plugin/Assets/Regalia/GLB_DROPIN_SPEC.md"="$PSScriptRoot\GLB_DROPIN_SPEC.md"
    "$plugin/README.md"="$PSScriptRoot\README.md"
    "$kit/blacktemplars.modkit.json"="$PSScriptRoot\Content\blacktemplars.modkit.json"
    "$kit/blacktemplars-icon.png"="$PSScriptRoot\Content\blacktemplars-icon.png"
}
foreach($key in 'helbrecht','grimaldus','castellan','champion','crusaders','brethren'){
    $items["$kit/portraits/unit_bt_$key.png"]="$PSScriptRoot\Content\portraits\unit_bt_$key.png"
    if($key -in 'helbrecht','grimaldus','castellan'){
        $items["$plugin/Assets/Icons/unit_bt_$key.png"]="$PSScriptRoot\Content\Icons\unit_bt_$key.png"
    }
}
foreach($name in 'emperors_champion_helm','emperors_champion_black_sword','helbrecht_sword','grimaldus_relic_backpack'){
    $items["$plugin/Assets/Regalia/$name/part.json"]="$PSScriptRoot\Content\part.json"
}
if($items.Count -ne 20){throw 'Expected exactly 20 entries'}
if((Get-FileHash -LiteralPath "$PSScriptRoot\lib\SharpGLTF.Core.dll").Hash -cne 'C3B5E48F57D237D013FB4601671D90D9D4948EAEDDA23AAC3AB9ADEA4A16F3BC'){throw 'GLB library mismatch'}
foreach($dir in @($drop,$run)){[void][IO.Directory]::CreateDirectory($dir)}
function Snapshot([string]$root){
    $result=[ordered]@{}
    foreach($dir in 'plugins','config'){
        if(!(Test-Path -LiteralPath "$root\BepInEx\$dir")){continue}
        foreach($file in Get-ChildItem -LiteralPath "$root\BepInEx\$dir" -Force -File -Recurse | Sort-Object FullName){
            # Live log writers can hold exclusive handles. Logs aren't install inputs;
            # the separate, game-closed deployment still snapshots every file.
            if($dir -eq 'plugins' -and $file.Extension -eq '.log'){continue}
            $key=[IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/')
            $result[$key]=(Get-FileHash -LiteralPath $file.FullName).Hash
        }
    }
    return $result
}
function Assert-Same($first,$second,[int]$extra){
    if($second.Count -ne $first.Count+$extra){throw "Unexpected file count: $($second.Count)"}
    foreach($k in $first.Keys){if($second[$k] -cne $first[$k]){throw "Unexpected change to $k"}}
}
$live=Snapshot $Game
$z=Join-Path $run 'BlackTemplars-1.0.0.zip'
$zip=[IO.Compression.ZipFile]::Open($z,'Create')
try{
    foreach($row in $items.GetEnumerator()){
        $entry=$zip.CreateEntry($row.Key,'Optimal')
        $entry.LastWriteTime=[DateTimeOffset]::Parse('2027-01-01T00:00:00Z')
        $sink=$entry.Open()
        try{$sink.Write([IO.File]::ReadAllBytes($row.Value))}finally{$sink.Dispose()}
    }
}finally{$zip.Dispose()}
$zip=[IO.Compression.ZipFile]::OpenRead($z)
$hashes=[ordered]@{}
try{
    if($zip.Entries.Count -ne $items.Count){throw 'ZIP entry count mismatch'}
    foreach($e in $zip.Entries){
        if($e.FullName -cnotin $items.Keys -or $hashes.Contains($e.FullName) -or
           $e.FullName -match '(?i)\.(ps1|bat|cmd|exe|vbs|bak|com|msi|scr|js)($|\.)'){throw "Rejected entry: $($e.FullName)"}
        $stream=$e.Open()
        try{$hashes[$e.FullName]=(Get-FileHash -InputStream $stream).Hash}finally{$stream.Dispose()}
        if($hashes[$e.FullName] -cne (Get-FileHash -LiteralPath $items[$e.FullName]).Hash){throw 'Archive data mismatch'}
    }
}finally{$zip.Dispose()}
# Exercise the exact on-disk plugin tree, without copying player configs or save data.
$tree="$run\Game"
foreach($k in $live.Keys){
    # The current release in the real installation is never changed by packaging.
    # Active slot conflicts and the actual upgrade are checked separately.
    if($items.Contains($k)){continue}
    $new=Join-Path $tree $k
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($new))
    if($k.StartsWith('BepInEx/config/') -or !$k.EndsWith('.modkit.json')){
        # Represent non-pack files by a content fingerprint, not their private bytes.
        [IO.File]::WriteAllBytes($new,[Convert]::FromHexString($live[$k]))
    }else{Copy-Item -LiteralPath (Join-Path $Game $k) -Destination $new}
}
$pre=Snapshot $tree
function Stage{
    foreach($name in $items.Keys){if(Test-Path -LiteralPath (Join-Path $tree $name)){throw 'Collision'}}
    [IO.Compression.ZipFile]::ExtractToDirectory($z,$tree)
}
Stage
$after=Snapshot $tree
Assert-Same $pre $after $hashes.Count
foreach($name in $hashes.Keys){if($after[$name] -cne $hashes[$name]){throw "Entry mismatch: $name"}}
$refused=$false
try{Stage}catch{if($_.Exception.Message -ne 'Collision'){throw};$refused=$true}
if(!$refused){throw 'Reinstall collision not detected'}
Assert-Same $after (Snapshot $tree) 0
# Move only the two private directories to an isolated holding area.
$holding="$run\rollback"
[void][IO.Directory]::CreateDirectory($holding)
foreach($relative in @($kit,$plugin)){
    $src=(Resolve-Path -LiteralPath (Join-Path $tree $relative)).ProviderPath
    $dest=[IO.Path]::GetFullPath((Join-Path $holding $relative))
    if(!$src.StartsWith($tree+'\') -or !$dest.StartsWith($holding+'\') -or
       ($src -cne [IO.Path]::GetFullPath((Join-Path $tree $relative)))){throw 'Unsafe rehearsal path'}
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
    Move-Item -LiteralPath $src -Destination $dest
}
Assert-Same $pre (Snapshot $tree) 0
Assert-Same $hashes (Snapshot $holding) 0
Stage
Assert-Same $after (Snapshot $tree) 0
Assert-Same $live (Snapshot $Game) 0
$path=Join-Path $drop ([IO.Path]::GetFileName($z))
if((Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unsafe delivery path'}
Copy-Item -LiteralPath $z -Destination $path -Force
$digest=(Get-FileHash -LiteralPath $path).Hash
if($digest -cne (Get-FileHash -LiteralPath $z).Hash){throw 'Delivery mismatch'}
"Archive: $([IO.Path]::GetFileName($path)), $((Get-Item -LiteralPath $path).Length) bytes, SHA256 $digest"
"ZIP allowlist: $($hashes.Count)/$($items.Count) files matched, no scripts, backup files, third-party art or GLBs. Includes pinned SharpGLTF.Core + MIT notice."
"Staged install > duplicate rejection > isolated rollback > re-install: PASS ($($pre.Count) existing paths, config and non-pack files represented by fingerprints)."
"Live BepInEx/plugins + config hashes (excluding runtime plugin logs): $($live.Count)/$($live.Count) unchanged during rehearsal."
foreach($k in $hashes.Keys){"$($hashes[$k])  $k"}
