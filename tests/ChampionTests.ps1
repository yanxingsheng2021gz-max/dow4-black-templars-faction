$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '..\src'
Add-Type -Path @("$src\Integrity.cs","$src\Triad.cs","$src\ChampionCap.cs","$src\Drill.cs","$PSScriptRoot\ChampionTests.cs") -CompilerOptions '/nullable:enable'
"Champion: $([BlackTemplars.ChampionTests]::Run()) checks passed (real callbacks, simulated Kit and game hosts)."
