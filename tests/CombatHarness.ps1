param([string]$Pack=(Join-Path $PSScriptRoot '../Content/blacktemplars.modkit.json'))
$ErrorActionPreference = 'Stop'
# No game runtime or installed plugin is loaded by this process.
$inputs = @('Combat.cs','CombatStats.cs','CombatRules.cs','RosterRules.cs','Triad.cs') |
    ForEach-Object { Join-Path "$PSScriptRoot/../src" $_ }
Add-Type -Path ($inputs + "$PSScriptRoot/CombatHarness.cs" + "$PSScriptRoot/CombatTransitions.cs") -CompilerOptions '/nullable:enable'
"Combat offline integration: $([BlackTemplars.CombatHarness]::Run()) assertions"
"Combat eligibility: $([BlackTemplars.CombatHarness]::VerifyMenu((Get-Item -LiteralPath $Pack).FullName)) assertions; 4 private sidegrades, 3 native recruits (including local Outrider sidegrade), 18-unit range and targeting, aura/vow isolation."
