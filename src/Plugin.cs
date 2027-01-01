using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace BlackTemplars;

// The early root only subscribes to the assembly event; no imperative ModKit load.
[BepInPlugin(Id,"Black Templars | Eternal Crusade","1.0.0")]
[BepInProcess("DawnOfWar4.exe")]
public sealed class Plugin:BasePlugin
{
    internal const string Id="00.yan.dow4.blacktemplars";
    private static Plugin? owner;
    private static Harmony? patches;
    private static bool armed;
    private static int hudFaults;
    internal static bool Chinese=>Preferences.Chinese;
    internal static bool OurPack=>Admission.Inside;
    internal static Assembly Kit {get;private set;}=null!;
    internal static string Pack=>Path.Combine(Paths.PluginPath,Integrity.Relative);
    internal static void Info(string message)=>owner?.Log.LogInfo(message);
    internal static void Warn(string message)=>owner?.Log.LogWarning(message);

    public override void Load()
    {
        owner=this;
        try{
            Integrity.Game(Paths.GameRootPath);
            Preferences.Bind(this);
            AppDomain.CurrentDomain.AssemblyLoad+=Observe;
            var loaded=AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(a=>a.GetName().Name=="DoW4.ModKit");
            if(loaded!=null)Attach(loaded);
            AddComponent<CrusadeView>();
            Info("1.0.0 | Patch 2 | lobby 9 | native Marine battle | Eternal Crusade");
        }catch(Exception e){Warn("Startup stopped: "+e.GetBaseException().Message);Unload();}
    }
    private static void Observe(object? sender,AssemblyLoadEventArgs args)
    {
        if(args.LoadedAssembly.GetName().Name=="DoW4.ModKit")Attach(args.LoadedAssembly);
    }
    private static void Attach(Assembly kit)
    {
        AppDomain.CurrentDomain.AssemblyLoad-=Observe;
        if(patches!=null)return;
        try{
            Integrity.Verify(kit.Location,Integrity.Loader);
            Kit=kit;
            var logger=kit.GetType("DoW4.ModKit.Plugin",true)!.GetField("Logger",AccessTools.all);
            if(logger==null || logger.GetValue(null)!=null)throw new InvalidOperationException("ModKit already loaded; no replay.");
            patches=new Harmony(Id);
            Admission.Install(patches);
            Roster.Install(patches);
            CommanderArt.Install(patches);
            ChampionCap.Install(patches);
            Drill.Install(patches);
            Session.Install(patches);
            NativeProduction.Install(patches);
            NativeProductionPanel.Install(patches);
            NativeNames.Install(patches);
            RecruitText.Install(patches);
            ChapterTechText.Install(patches);
            Wrath.Install(patches);
            WrathArt.Install(patches);
            Combat.Install(patches);
            Regalia.Install(patches);
            armed=true;
            Info("Loader adapters ready (DoW4.ModKit 0.5.0).");
        }catch(Exception e){
            Warn("Registration stopped: "+e.GetBaseException());
            armed=false;
            try{patches?.UnpatchSelf();}catch(Exception ex){Warn(ex.Message);}
        }
    }
    internal static void Update()
    {
        Preferences.Poll();
        if(!armed||!Admission.Registered)return;
        Roster.Tick();
        CommanderArt.Tick();
        NativeNames.Tick();
        if(!Session.Active)ChapterTechText.Clear();
        WrathArt.Tick();
        WrathFx.Tick();
        if(hudFaults<3){
            try{VowHud.Update();}
            catch(Exception e){
                hudFaults++;
                Warn("HUD paused: "+e.GetBaseException().Message);
                VowHud.Clear();
            }
        }
        if(!Session.Pending)hudFaults=0;
        Regalia.Update();
    }
    public override bool Unload()
    {
        AppDomain.CurrentDomain.AssemblyLoad-=Observe;
        armed=false;
        Session.End();
        WrathArt.Clear();
        WrathFx.Clear();
        ChapterTechText.Clear();
        NativeNames.Clear();
        CommanderArt.Clear();
        UiArt.Clear();
        VowHud.Clear();
        Regalia.Clear();
        Roster.Stop();
        patches?.UnpatchSelf();
        patches=null;
        owner=null;
        return true;
    }
}

public sealed class CrusadeView:MonoBehaviour
{
    private static int errors;
    public CrusadeView(IntPtr p):base(p){}
    public void LateUpdate()
    {
        try{ChapterTechText.DrawPopup();Regalia.LateVisuals();}
        catch(Exception e){if(errors++<3)Plugin.Warn("Late view: "+e.GetBaseException());}
    }
    public void Update()
    {
        try{Plugin.Update();}
        catch(Exception e){if(errors++<3)Plugin.Warn("View: "+e.GetBaseException());}
    }
}
