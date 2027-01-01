using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Data;
using KingArt.Data;
using KingArt.ListWrapper;
using Cards=KingArt.Data.AbstractScriptableData<KingArt.Data.UnitData>;
using Units=KingArt.BattleLib.Data.AbstractSimulationData<KingArt.BattleLib.Data.UnitSimulationData>;
using Part=KingArt.BattleLib.Data.AbstractSystemData;
using Native=Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase;
using UnityObject=UnityEngine.Object;

namespace BlackTemplars;

// Only the lobby uses the private hero card. The battle uses the original
// Terminator Captain, preserving native hero and reinforcement handling.
internal static partial class Roster
{
    private sealed record Officer(string Id,UnitSimulationData Unit,UnitData Card);
    private static readonly List<Officer> owned=new();
    private static readonly Stack<Action> rollback=new();
    private static volatile bool published;
    private static bool configuring,failed,lastChinese;
    private static int attempts;
    private static MethodInfo real=null!,clone=null!,bind=null!,tags=null!,owners=null!,add=null!,remove=null!,verify=null!;
    private static ConstructorInfo createEntry=null!;
    private static void BindRegistry()
    {
        real=Method("Data.EffectTree","AsRealType");
        clone=Method("Data.EffectTree","CloneAs");
        bind=Method("Visuals.Texts","BindCloneUi");
        tags=Method("Data.UnitClones","DropStarterTags");
        owners=Method("Data.ComponentEntry","SnapshotOwners");
        createEntry=owners.DeclaringType!.GetConstructors(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public)
            .Single(c=>c.GetParameters().Length==5);
        add=Method("Data.ComponentEntry","Add");
        remove=Method("Data.ComponentEntry","Remove");
        verify=Method("Data.ComponentEntry","Verify");
    }
    private static Native Real(Native item)
    {
        if(real.Invoke(null,new object[]{item}) is not Native result || result.Pointer==IntPtr.Zero ||
           result.Pointer!=item.Pointer)throw new InvalidOperationException("Unknown commander component.");
        return result;
    }
    private static Native PrivateCopy(Native original)
    {
        var input=Real(original);
        if(clone.Invoke(null,new object[]{input}) is not Native copy || copy.Pointer==IntPtr.Zero ||
           copy.Pointer==original.Pointer || copy.GetType()!=input.GetType())
            throw new InvalidOperationException("Unsafe component clone.");
        return copy;
    }
    private static bool DonorAvailable(string donor,out UnitSimulationData source,out UnitData card)
    {
        card=null!;
        return Units.TryGetEntry(donor,out source) && source!=null && source.Identifier==donor && source.IsHeroUnit &&
            source.Faction==Faction.SpaceMarine && source.SystemData?.Count is >0 and <=64 &&
            Cards.TryGetData(donor,out card) && card!=null && card.Identifier==donor &&
            card.SimulationData?.Pointer==source.Pointer && card.UnitySystemData?.Count is >0 and <=64;
    }
    private static bool Indexed(string key,UnitSimulationData? expected)
    {
        var sorted=Units.SortedData.Writable;
        int n=0;
        for(int i=0;i<sorted.Count;i++){
            var row=sorted[i];
            if(row==null || row.Identifier!=key)continue;
            if(expected==null || row.Pointer!=expected.Pointer || ++n>1)return false;
        }
        return n==(expected==null?0:1);
    }
    private static bool Live(Officer item,out bool absent)
    {
        bool sim=Units.TryGetEntry(item.Id,out var u) && u!=null;
        bool card=Cards.TryGetData(item.Id,out var v) && v!=null;
        absent=!sim&&!card;
        if(sim && u!.Pointer!=item.Unit.Pointer || card && v!.Pointer!=item.Card.Pointer){
            failed=true;
            throw new InvalidOperationException("Commander ID is now owned by another provider: "+item.Id);
        }
        return sim && card && u!.IsHeroUnit && (int)u.Faction==Slot && u.Identifier==item.Id &&
            v!.Identifier==item.Id && v.SimulationData?.Pointer==u.Pointer && (int)v.Faction==Slot;
    }
    private static void Withdraw()
    {
        published=false;
        while(rollback.Count>0){
            try{rollback.Pop()();}
            catch(Exception e){failed=true;Notice("withdraw",e.GetBaseException().Message);}
        }
        owned.Clear();
    }
    private static bool EnsureHeroes()
    {
        if(!declared || failed || configuring)return false;
        if(Environment.CurrentManagedThreadId!=uiThread)return published;
        if(Session.Active)return published;
        configuring=true;
        bool creating=false;
        try{
            bool chinese=Plugin.Chinese;
            if(owned.Count!=0){
                int live=0,missing=0;
                foreach(var item in owned){
                    if(Live(item,out bool absent)){
                        live++;
                        if(chinese!=lastChinese)item.Card.DisplayName=Title(item.Id,chinese);
                    }else if(absent)missing++;
                }
                published=live==Leaders.Length;
                if(published){lastChinese=chinese;return true;}
                if(missing!=Leaders.Length)return false;
            }
            foreach(var id in Leaders){
                if(!DonorAvailable(Donor(id),out var source,out _) || !Indexed(Donor(id),source))return false;
            }
            if(owned.Count!=0)Withdraw();
            if(failed)return false;
            creating=true;
            foreach(var id in Leaders)owned.Add(Register(id,chinese));
            attempts=0;
            lastChinese=chinese;
            published=true;
            Plugin.Info("Roster: one private lobby card registered for the High Marshal.");
            return true;
        }catch(Exception e){
            published=false;
            if(creating){Withdraw();if(++attempts>=3)failed=true;}
            Notice("registration",e.GetBaseException().Message);
            return false;
        }finally{configuring=false;}
    }

    private static Officer Register(string id,bool chinese)
    {
        var donor=Donor(id);
        if(!DonorAvailable(donor,out var source,out var original) || Units.HasEntry(id) ||
           Cards.DataByName.ContainsKey(id) || !Indexed(id,null))throw new InvalidOperationException("Unavailable ID "+id);
        var sim=(UnitSimulationData)PrivateCopy(source);
        var parts=new Il2CppSystem.Collections.Generic.List<Part>();
        var views=new SystemDataList();
        var bySource=new Dictionary<IntPtr,Native>();
        var rows=new List<object>();
        object Entry(Native input,Native copy,string key)=>createEntry.Invoke(new object[]{copy,input,key,donor,id});
        var originalParts=source.SystemData;
        var originalViews=original.UnitySystemData;
        for(int i=0;i<originalParts.Count;i++){
            var old=originalParts[i];
            var fresh=PrivateCopy(old);
            bySource.Add(old.Pointer,fresh);
            rows.Add(Entry(old,fresh,"DataByOwner"));
            parts.Add(new Part(fresh.Pointer));
        }
        sim.Faction=(Faction)Slot;
        sim.SystemData=parts;
        tags.Invoke(null,new object[]{sim,id});
        int hero=0,revive=0,display=0;
        for(int i=0;i<originalViews.Count;i++){
            var from=originalViews[i];
            var view=PrivateCopy(from);
            var link=view.GetType().GetProperty("SimulationData");
            if(link?.CanWrite!=true || link.GetValue(view) is not Native old ||
               !bySource.Remove(old.Pointer,out var fresh) || !link.PropertyType.IsInstanceOfType(fresh))
                throw new InvalidOperationException("Cannot pair "+id+" / "+view.GetType().Name);
            link.SetValue(view,fresh);
            if(link.GetValue(view) is not Native now || now.Pointer!=fresh.Pointer ||
               link.GetValue(Real(from)) is not Native stock || stock.Pointer!=old.Pointer)
                throw new InvalidOperationException("Component link mismatch "+id);
            switch(view){
                case HeroData _:hero++;break;
                case ReviverData _:revive++;break;
                case UIEntityData ui:bind.Invoke(null,new object[]{ui,donor,id});display++;break;
            }
            rows.Add(Entry(from,view,"DataByIdentifier"));
            views.Add(new IAbstractSystemData(view.Pointer));
        }
        if(hero!=1 || revive!=1 || display!=1)throw new InvalidOperationException("Incomplete hero systems: "+id);

        var typed=Array.CreateInstance(createEntry.DeclaringType!,rows.Count);
        for(int i=0;i<rows.Count;i++)typed.SetValue(rows[i],i);
        var check=(Action)owners.Invoke(null,new object[]{typed,donor,id})!;
        var obj=UnityObject.Instantiate((UnityObject)original);
        if(obj==null || obj.Pointer==original.Pointer)throw new InvalidOperationException("Aliased card "+id);
        rollback.Push(()=>{if(obj!=null)UnityObject.Destroy(obj);});
        var card=obj.TryCast<UnitData>()??throw new InvalidOperationException("Incorrect card type "+id);
        card.SimulationData=sim;
        card.UnitySystemData=views;
        card.Identifier=card.name=id;
        card.DisplayName=Title(id,chinese);
        card.hideFlags=UnityEngine.HideFlags.DontUnloadUnusedAsset;
        rollback.Push(()=>{
            if(Cards.TryGetData(id,out var row) && row?.Pointer==card.Pointer && !Cards.DataByName.Remove(id))
                throw new InvalidOperationException("Cannot remove "+id);
        });
        Cards.DataByName.Add(id,card);
        for(int i=0;i<rows.Count;i++){
            var row=rows[i];
            rollback.Push(()=>remove.Invoke(row,null));
            if(i>=parts.Count)add.Invoke(row,null);
        }
        rollback.Push(()=>{
            if(Units.TryGetEntry(id,out var row) && row?.Pointer==sim.Pointer && !Units.DataByName.Remove(id))
                throw new InvalidOperationException("Cannot unregister "+id);
            var sorted=Units.SortedData.Writable;
            for(int i=sorted.Count-1;i>=0;i--)if(sorted[i]?.Pointer==sim.Pointer)sorted.RemoveAt(i);
        });
        sim.Register(id);
        var item=new Officer(id,sim,card);
        if(!Live(item,out _) || !Indexed(id,sim) || !Indexed(donor,source) ||
           !DonorAvailable(donor,out var preserved,out var donorCard) || preserved.Pointer!=source.Pointer ||
           donorCard.Pointer!=original.Pointer || source.SystemData.Pointer!=originalParts.Pointer ||
           original.UnitySystemData.Pointer!=originalViews.Pointer)
            throw new InvalidOperationException("Commander registry readback failed: "+id);
        foreach(var row in rows)verify.Invoke(row,null);
        check();
        return item;
    }
}
