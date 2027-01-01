param([string]$Game='D:\Steam\steamapps\common\DawnOfWar4\DawnOfWar4')
$ErrorActionPreference='Stop'
$src="$PSScriptRoot\..\src"
$cs=@('Rules','Integrity','NativeChapter','Session','Rail','CombatRules','Triad') | ForEach-Object { "$src\$_.cs" }
$cs+=@("$PSScriptRoot\CombatTests.cs","$PSScriptRoot\Host.cs")
Add-Type -Path $cs -CompilerOptions '/nullable:enable'
[BlackTemplars.HostChecks]::Run($Game,"$PSScriptRoot\..\Content\blacktemplars.modkit.json","$PSScriptRoot\..\..\verify5\scratch\host-$([guid]::NewGuid().ToString('N'))")
