$ErrorActionPreference='Stop'
$src="$PSScriptRoot\..\src"
Add-Type -Path @("$src\Opening.cs","$src\NativeReadback.cs","$src\RosterRules.cs","$src\Triad.cs","$PSScriptRoot\ProbeCases.cs","$PSScriptRoot\ProbeNative.cs") -CompilerOptions '/nullable:enable'
"Opening observer: $([BlackTemplars.ProbeCases]::Run()) tests; native menus, S1/S2, CP and research, 3/30/90/180s, 16/30/60Hz, 0/1/2 primaries and slot isolation (simulated host)."
