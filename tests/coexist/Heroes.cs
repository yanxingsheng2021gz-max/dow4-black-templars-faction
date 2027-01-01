using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.Data;
using Il2CppInterop.Runtime.InteropTypes;
using HarmonyLib;

namespace Ultramar
{
    internal static class V2Kit {internal static bool Ready=>true; internal static bool Loading=>true;}
    internal static class V2Status {internal static bool Chinese;}
    internal static partial class V2Heroes
    {
        internal static void Activate(){
            Install(typeof(V2Heroes).Assembly,new Harmony(),s=>{},s=>{});
            IEnumerable<string> menu=Array.Empty<string>();
            SupplyHeroes((Faction)7,ref menu,"ultramarines");
            if(menu.Count()!=2)throw new Exception("UM picker failed");
        }
    }
}
namespace BlackTemplars
{
    internal static partial class Roster
    {
        internal static void Activate(){
            Install(new Harmony());
            var menu=(IEnumerable<string>)Array.Empty<string>();
            SupplyHeroes((Faction)9,ref menu,"blacktemplars");
            if(!menu.SequenceEqual(new[]{Helbrecht}))throw new Exception("BT single primary picker failed");
            foreach(int slot in new[]{1,7,8}){
                IEnumerable<string> foreign=new[]{"foreign"};
                SupplyHeroes((Faction)slot,ref foreign,"blacktemplars");
                if(foreign.Single()!="foreign")throw new Exception("BT claimed foreign lobby");
            }
            uiThread=Environment.CurrentManagedThreadId;
        }
        internal static bool Confirm()=>EnsureHeroes();
    }
}
namespace Check
{
    using Ultramar;
    using BlackTemplars;
    public static class Cross
    {
        static readonly string[] manual={"unit_spm_termcptuniq_default","unit_spm_chflibruniq_default","unit_spm_phoboscptuniq_default","unit_spm_chaplainuniq_default"};
        static readonly string[] blue={"unit_um_calgar","unit_um_tigurius"};
        static readonly string[] black={"unit_bt_helbrecht"};
        const string Green="unit_da_registry_sentinel";
        static int count;
        static void Demand(bool ok,string detail){if(!ok)throw new InvalidOperationException(detail);count++;}
        static UnitData Stock(string name){
            var card=new UnitData{Identifier=name,DisplayName=name};
            UnitData.DataByName.Add(name,card);
            var u=card.SimulationData;
            var parts=new IAbstractSystemData[]{new HeroData(),new UIEntityData(),new ReviverData(),new UpgradeSlotsData()};
            foreach(var part in parts){
                part.SimulationData=new AbstractSystemData();
                u.SystemData.Add(part.SimulationData);
            }
            foreach(var part in parts.Reverse())card.UnitySystemData.Add(part);
            u.Register(name);
            return card;
        }
        static void Round(bool blueFirst,bool blueStopFirst,bool induce,bool zh){
            var originals=manual.Select(Stock).ToArray();
            var green=Stock(Green);
            green.SimulationData.Faction=(Faction)8;
            var initial=originals.Select(c=>(c.Pointer,c.SimulationData.Pointer,c.UnitySystemData.Pointer,c.SimulationData.SystemData.Pointer)).ToArray();
            Plugin.Chinese=zh;V2Status.Chinese=!zh;
            V2Heroes.Activate();
            Roster.Activate();
            void Verify(bool hasBlue,bool hasBlack){
                var rows=UnitData.DataByName;
                var sims=UnitSimulationData.DataByName;
                int n=manual.Length+1+(hasBlue?blue.Length:0)+(hasBlack?black.Length:0);
                Demand(rows.Count==n && sims.Count==n && UnitSimulationData.SortedData.Writable.Count==n,"registry size");
                var expected=manual.Append(Green).Concat(hasBlue?blue:Array.Empty<string>()).Concat(hasBlack?black:Array.Empty<string>()).ToArray();
                Demand(expected.All(key=>rows.ContainsKey(key)&&sims.ContainsKey(key)),"roster membership");
                Demand(rows[Green]==green&&sims[Green]==green.SimulationData&&green.DisplayName==Green,"DA sentinel mutated");
                Demand(!rows.ContainsKey("unit_bt_grimaldus")&&!rows.ContainsKey("unit_bt_castellan"),"extra lobby hero");
                Demand(sims.Values.Select(v=>v.Pointer).Distinct().Count()==n,"sim alias");
                Demand(rows.Values.Select(v=>v.Pointer).Distinct().Count()==n,"card alias");
                var components=new HashSet<IntPtr>();
                foreach(var key in expected){
                    var c=rows[key];
                    var s=sims[key];
                    Demand(c.SimulationData.Pointer==s.Pointer&&c.Identifier==key&&s.Identifier==key,"wrong linked id "+key);
                    Demand((int)c.Faction==(blue.Contains(key)?7:black.Contains(key)?9:key==Green?8:(int)Faction.SpaceMarine),"wrong faction "+key);
                    for(int i=0;i<4;i++){
                        var v=c.UnitySystemData[i];
                        Demand(components.Add(v.Pointer),"shared UI component "+key);
                        var sim=s.SystemData[3-i];
                        Demand(components.Add(sim.Pointer),"shared simulation component "+key);
                        Demand(v.TryCast<IAbstractSystemData>()!.SimulationData.Pointer==sim.Pointer,"wrong owner "+key);
                    }
                }
                for(int i=0;i<4;i++){
                    var card=rows[manual[i]];
                    Demand((card.Pointer,card.SimulationData.Pointer,card.UnitySystemData.Pointer,card.SimulationData.SystemData.Pointer)==initial[i] &&
                       card.DisplayName==manual[i],"stock card changed");
                }
                if(hasBlue)Demand(rows[blue[0]].DisplayName==(!zh?"马纽斯·卡尔加":"Marneus Calgar"),"UM language");
                if(hasBlack)Demand(rows[black[0]].DisplayName==(zh?"大元帅海尔布雷希特":"High Marshal Helbrecht"),"BT language");
                Demand(DoW4.ModKit.Data.ComponentEntry.Balance==4*(n-manual.Length-1),"component record leak");
            }
            bool First()=>blueFirst?V2Heroes.EnsureRegistered():Roster.Confirm();
            bool Second()=>blueFirst?Roster.Confirm():V2Heroes.EnsureRegistered();
            Demand(First(),"first registration");
            Verify(blueFirst,!blueFirst);
            if(induce){
                Plugin.Fault=blueFirst?black[0]:blue[1];
                Demand(!Second(),"injected second registration should fail");
                Verify(blueFirst,!blueFirst);
                Plugin.Fault="";
            }
            Demand(Second()&&First(),"both registered");
            Verify(true,true);
            if(blueStopFirst)V2Heroes.Stop();else Roster.Stop();
            Verify(!blueStopFirst,blueStopFirst);
            if(!blueStopFirst)V2Heroes.Stop();else Roster.Stop();
            Verify(false,false);
            UnitData.DataByName.Clear();UnitSimulationData.DataByName.Clear();UnitSimulationData.SortedData.Writable.Clear();
        }
        public static string Run(){
            count=0;
            for(int i=0;i<16;i++)Round((i&1)!=0,(i&2)!=0,(i&4)!=0,(i&8)!=0);
            return $"PASS: 16 joint hero registration/unload cases, shared captain donor, fixed Marshal picker, DA slot sentinel, opposite languages, both orders and 8 simulated publication failures. {count} item-level checks. Registry and native handles are mocks.";
        }
    }
}
