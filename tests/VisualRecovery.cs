using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Assets.Code.ArmyPainter.Serialization;
using Assets.Code.Gameplay.Puppet;
using KingArt.BattleLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Factions;
using KingArt.Dow.Pool;
using UnityEngine;

namespace BlackTemplars;

public static class PaintRecovery
{
    public static string Run(string pack)=>Regalia.VerifyFallback(pack);
}

internal static partial class Regalia
{
    internal static string VerifyFallback(string pack)
    {
        using var doc=JsonDocument.Parse(File.ReadAllBytes(pack));
        // Patch 2 stock buildings are no longer private cloneStructure declarations.
        var allSites=new[]{
            "hq_s1","production1_s1","production1_s2","production2_s1","production2_s2",
            "production3_s1","production3_s2","researchcenter_s1","redeployment_s1",
            "turretsmall_base_s1","turretsmall_twinlastalon_s1","turretlarge_base_s1","turretlarge_heavyflamer_s1",
            "powernode_open_s1","powernode_edge_s1","powernode_corner_s1","powergenerator_s1",
            "listeningpost_s1","listeningpost_s2","listeningpost_s3","droppod_unarmed_s1","droppod_stormbolter_s1"
        }.Select(s=>"bdg_spm_"+s).ToArray();
        var general=new[]{Roster.Redemptor,Roster.Gladiator,Roster.Repulsor,Roster.Terminators,
            Roster.Intercessors,Roster.Outriders,"unit_spm_eradic_meltarifle_default",
            "unit_spm_dreadnoughtrdm_onsgatling_default","unit_spm_dreadnoughtrdm_plasmainci",
            "unit_spm_gladiator_reaper_default","unit_spm_gladiator_valiant",
            "unit_spm_repulsorexec_plasmainci_default","unit_spm_repulsorexec_lasdestroyer",
            "unit_spm_terminator_stormbolter_default","unit_spm_terminator_hvyflamer",
            "unit_spm_intercessor_auto_boltrifle","unit_spm_eradic_heavymeltarifle","unit_spm_asintjumppack_jump"};
        int checks=0;
        void Check(bool ok,string what){
            checks++;
            if(!ok)throw new Exception(what+" / "+string.Join(" ",Plugin.Messages.TakeLast(4)));
        }
        Check(doc.RootElement.GetProperty("id").GetString()=="blacktemplars"&&allSites.Length==22,"roster coverage");
        var green=new FactionSchemeID(0,false);
        var black=new FactionSchemeID(1,false);
        var blue=new FactionSchemeID(2,false);
        var fallback=new ArmyPainterSchemeData("darkangels");
        var chapter=new ArmyPainterSchemeData("blacktemplars");
        var founder=new ArmyPainterSchemeData("ultramarines");
        var custom=new ArmyPainterSchemeData("private");
        var factory=RunAndGunVisualPuppet.PuppetFactory=new Factory();
        var map=factory._modelFactory.EntityIdToModelInstance;
        var service=factory.ArmyPainterSchemeService;
        var pool=service._dynamicSchemeList;
        var built=service._builtInSchemes;
        built.Add(fallback);
        pool.Add(custom);
        Session.Hero=Roster.Helbrecht;
        Session.Pending=Session.Active=true;
        Session.Orders=new();
        Session.Battle=new();
        Session.View=new();
        var slot=Session.Battle.BattleSetup;
        var actors=Session.View.EntitySystemActor;
        var structures=Session.View._structureSystem.Registry;
        Preferences.Tints=true;Preferences.External=false;
        int next=2000;
        void Step(){Time.unscaledTime+=2;Update();}
        Actor Add(int id,string key,int side=1)=>actors.Items[id]=new Actor{EntityId=id,Identifier=key,BattleSlotId=side};
        ModelInstance Member(string key,bool vehicle=false,int side=1,bool actor=true){
            int id=next++,owner=next++;
            var squad=Add(owner,key,side);
            squad.MemberIds.Add(id);
            if(actor)Add(id,"member",side);
            if(vehicle)actors.Vehicles.Add(id,owner);else actors.SquadOf.Add(id,owner);
            var m=map[id]=new ModelInstance();
            m.EntityInfo.EntityId=id;
            return m;
        }
        ModelInstance Site(string id,int side=1){
            int entity=next++;
            Add(entity,id,side);
            actors.Structures.Add(entity);
            var m=new ModelInstance{UseStructureSimpleColors=true};
            m.EntityInfo.EntityId=entity;
            structures.Add(entity,new(entity,m));
            return m;
        }
        // All models predate the RefreshID hook; only the late discovery path can see them.
        var hero=Member("unit_spm_termcptuniq_default",true);
        var squad=Enumerable.Range(0,8).Select(i=>Member(Roster.Crusaders,actor:i%2==0)).ToArray();
        var hq=Site("bdg_spm_hq_s1");
        var enemy=Site("bdg_spm_production1_s1",2);
        var neutral=Site("bdg_com_requisition_s1");
        var foreign=Member("unit_um_tigurius");
        var observer=Member(Roster.Crusaders,side:2);
        var borrowed=Member(Roster.Crusaders);
        borrowed.RefreshID(new(0,true));
        Step();
        Check(!puppets[hero.Pointer].Tinted&&hq.Repaints==0,"wait for native scheme instead of guessing an index");
        built.Add(chapter);built.Add(founder);
        service.RefuseIndex=1;Step();
        Check(!puppets[hero.Pointer].Tinted&&hq.Repaints==0,"unpaired scheme denied");
        service.RefuseIndex=-1;
        Step();Step();
        CheckRole(hero,Livery.Marshal);
        // Simulate the original service resolving green despite the local
        // setup selection. This exercises the new postfix, not a dummy setter.
        ArmyPainterSchemeData Lookup(ArmyPainterSchemeData result,int side=1,BattleSetup? setup=null){
            LocalScheme(service,setup??slot,side,"spm",ref result);
            return result;
        }
        Check(Lookup(fallback)==chapter,"verified local render lookup");
        Check(Lookup(fallback,2)==fallback,"enemy query refused");
        Check(Lookup(fallback,1,new BattleSetup())==fallback,"another battle refused");
        Check(Lookup(custom)==custom&&Lookup(founder)==founder,"other non-green results unchanged");
        var alias=new ArmyPainterSchemeData("darkangels");
        Check(Lookup(alias)==alias,"named custom scheme is not the stock row");
        Session.Active=false;
        Check(Lookup(fallback)==fallback,"Space Marine without local Templar receipt");
        Session.Active=true;
        Preferences.Tints=false;
        Check(Lookup(fallback)==fallback,"paint option off");
        Preferences.Tints=true;
        slot.SubFactionOverride="ultramarines";
        Check(Lookup(fallback)==fallback,"different chapter override");
        slot.SubFactionOverride="blacktemplars";
        service.Players[1]=service.Players[2]=fallback;
        service.Lookup=(side,result)=>Lookup(result,side);
        var ownKey=new ModelSchemeID(1,"spm");
        var otherKey=new ModelSchemeID(2,"spm");
        Check(service.TryGetScheme(ownKey,out var rendered)&&rendered==chapter,"service resolves local chapter");
        var localGreen=Member(Roster.Outriders,true);
        var foreignGreen=Member(Roster.Intercessors);
        var missingActor=Member(Roster.Champion,actor:false);
        missingActor.EntityInfo.EntityId=0;
        localGreen.SchemeID=ownKey;
        foreignGreen.SchemeID=otherKey;
        Step();Step();
        Check(localGreen.SchemeID.FactionScheme==black,"local player scheme, not a custom preset");
        Check(puppets[localGreen.Pointer].OriginalScheme==fallback.Pointer,"rollback records unmodified source");
        Check(foreignGreen.SchemeID==otherKey,"another slot's green palette not replaced");
        CheckRole(missingActor,Livery.Duelist);
        foreach(var m in squad){CheckRole(m,Livery.Initiate);Check(m.SchemeID.FactionScheme.Dynamic,"infantry fallback to role");}
        Check(hq.SchemeID.FactionScheme==black&&service.Colors.Count>0,"HQ simple-colour path");
        Check(enemy.Repaints==0&&neutral.Repaints==0&&foreign.Repaints==0&&observer.Repaints==0,"no foreign ownership");
        Check(borrowed.SchemeID.FactionScheme==new FactionSchemeID(0,true)&&pool[0]==custom,"dynamic custom untouched");
        var sites=allSites.Select(x=>Site(x)).ToArray();
        var normal=general.Select(x=>Member(x,true)).ToArray();
        for(int i=0;i<5;i++)Step();
        foreach(var m in sites.Concat(normal))Check(m.SchemeID.FactionScheme==black&&m.Repaints==1,"native base through correct route");
        int oldWrites=hero.Repaints;
        for(int i=0;i<16;i++)Step();
        Check(hero.Repaints==oldWrites&&sites.All(m=>m.Repaints==1),"stable binding: no repeated writes");
        hero.RefreshID(green);Refreshed(hero);Step();CheckRole(hero,Livery.Marshal);
        Check(hero.Repaints==oldWrites+2,"recovered after engine refresh");
        hq.RefreshID(green);Refreshed(hq);Step();
        Check(hq.SchemeID.FactionScheme==black,"building reapplication");
        foreach(var id in new[]{"private","ultramarines","darkangels","","modkit_ultramarines_default"}){
            slot.SetSchemeIdentifier=id;Step();
            Check(Lookup(fallback)==fallback&&localGreen.SchemeID==ownKey,"custom slot opt-out through both routes");
            Check(hero.SchemeID.FactionScheme==green&&hq.SchemeID.FactionScheme==green,"custom slot not overwritten");
            Check(sites.Concat(normal).All(m=>m.SchemeID.FactionScheme==green),"restored from base on scheme change");
        }
        slot.SetSchemeIdentifier="blacktemplars";
        slot.ChosenFaction=(Faction)7;Step();
        Check(hero.SchemeID.FactionScheme==green,"slot 7 untouched");
        slot.ChosenFaction=Faction.SpaceMarine;
        for(int i=0;i<5;i++)Step();
        CheckRole(hero,Livery.Marshal);
        var target=squad[0];
        var actor=actors.Items[actors.SquadOf[target.EntityInfo.EntityId]];
        actor.BattleSlotId=2;Step();Check(target.SchemeID.FactionScheme==green,"owner transfer clears our scheme");
        actor.BattleSlotId=1;Step();CheckRole(target,Livery.Initiate);
        var host=actors.Items[actors.Vehicles[hero.EntityInfo.EntityId]];
        actor.IsAttachedToAnotherUnit=true;actor.AttachedToUnitEntityId=host.EntityId;
        host.IsAnotherUnitAttached=true;host.AttachedUnitEntityId=actor.EntityId;host.AttachedMemberIds.Add(target.EntityInfo.EntityId);
        actors.SquadOf[target.EntityInfo.EntityId]=host.EntityId;Step();
        CheckRole(target,Livery.Initiate);CheckRole(hero,Livery.Marshal);
        actor.BattleSlotId=2;Step();Check(target.SchemeID.FactionScheme==green,"attached unit with conflicting owner");
        hq.RefreshID(blue);Step();
        Check(hq.SchemeID.FactionScheme==blue,"external scheme change takes priority");
        Preferences.Tints=false;Step();
        Check(hero.SchemeID.FactionScheme==green&&pool.SequenceEqual(new[]{custom}),"restore actual Dark Angels source, not black donor");
        Check(hq.SchemeID.FactionScheme==blue,"do not overwrite painter or peer");
        Check(service.Colors.Count>=32,"structure colour writes and rollback");
        Preferences.Tints=true;ArmyPainterSchemeData.Alias=true;
        for(int i=0;i<6;i++)Step();
        Check(hero.SchemeID.FactionScheme==black&&pool.Count==1,"unsafe custom clone falls back to native chapter");
        Preferences.Tints=false;Step();ArmyPainterSchemeData.Alias=false;
        var captured=Member(Roster.Champion);
        captured.RejectNext=true;
        Assigned(captured,captured.EntityInfo.EntityId);
        Preferences.Tints=true;
        for(int i=0;i<8;i++)Step();
        CheckRole(captured,Livery.Duelist);
        Check(fallback.Identifier=="darkangels"&&chapter.Identifier=="blacktemplars"&&founder.Identifier=="ultramarines","original identities");
        Session.Active=Session.Pending=false;Step();
        Check(sites.Concat(normal).All(m=>m.SchemeID.FactionScheme==green)&&hero.SchemeID.FactionScheme==green,"restore on exit");
        Check(hq.SchemeID.FactionScheme==blue&&pool.Count==1&&pool[0]==custom&&built.Count==3,"foreign schemes kept on exit");
        Check(service.Players[1]==fallback&&service.Players[2]==fallback&&localGreen.SchemeID==ownKey&&
            foreignGreen.SchemeID==otherKey,"no write to slot, global profile or foreign model");
        Check(leases.Count==0&&puppets.Count==0,"all private leases released");
        return $"Paint: {checks} simulated checks; 8 pre-existing infantry, native Marshal, {allSites.Length} sites, {general.Length} regular units; delayed service, lost colour, attached members, custom/peer/pool isolation.";
    }
}
