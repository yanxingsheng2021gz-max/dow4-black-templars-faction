using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace BlackTemplars;

internal static class Integrity
{
    internal const string Native="0D9BB04EAFC04D13FD4D30C9CCD1EA6B1A33DAD3E3CDCAE10D43EB1BAA45E900";
    internal const string Loader="77F7D7B90C1A842F05EF7135263FD644FD6E7DDAED740B61EE0B114F2FFDA4DC";
    internal const string Relative=@"DoW4.ModKit.Packs\BlackTemplars\blacktemplars.modkit.json";
    internal const string Build="7153.120364";
    internal static bool Same(string a,string b)=>string.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);
    internal static void Verify(string path,string hash)
    {
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        using var sha=SHA256.Create();
        if(Convert.ToHexString(sha.ComputeHash(stream))!=hash)throw new InvalidDataException("Unexpected build: "+Path.GetFileName(path));
    }
    internal static void Game(string root)
    {
        var v=File.ReadAllLines(Path.Combine(root,"..","version.txt"));
        if(v.Length<2 || v[0].Trim()!=Build+".2026-12-16T15-52-51" || v[1].Trim()!="2026_12_delivery_patch2")
            throw new NotSupportedException("Only Patch 2 / Steam 27447005 is supported.");
        Verify(Path.Combine(root,"GameAssembly.dll"),Native);
    }
    internal static void Peers(string plugins,string pack)
    {
        using var ours=JsonDocument.Parse(File.ReadAllBytes(pack));
        string id=ours.RootElement.GetProperty("id").GetString()!;
        static string Field(JsonElement node,string name){
            foreach(var p in node.EnumerateObject())if(p.Name.Equals(name,StringComparison.OrdinalIgnoreCase))return p.Value.ToString().Trim().ToLowerInvariant();
            return "";
        }
        foreach(var other in Directory.EnumerateFiles(plugins,"*.modkit.json",SearchOption.AllDirectories)){
            if(Same(other,pack))continue;
            if(new FileInfo(other).Length>16777216)throw new InvalidDataException("Unverified large peer pack.");
            using var doc=JsonDocument.Parse(File.ReadAllBytes(other),new JsonDocumentOptions{CommentHandling=JsonCommentHandling.Skip,AllowTrailingCommas=true});
            var root=doc.RootElement;
            bool conflict=Field(root,"id").Equals(id,StringComparison.OrdinalIgnoreCase);
            foreach(var prop in root.EnumerateObject().Where(p=>p.Name.Equals("ops",StringComparison.OrdinalIgnoreCase)&&p.Value.ValueKind==JsonValueKind.Array)){
                foreach(var op in prop.Value.EnumerateArray()){
                    if(op.ValueKind!=JsonValueKind.Object)continue;
                    conflict|=Field(op,"op")=="addfaction" && (Field(op,"id")=="blacktemplars" || (int.TryParse(Field(op,"value"),out int slot)&&slot==9));
                    conflict|=Field(op,"faction") is "blacktemplars" or "9" ||
                        Field(op,"unit").StartsWith("unit_bt_",StringComparison.Ordinal) ||
                        Field(op,"structure").StartsWith("bdg_bt_",StringComparison.Ordinal);
                }
            }
            if(conflict)throw new InvalidDataException("Slot 9 or private identity conflict: "+Path.GetFileName(other));
        }
    }
}
