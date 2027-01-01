$ErrorActionPreference='Stop'
$src="$PSScriptRoot\..\src"
Add-Type -Path @("$src\Triad.cs","$src\ChapterCommands.cs","$PSScriptRoot\Commands.cs") -CompilerOptions '/nullable:enable'
[BlackTemplars.CommandChecks]::Run()
