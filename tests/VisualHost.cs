#nullable disable
global using BattleSlotId=System.Int32;
using System;
using System.Linq;
using System.Collections.Generic;
using Assets.Code.ArmyPainter;
using Assets.Code.ArmyPainter.Serialization;
using KingArt.BattleLib.Factions;
using KingArt.Dow.Pool;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Schemes=Il2CppSystem.Collections.Generic.List<Assets.Code.ArmyPainter.Serialization.ArmyPainterSchemeData>;

internal class Ref
{
    private static int next;
    public IntPtr Pointer=(IntPtr)(++next);
    public bool WasCollected=>false;
    public T TryCast<T>() where T:class=>this as T;
}
namespace Il2CppSystem.Collections.Generic{
    internal sealed class List<T>:System.Collections.Generic.List<T>{
        public IntPtr Pointer=new Ref().Pointer;
        public bool WasCollected=>false;
    }
}
namespace Il2CppInterop.Runtime.InteropTypes.Arrays{
    internal class Il2CppStructArray<T>{
        public T[] Items;
        public Il2CppStructArray(T[] items)=>Items=items;
        public int Length=>Items.Length;
        public Span<T> AsSpan()=>Items.AsSpan();
    }
}
namespace UnityEngine{
    internal record struct Color(float r,float g,float b,float a);
    internal record struct Color32(byte r,byte g,byte b,byte a);
    internal record struct Vector2(float x,float y);
    internal record struct Vector4(float x,float y,float z,float w);
    internal record struct Vector3(float x,float y,float z){
        public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator-(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator*(Vector3 a,float b)=>new(a.x*b,a.y*b,a.z*b);
        public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    }
    internal struct Quaternion{
        public static Vector3 operator*(Quaternion q,Vector3 v)=>v;
        public static Quaternion operator*(Quaternion q,Quaternion p)=>q;
        public static Quaternion Euler(float x,float y,float z)=>default;
    }
    internal static class Time{public static float unscaledTime;}
    internal class Object:Ref{
        internal static readonly List<Object> Resources=new();
        protected Object(){if(this is Mesh or Material or Texture2D)Resources.Add(this);}
        public string name;
        public bool Released;
        public static void Destroy(Object a){a.Released=true;}
        public static Mesh Instantiate(Mesh original)=>new(){Tris=original.Tris.ToArray(),vertexCount=original.vertexCount};
    }
    internal class GameObject:Object{
        public static int Created;
        public bool activeInHierarchy=true;
        public int layer;
        public Transform transform;
        public GameObject(string n){name=n;transform=new Transform{gameObject=this,name=n};Created++;}
        public void SetActive(bool b)=>activeInHierarchy=b;
        public MeshFilter Filter;
        public MeshRenderer Renderer;
        public T AddComponent<T>() where T:new(){
            var component=new T();
            if(component is MeshFilter filter)Filter=filter;
            if(component is MeshRenderer renderer)Renderer=renderer;
            return component;
        }
    }
    internal class Transform:Object{
        public GameObject gameObject;
        public Vector3 lossyScale=new(1,1,1),localScale=new(1,1,1),position,up=new(0,1,0);
        public bool IsChildOf(Transform root)=>root==this||parent?.IsChildOf(root)==true;
        public Quaternion rotation;
        public Transform parent;
        public readonly List<Transform> Children=new();
        public void SetParent(Transform t,bool same){
            parent?.Children.Remove(this);
            parent=t;t.Children.Add(this);
        }
        public object[] renderers=Array.Empty<object>();
        public T[] GetComponentsInChildren<T>(bool all)=>renderers.OfType<T>().ToArray();
    }
    internal enum MeshTopology{Triangles}
    internal struct BoneWeight{public int boneIndex0;public float weight0;}
    internal class Mesh:Object{
        public static int Created;
        public Mesh(){Created++;}
        public int vertexCount,subMeshCount=1;
        public bool isReadable=true;
        public BoneWeight[] boneWeights;
        public int[] Tris;
        public Il2CppStructArray<Vector3> vertices{set=>vertexCount=value.Length;}
        public Il2CppStructArray<Vector3> normals;
        public Il2CppStructArray<Vector4> tangents;
        public Il2CppStructArray<Vector2> uv;
        public void SetTriangles(Il2CppStructArray<int> a,int sub,bool recalc)=>Tris=a.Items;
        public Il2CppStructArray<int> GetTriangles(int i)=>new(Tris);
        public MeshTopology GetTopology(int i)=>MeshTopology.Triangles;
        public void RecalculateBounds(){}
        public void RecalculateTangents(){}
        public void RecalculateNormals(){}
    }
    internal class MeshFilter{public Mesh sharedMesh;}
    internal class MeshRenderer{public Material sharedMaterial;}
    internal class Collider{}
    internal class SkinnedMeshRenderer:Object{
        public Material[] sharedMaterials=Array.Empty<Material>();
        public Material sharedMaterial;
        public MaterialPropertyBlock Block=new();
        public void GetPropertyBlock(MaterialPropertyBlock target)=>target.Values=new(Block.Values);
        public void SetPropertyBlock(MaterialPropertyBlock input)=>Block.Values=input==null?new():new(input.Values);
        public Transform rootBone;
        public GameObject gameObject=new("Test renderer");
        public bool enabled=true;
        public Mesh sharedMesh;
        public Transform[] bones;
    }
    internal class MaterialPropertyBlock{
        public Dictionary<string,Color> Values=new();
        public bool isEmpty=>Values.Count==0;
        public void SetColor(string key,Color color)=>Values[key]=color;
        public Color GetColor(string key)=>Values.GetValueOrDefault(key);
    }
    internal class Shader:Object{
        public static bool Available=true;
        public bool isSupported=>true;
        public static Shader Find(string n)=>Available?new Shader():null;
    }
    internal class Material:Object{
        public Shader shader;
        public Material(Shader s){shader=s;}
        public bool HasProperty(string name)=>true;
        public void SetFloat(string k,float v){}
        public void SetTexture(string k,Texture2D t){}
        public void SetColor(string k,Color c){}
        public void EnableKeyword(string k){}
    }
    internal enum TextureFormat{RGBA32}
    internal class Texture2D:Object{
        public int width,height;
        public Texture2D(int w,int h,TextureFormat fmt,bool mip,bool linear){width=w;height=h;}
        public Il2CppStructArray<Color32> GetPixels32(int mip)=>new(new Color32[width*height]);
        public void Apply(bool mip,bool clear){}
        public void SetPixels32(Il2CppStructArray<Color32> data,int level){}
    }
    internal static class ImageConversion{
        // Retain the real GLB and embedded image validation, not Unity pixel decoding.
        public static bool LoadImage(Texture2D tex,Il2CppStructArray<byte> data,bool noRead){
            (tex.width,tex.height)=BlackTemplars.ImageLimits.Dimensions(data.Items);
            return true;
        }
    }
}
namespace Assets.Code.ArmyPainter.Serialization{
    internal class Map<T>:Dictionary<string,T>{public IntPtr Pointer=new Ref().Pointer;}
    internal enum MaterialColorType{MainColor}
    internal class SurfaceStyle:Ref{public Color Color;public float SmoothnessValue,MetallicValue;
        public void SetColor(Color c,MaterialColorType t)=>Color=c;}
    internal class Base:Ref{public Map<SurfaceStyle> _baseMaterialMapping=new();}
    internal struct DecalColors{public Color ColorR;}
    internal class Decal:Ref{
        public string Identifier="chapter",PickableDecalId="spm_blacktemplars_emblem",CustomDecalPattern="";
        public DecalColors DefaultColors,InvertedColors,OverrideColors;
        public int ColorOverrideMask=1;
    }
    internal class Decals:Ref{public Map<Decal> _definedDecals=new(){{"chapter",new()}};}
    internal class ArmyPainterSchemeData:Ref{
        public string Identifier;
        public KingArt.BattleLib.Config.Faction Faction=KingArt.BattleLib.Config.Faction.SpaceMarine;
        public Base BaseValues=new();
        public Decals DecalValues=new();
        public ArmyPainterSchemeData(string id){
            Identifier=id;
            foreach(var s in new[]{"Primary","Secondary","Trim","Helmet","BladeGuardTrim","Cloth","SecondaryCloth","Eyes","EyesSergeant","Visor"})
                BaseValues._baseMaterialMapping[s]=new SurfaceStyle{Color=new Color(.1f,.3f,.7f,1)};
        }
        public static bool Alias=false;
        public ArmyPainterSchemeData(ArmyPainterSchemeData other):this(other.Identifier){
            if(Alias)BaseValues=other.BaseValues;
            else foreach(var pair in other.BaseValues._baseMaterialMapping)
                BaseValues._baseMaterialMapping[pair.Key]=new SurfaceStyle{Color=pair.Value.Color};
            DecalValues._definedDecals["chapter"].Identifier=other.DecalValues._definedDecals["chapter"].Identifier;
        }
    }
}
namespace KingArt.BattleLib.Factions{
    internal readonly record struct FactionSchemeID(int Index,bool Dynamic);
    internal record ModelSchemeID(FactionSchemeID FactionScheme,string Archetype){
        public ModelSchemeID(BattleSlotId slot,string archetype):this(new FactionSchemeID(-100-slot,true),archetype){}
    }
}
namespace KingArt.Dow.Pool{
    internal enum VisibilityLOD { None,Low,Medium,High,Highest }
    internal class EntityInfo{public int EntityId;}
    internal class ModelInstance:Ref{
        public VisibilityLOD LODLevel=VisibilityLOD.Highest;
        public ModelSchemeID SchemeID=new(new FactionSchemeID(0,false),"default");
        public EntityInfo EntityInfo=new();
        public Transform transform=new GameObject("model").transform;
        public float ColliderHeight=2.3f;
        public bool UseStructureSimpleColors=false,RejectNext=false;
        public int Repaints=0;
        public void RefreshID(FactionSchemeID id){
            Repaints++;
            if(RejectNext){RejectNext=false;return;}
            SchemeID=new(id,SchemeID?.Archetype??"default");
        }
        public void RefreshID(int entityId,FactionSchemeID id,string name){}
        public void OnReturnInstance(){}
    }
}
namespace Assets.Code.Gameplay.Puppet{
    internal class Factory{
        public ArmyPainterSchemeService ArmyPainterSchemeService=new();
        public Index _modelFactory=new();
    }
    internal class Index { public Dictionary<int,ModelInstance> EntityIdToModelInstance=new(); }
    internal static class RunAndGunVisualPuppet{public static Factory PuppetFactory=new();}
}
namespace Assets.Code.ArmyPainter{
    internal class ArmyPainterSimpleColors{
        internal static int Writes;
        internal static Color Plate;
        private readonly Color primary;
        public ArmyPainterSimpleColors(Color a,Color b,Color c){primary=a;}
        public void Apply(Transform root){Writes++;Plate=primary;}
    }
    internal class SimpleColors{
        public int Count=0;
        public void Apply(Transform t){if(t==null)throw new Exception("missing structure transform");Count++;}
    }
    internal sealed class ArmyPainterSchemeService:Ref{
        public Schemes _dynamicSchemeList=new(),_customSchemes=new(),_builtInSchemes=new();
        public SimpleColors Colors=new();
        public int RefuseIndex=-1;
        public readonly Dictionary<int,ArmyPainterSchemeData> Players=new();
        public Func<int,ArmyPainterSchemeData,ArmyPainterSchemeData> Lookup;
        public ArmyPainterSchemeData GetSchemeFromBattleSlotConfig(KingArt.BattleLib.Config.BattleSetup setup,
            int slot,string archetype,bool custom)=>Players.GetValueOrDefault(slot);
        public bool TryGetSchemeColors(ModelSchemeID key,bool simple,out SimpleColors colors){
            colors=Colors;return true;
        }
        public bool TryGetScheme(ModelSchemeID k,out ArmyPainterSchemeData data){
            if(k.FactionScheme.Dynamic&&k.FactionScheme.Index<=-100){
                int side=-100-k.FactionScheme.Index;
                if(!Players.TryGetValue(side,out data))return false;
                if(Lookup!=null)data=Lookup(side,data);
                return true;
            }
            var list=k.FactionScheme.Dynamic?_dynamicSchemeList:_builtInSchemes;
            if(k.FactionScheme.Index<0||k.FactionScheme.Index>=list.Count||k.FactionScheme.Index==RefuseIndex){data=null;return false;}
            data=list[k.FactionScheme.Index];return true;
        }
    }
}
namespace KingArt.BattleLib.Config{
    internal enum Faction{SpaceMarine=1}
    internal class BattleSetup:Ref{
        public int BattleSlotId=1;
        public Faction ChosenFaction=Faction.SpaceMarine;
        public string SetSchemeIdentifier="blacktemplars",SubFactionOverride="blacktemplars";
        public bool TryGetBattleSlotByID(int id,out BattleSetup slot){slot=this;return BattleSlotId==id;}
    }
}
namespace Assets.Code.Gameplay.Structures{
    internal record Puppet(int EntityId,ModelInstance ModelInstance);
    internal class StructureSystem:Ref{
        public Dictionary<int,Puppet> Registry=new();
        public void GetBattleSlotStructuresEntityIds(int id,List<int> dst)=>dst.AddRange(Registry.Keys);
        public bool TryGetStructurePuppet(int id,out Puppet p)=>Registry.TryGetValue(id,out p);
    }
}
namespace KingArt.BattleLib{
    internal class Battle{public Config.BattleSetup BattleSetup=new();}
    internal class Actor{
        public string Identifier;
        public int BattleSlotId=1,EntityId;
        public bool IsAttachedToAnotherUnit=false,IsAnotherUnitAttached=false;
        public int AttachedToUnitEntityId=-1,AttachedUnitEntityId=-1;
        public List<int> AttachedMemberIds=new();
        public List<int> MemberIds=new();
    }
    internal class Actors{
        public Dictionary<int,Actor> Items=new();
        internal Dictionary<int,int> SquadOf=new();
        internal Dictionary<int,int> Vehicles=new();
        internal HashSet<int> Structures=new();
        public bool IsStructure(int id,out int key){key=id;return Structures.Contains(id);}
        public Actor GetStructureActor(int key)=>Items[key];
        public bool IsVehicle(int id)=>Vehicles.ContainsKey(id);
        public int GetUnitEntityIdByVehicleEntityId(int id)=>Vehicles[id];
        public List<int> GetAllUnitEntityIDs()=>Items.Keys.Where(k=>IsUnit(k,out _)).ToList();
        public bool TryGetActor(int id,out Actor a)=>Items.TryGetValue(id,out a);
        public bool IsUnit(int id,out int key){key=id;return Items.ContainsKey(id)&&!SquadOf.ContainsKey(id)&&!Structures.Contains(id)&&!Vehicles.ContainsKey(id);}
        public bool TryGetUnitEntityId(int id,out int key)=>SquadOf.TryGetValue(id,out key);
        public Actor GetUnitActor(int id)=>Items[id];
    }
    internal class BattleView{
        public int LocalPlayerBattleSlotId=1;
        public Actors EntitySystemActor=new();
        public Actors UnitSystemActor=>EntitySystemActor;
        public Actors StructureSystemActor=>EntitySystemActor;
        public Assets.Code.Gameplay.Structures.StructureSystem _structureSystem=new();
    }
}
namespace HarmonyLib{
    internal sealed class HarmonyMethod{public HarmonyMethod(Type t,string key){}}
    internal class Harmony{public void Patch(object m,HarmonyMethod prefix=null,HarmonyMethod postfix=null){}}
    internal static class AccessTools{internal static object Method(Type t,string m,Type[] args)=>new object();}
}
namespace BlackTemplars{
    internal static class Session{
        public static int Slot=1;
        public static KingArt.BattleLib.Battle Battle=new();
        public static string Hero=Roster.Helbrecht;
        public static bool Active=true,Pending=true;
        public static Vows Orders=new();
        public static KingArt.BattleLib.BattleView View=new();
    }
    internal class Vows{}
    internal static class Preferences{public static bool External=true,CutMesh=false,Tints=true;}
    internal static class Plugin{
        public static readonly System.Collections.Generic.List<string> Messages=new();
        public static void Info(string msg)=>Messages.Add(msg);
        public static void Warn(string msg)=>Messages.Add(msg);
    }
}
namespace BepInEx{
    internal static class Paths { internal static string PluginPath; }
}
