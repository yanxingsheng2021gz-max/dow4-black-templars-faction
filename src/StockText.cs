using KingArt.Localization.Internal;
using KingArt.Localization.Public;

namespace BlackTemplars;

// Patch 2's Localize wrapper constructs an invalid Il2CppStructArray<TextReplacement>.
// Read the stock string through the game's text manager, without formatting arguments.
internal static class StockText
{
    internal static string Read(ILocalizationService? service,string key)
    {
        if(service==null || string.IsNullOrWhiteSpace(key))return "";
        var manager=service.TryCast<LocalizationService>()?._textManager;
        return manager!=null && manager.HasKey(key,true)?manager.LocalizeString(key,"",true)??"":"";
    }
}
