param([string]$UM=(Join-Path $env:USERPROFILE 'Documents\Codex\2026-12-17\chatgpt-conversation-6b12f3c0-88ac-83ec-955b\work\Ultramar-2.0.7-source'))
$ErrorActionPreference='Stop'
# Adapt only the test host's missing properties and empty methods in memory.
# Compile the actual two production registry implementations on that single host.
$tests=[IO.Path]::GetFullPath("$PSScriptRoot\..")
$src=[IO.Path]::GetFullPath("$tests\..\src")
$mock=[IO.File]::ReadAllText("$tests\RosterHost.cs")
$mock=$mock.Replace('internal AbstractSystemData(){}','internal bool RevivingAllowed=>true; internal float ReviveTime=>10; internal float ReviveRadius=>10; internal AbstractSystemData(){}')
$mock=$mock.Replace('internal bool IsHeroUnit=true,IsMeleeSpecialist;', 'internal float RequisitionUpkeep=>1; internal bool IsHeroUnit=true,IsMeleeSpecialist;')
$mock=$mock.Replace('internal HarmonyMethod(Type t,string key){}','internal HarmonyMethod(Type t,string key){} internal HarmonyMethod(MethodInfo m){}')
$mock=$mock.Replace('internal void MakeSelectable(){} internal void EnsureHeroes(){}','internal static void MakeSelectable(Faction f,IEnumerable<string> a,string origin){} internal static string EnsureHeroes(ScenarioConfig c,object rule)=>"";')
$mock=$mock.Replace('internal void Preflight(){}','internal static bool Preflight(Faction f,out string why){why="";return true;}')
$trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mock))
$sources=@(
    "$src\Triad.cs","$src\RosterCommissions.cs","$src\RosterRules.cs","$src\RosterRegistry.cs","$src\Roster.cs",
    "$tests\TriadHost.cs","$tests\RosterAuditStandin.cs","$PSScriptRoot\Heroes.cs",
    "$UM\heroes\V2HeroRegistry.cs","$UM\heroes\V2HeroKit.cs","$UM\heroes\V2HeroIdentity.cs","$UM\heroes\V2Heroes.cs"
)
foreach($file in $sources){
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file),$null,(Split-Path $file -Leaf)))
}
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($d in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)){
    if((Split-Path $d -Leaf) -match '^(System[.]|netstandard|mscorlib)'){$refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($d))}
}
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$opts=$opts.WithNullableContextOptions([Microsoft.CodeAnalysis.NullableContextOptions]::Enable)
$dll=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('BothRosters',$trees,$refs,$opts)
$ms=[IO.MemoryStream]::new()
try{
    $result=$dll.Emit($ms)
    if(!$result.Success){$result.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString;throw 'Fixture compilation failed'}
    $a=[Reflection.Assembly]::Load($ms.ToArray())
    $a.GetType('Check.Cross').GetMethod('Run').Invoke($null,$null)
}finally{$ms.Dispose()}
