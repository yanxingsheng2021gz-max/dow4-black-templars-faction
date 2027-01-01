$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '..\src'
$files=@('RosterRules','Roster','RosterRegistry','RosterCommissions','Triad','Integrity','ChampionCap')|ForEach-Object {"$src\$_.cs"}
$files+=@("$PSScriptRoot\RosterHost.cs","$PSScriptRoot\RosterCases.cs","$PSScriptRoot\TriadHost.cs","$PSScriptRoot\TriadCases.cs","$PSScriptRoot\RosterAuditStandin.cs")
Add-Type -Path $files -CompilerOptions '/nullable:enable'
$n=[BlackTemplars.RosterCases]::Run("$PSScriptRoot\..\Content\blacktemplars.modkit.json")
"Roster: $n checks on production callbacks with simulated registry, menu, battle and condition data."
"Triad: $([BlackTemplars.TriadCases]::Run()) checks on paired gates, orders, native primary occupancy, rehire and cap; two valid fixed-primary routes, 128 S1/S2 layouts, simulated data."
