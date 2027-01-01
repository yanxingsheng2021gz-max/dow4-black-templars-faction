param([string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4')
$ErrorActionPreference='Stop'
function Run([string]$script,[string[]]$options=@()){
    & pwsh -NoLogo -NoProfile -File (Join-Path $PSScriptRoot $script) @options
    if($LASTEXITCODE -ne 0){throw "Failed: $script $options"}
}
$tests="$PSScriptRoot\tests"
$dll="$PSScriptRoot\bin\BlackTemplars.dll"
$baseline=@('-Game',$Game)
function SourceStamp {
    $names=@("$PSScriptRoot\src","$PSScriptRoot\Content","$PSScriptRoot\lib")
    $files=@(Get-ChildItem -LiteralPath $names -File -Recurse | Sort-Object FullName | ForEach-Object FullName)
    $files+=@("$PSScriptRoot\README.md","$PSScriptRoot\GLB_DROPIN_SPEC.md","$PSScriptRoot\Build.ps1","$PSScriptRoot\Package.ps1")
    $data=[Text.Encoding]::ASCII.GetBytes(((Get-FileHash -LiteralPath $files -Algorithm SHA256).Hash -join ':'))
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($data))
}
$first=SourceStamp
$qa=[IO.Path]::GetFullPath("$PSScriptRoot\..\verify5")
$py='python'
foreach($f in 'ability','scratch'){[void][IO.Directory]::CreateDirectory("$qa\$f")}
Run 'tests\PortraitTests.ps1'
Run '..\verify5\progression\Verify.ps1' $baseline
Run 'tests\AbilityTests.ps1' $baseline
Run 'tests\EconomyTests.ps1' $baseline
Run '..\verify5\quote-review\PriceABI.ps1' $baseline
& $py -B "$qa\quote-review\Counterexamples.py" "$PSScriptRoot\Content\blacktemplars.modkit.json"
if($LASTEXITCODE -ne 0){throw 'Price and refund evidence check failed'}
Run '..\verify5\ability\Interop.ps1' @('-Tree',$PSScriptRoot)
Run '..\verify5\cards\Contracts.ps1' $baseline
Run '..\verify5\cards\Behavior.ps1' @('-SourceRoot',$PSScriptRoot)
Run '..\verify5\cards\BuildArt.ps1' ($baseline+@('-All','-VerifyKit','-SourceRoot',$PSScriptRoot))
& $py -B "$qa\cards\layout.py"
if($LASTEXITCODE -ne 0){throw 'Sprite and prefab validation failed'}
& $py -B "$tests\OpeningData.py" '$env:DOW4_DEPS_DIR' "$PSScriptRoot\Content\blacktemplars.modkit.json"
if($LASTEXITCODE -ne 0){throw 'Opening validation failed'}
foreach($section in 'Host','Roster','Combat'){Run 'Build.ps1' ($baseline+@('-Only',$section,'-CheckOnly'))}
Run 'Build.ps1' $baseline
$expected=(Get-FileHash -LiteralPath $dll).Hash
Run 'Build.ps1' $baseline
if($expected -cne (Get-FileHash -LiteralPath $dll).Hash){throw 'Non-deterministic binary'}
"Rebuild matched: $expected"
Run 'tests\Binary.ps1' $baseline
Run 'tests\Host.ps1' $baseline
Run '..\field3\native-production\Behavior.ps1'
Run '..\field3\native-production\panel\Check.ps1' $baseline
Run '..\field3\native-recruit\Check.ps1'
Run '..\field3\native-names\Behavior.ps1' @('-Content',"$PSScriptRoot\Content\blacktemplars.modkit.json")
Run '..\field3\native-wrath\Cases.ps1'
Run '..\field3\native-wrath-ui\Behavior.ps1'
Run '..\field3\wrath-fx\Verify.ps1'
Run '..\field3\native-research\CheckTech.ps1'
Run '..\field3\native-tech-text\Check.ps1' $baseline
Run '..\field3\native-names\Compile.ps1' $baseline
foreach($test in 'RosterTests','ChampionTests','CombatHarness','VisualTests','Probes','MusterTests','MusterIL'){
    Run "tests\$test.ps1"
}
foreach($order in 'Before','After','Alone'){
    "Kit / Ultramar: $order"
    Run 'tests\KitLoad.ps1' ($baseline+@('-CheckHost','-Ultramar',$order))
}
$negative=& pwsh -NoProfile -File "$tests\KitLoad.ps1" -Game $Game -Ultramar Alone -NoAdapter 2>&1
if(!$LASTEXITCODE -or (($negative | Out-String) -notmatch 'audited build')){throw "Negative control inconclusive: $negative"}
'Negative control: stock Kit rejected an unadapted Patch 2 pack as expected.'
Run 'tests\coexist\GateCross.ps1'
Run 'tests\coexist\Heroes.ps1'
Run '..\verify5\vows\CheckLayout.ps1'
if((SourceStamp) -cne $first){throw 'A release input changed while validating. Restart full validation.'}
Run 'Package.ps1' $baseline
$zip=[IO.Path]::GetFullPath("$PSScriptRoot\..\..\outputs\BlackTemplars-1.0.0.zip")
$testFolder=[IO.Path]::GetFullPath("$PSScriptRoot\..\verify5\scratch\package-$([guid]::NewGuid().ToString('N'))")
[IO.Compression.ZipFile]::ExtractToDirectory($zip,$testFolder)
$install="$testFolder\BepInEx\plugins"
$inside="$install\DoW4.ModKit.Packs\BlackTemplars\blacktemplars.modkit.json"
$binary="$install\BlackTemplars\BlackTemplars.dll"
if((Get-FileHash -LiteralPath $binary).Hash -cne $expected){throw 'Unpacked binary mismatch'}
'Unpacked V1.0:'
Run 'tests\PortraitTests.ps1' @('-Plugins',$install)
Run 'tests\EconomyTests.ps1' ($baseline+@('-Pack',$inside))
Run 'tests\CombatHarness.ps1' @('-Pack',$inside)
Run 'tests\Binary.ps1' ($baseline+@('-File',$binary,'-Pack',$inside))
Run 'tests\KitLoad.ps1' ($baseline+@('-Pack',$inside,'-CheckHost','-Ultramar','Before'))
Run 'tests\DropTests.ps1' ($baseline+@('-Package',$zip))
Run 'tests\Net6Drop.ps1' ($baseline+@('-Package',$zip))
Run 'tests\coexist\Both.ps1' ($baseline+@('-Package',$zip,'-WithArt'))
if((SourceStamp) -cne $first){throw 'Source drift after packaging.'}
"Verified release inputs (source, art, library, documents, build): $first"
'PASS: offline only. No deployment, launch, network session or upload.'
