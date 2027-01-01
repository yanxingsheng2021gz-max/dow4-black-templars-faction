namespace BlackTemplars;

// Base chapter insignia stays the game's own blacktemplars decal. Only its pigments vary by role.
internal readonly record struct Palette(int Plate,int Shoulder,int Edge,int Crest,int Helmet,int Robe,int Cape,int Eye,int Metal)
{
    internal static Palette Of(Livery role)=>role switch{
        Livery.Initiate=>new(0x16181C,0xE6E0D2,0x141518,0x141518,0x16181C,0xC8B58A,0xC8B58A,0xC21814,0x7A8085),
        Livery.Veteran =>new(0x141518,0x141518,0x960C09,0x960C09,0x141518,0xC8B58A,0x650A0E,0xC21814,0xC4973D),
        Livery.Castellan=>new(0xA4161D,0x131419,0xC99A3E,0xF4E8CB,0xF4E8CB,0xE6D6B7,0x16181C,0xC21814,0xC99A3E),
        Livery.Marshal =>new(0xB4893E,0xE6E0D2,0xC99A3E,0x141518,0xB4893E,0xC8B58A,0x6A1014,0xC21814,0xC99A3E),
        Livery.Chaplain=>new(0x121316,0x121316,0x9BA1A6,0xEAE6DC,0xDED7C3,0xC8B58A,0x121316,0xC21814,0x9BA1A6),
        Livery.Duelist=>new(0x101216,0xF2E9D4,0xE2B456,0x101216,0x101216,0xE9D5A8,0x80131A,0xC21814,0xD6A449),
        _=>throw new System.ArgumentOutOfRangeException(nameof(role))
    };
    internal int? ColorFor(string slot)=>slot.ToLowerInvariant() switch{
        "primary" or "armor" or "armour" or "armorprimary" or "armourprimary" or "primarycamo" => Plate,
        "secondary" or "leftshoulder" or "rightshoulder" or "shoulderleft" or "shoulderright" or "shoulder" => Shoulder,
        "trim" or "bladeguardtrim" or "shouldertrim" => Edge,
        "helmet" or "helmetsergeant" or "veteranhelmet" or "veteranhelmetsergeant" => Helmet,
        "cloth" or "tabard" => Robe,
        "secondarycloth" or "cape" or "cloak" => Cape,
        "eyes" or "eyessergeant" or "visor" => Eye,
        "emblem" or "gold" or "brass" => Metal,
        _=>null
    };
}
