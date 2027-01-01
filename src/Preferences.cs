using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using KingArt.GameCore;
using KingArt.Localization.Public;

namespace BlackTemplars;

internal sealed class ConfigurationManagerAttributes
{
    public string Category="Eternal Crusade / 永恒远征";
    public string DispName="";
    public int Order;
}
internal static class Preferences
{
    internal static volatile bool Chinese=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="zh";
    private static ConfigEntry<string> language=null!;
    private static ConfigEntry<bool> tints=null!,external=null!,trim=null!;
    internal static bool Tints=>tints.Value;
    internal static bool External=>external.Value;
    internal static bool CutMesh=>trim.Value;
    private static long next;
    private static string previous="";

    internal static void Bind(Plugin p)
    {
        ConfigDescription Label(string title,string detail,int order,AcceptableValueBase? values=null)=>new(detail,values,
            new ConfigurationManagerAttributes{DispName=title,Order=order},"DoW4.MCM.AppliesImmediately");
        language=p.Config.Bind("Crusade","Language","auto",Label("Text / 文字",
            "auto: game text / 跟随游戏文字 | zh: 中文 | en: English",30,new AcceptableValueList<string>("auto","zh","en")));
        tints=p.Config.Bind("Crusade","ChapterPaint",true,Label("Chapter colours / 战团涂装",
            "Five role palettes on the default chapter scheme only. / 仅在默认黑堂涂装上区分五套配色。",25));
        external=p.Config.Bind("Crusade","ExternalParts",true,Label("External GLB / 外部精模",
            "Local assets only. Empty slots keep native gear. / 空槽保留游戏原装备。",20));
        trim=p.Config.Bind("Crusade","AllowPartCuts",false,Label("Private cuts / 允许局部替换",
            "Requires an external model and cutOriginal. / 仅对已有外部模型且明确要求替换的部位生效。",10));
        if(IL2CPPChainloader.Instance is {} chain)chain.Finished+=()=>Connect(p);
    }
    private static void Connect(Plugin plugin)
    {
        try{
            var entries=IL2CPPChainloader.Instance?.Plugins;
            if(entries==null||!entries.TryGetValue("com.cowboyjohn21.dow4.modmanager",out var m)||m.Instance==null)return;
            var api=m.Instance.GetType().GetMethod("GetMcmPresentationRegistration",new[]{typeof(int),typeof(int)});
            if(api?.Invoke(m.Instance,new object[]{1,1}) is not Func<object,ConfigEntryBase,IReadOnlyDictionary<string,object>,bool> register)return;
            int count=0;
            foreach(var entry in plugin.Config.Values)
                if(register(plugin,entry,new Dictionary<string,object>{{"CategoryOrder",10}}))count++;
            Plugin.Info("MCM entries: "+count);
        }catch(Exception ex){Plugin.Warn("MCM presentation: "+ex.GetBaseException().Message);}
    }
    internal static void Poll()
    {
        long now=Environment.TickCount64;
        if(now<next)return;
        next=now+500;
        string? tag=language.Value;
        if(tag=="auto"){
            try{
                if(ServiceLocator.Instance==null)return;
                tag=ServiceLocator.GetService<ILocalizationService>()?.CurrentTextLanguage?.LanguageId;
            }catch(Exception){return;}
        }
        if(string.IsNullOrWhiteSpace(tag)||previous==tag)return;
        previous=tag;
        Chinese=tag.StartsWith("zh",StringComparison.OrdinalIgnoreCase)||tag.Equals("cn",StringComparison.OrdinalIgnoreCase);
        Plugin.Info("Text: "+(Chinese?"zh":"en"));
    }
}
