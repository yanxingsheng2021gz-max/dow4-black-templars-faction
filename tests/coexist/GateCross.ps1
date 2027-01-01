param([string]$UM=(Join-Path $env:USERPROFILE 'Documents\Codex\2026-12-17\chatgpt-conversation-6b12f3c0-88ac-83ec-955b\work\Ultramar-2.0.7-source'))
$ErrorActionPreference='Stop'
$src=[IO.Path]::GetFullPath("$PSScriptRoot\..\..\src")
# Keep the other project's production files intact. Its host double lacks
# the native slot lookup and a way to inject a rejected write after staging.
$mock=[IO.File]::ReadAllText("$UM\bootstrap\tests\ConversionMocks.cs")
$mock=$mock.Replace('public List<Slot> Slots=new();',@'
public List<Slot> Slots=new();
public bool TryGetBattleSlotByID(BattleSlotId id,out Slot row){
    row=Slots.Find(x=>x.BattleSlotId==id);return row!=null;
}
'@)
$mock=$mock.Replace('public Faction ChosenFaction;',@'
public bool RejectConversion;
private Faction faction;
public Faction ChosenFaction {
    get=>faction;
    set{
        faction=value;
        if(RejectConversion && value==Faction.SpaceMarine)throw new InvalidOperationException("simulated slot rejection");
    }
}
'@)
$sources=@(
    "$UM\bootstrap\V2AiSlots.cs","$UM\bootstrap\SkirmishChapter.cs",
    "$src\NativeChapter.cs","$src\Session.cs","$src\Rules.cs","$src\Triad.cs","$PSScriptRoot\GateCross.cs"
)
$trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mock,$null,'ConversionMocks.cs'))
foreach($file in $sources){
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file),$null,(Split-Path $file -Leaf)))
}
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($path in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)){
    if((Split-Path $path -Leaf) -match '^(System[.]|netstandard|mscorlib)'){$refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))}
}
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$opts=$opts.WithNullableContextOptions([Microsoft.CodeAnalysis.NullableContextOptions]::Enable)
$dll=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('BothChapters',$trees,$refs,$opts)
$ms=[IO.MemoryStream]::new()
try{
    $result=$dll.Emit($ms)
    $issues=@($result.Diagnostics|Where-Object Severity -in 'Error','Warning')
    if(!$result.Success -or $issues.Count){$issues|ForEach-Object ToString;throw 'Fixture compilation failed'}
    [Reflection.Assembly]::Load($ms.ToArray()).GetType('MatchCross').GetMethod('Run').Invoke($null,$null)
}finally{$ms.Dispose()}
