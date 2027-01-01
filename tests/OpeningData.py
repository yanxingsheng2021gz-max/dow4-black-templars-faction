"""Read only the installed gameplay tables. No exported artwork or game process."""
from pathlib import Path
import json,sys,math
if not __debug__:
    raise RuntimeError("This check must run without -O.")
sys.path.insert(0,str(Path(sys.argv[1])/'work/um-next/deps'))
import UnityPy

game=Path(sys.argv[3]) if len(sys.argv)>3 else Path('D:/Steam/steamapps/common/DawnOfWar4/DawnOfWar4')
base_dir=game.parent/'Addressables/Base'
pack=Path(sys.argv[2])
manifest=json.loads(pack.read_text(encoding='utf-8-sig'))
ops=manifest['ops']
table,byid={},{}
for prefix in ('8ed2b','cb974','2d123','a1372','e2400','e7d93','b42d9','1a588','e7101','d73a6','21e0f','bce0bd'):
    bundle,=base_dir.glob(prefix+'*.bundle')
    assert bundle.stat().st_size<8*1024**2,bundle
    environment=UnityPy.load(str(bundle))
    for obj in environment.objects:
        if obj.type.name!='MonoBehaviour':continue
        d=obj.read_typetree()
        n=d.get('m_Name')
        if not n:continue
        assert byid.get(obj.path_id,n)==n,('ambiguous native reference',n)
        table[n]=d
        byid[obj.path_id]=n
def refs(n,k):
    return [r['data'] for r in table[n]['references']['RefIds'] if r['type']['class']==k]
def linked(n,rid):
    return next(r['data'] for r in table[n]['references']['RefIds'] if r['rid']==rid)
def tags(n):
    return {x['classRef'].split('+')[-1].split(',')[0] for x in table[n]['SpawnlordTags']}
def overrides(s):
    items={}
    for entry in s.get('_skirmishOverrides',{}).get('_serializedOverrideEntries',[]):
        if not entry:continue
        _,key,payload=entry.split('|',2)
        assert key not in items,key
        items[key]=json.loads(payload)
    return items
def price(s,field='_buildCost'):
    # The installed Patch 2 tables use "NaN" for an empty override, not free requisition.
    base=s[field]
    changes=overrides(s).get('OVERRIDE_KEY_ResourceCost',[])
    assert len(changes)<=len(base)
    quote={}
    for i,raw in enumerate(base):
        change=changes[i] if i<len(changes) else None
        selected=raw if change is None or change['Amount']=='NaN' else change
        kind=selected['TypeOfResource']
        assert kind==raw['TypeOfResource'] and kind in (0,1) and kind not in quote
        assert math.isfinite(selected['Amount']) and selected['Amount']>=0
        quote[kind]=selected['Amount']
    return quote.get(0,0),quote.get(1,0)
def native_stats(name):
    unit=table[name]['SimulationData']
    changes=overrides(unit)
    pops=refs(name,'PopulationCostOptionData')
    assert len(pops)<=1 and unit['_powerUpkeep']==0
    pop=None
    if pops:
        p=pops[0]['SimulationData']
        pop=overrides(p).get('OVERRIDE_KEY_PopulationCost',p['_amount'])
    assert not any('Upkeep' in key for key in changes)
    return unit['_requisitionUpkeep'],pop,changes.get('OVERRIDE_KEY_Armor',unit['_armor'])
def single(name):
    rows=[op for op in ops if op['op']==name]
    assert len(rows)==1
    return rows[0]
keep,bar,arm,san=('bdg_bt_'+k+'_s1' for k in ('hq','barracks','armoury','sanctum'))
line,elite,champ=('unit_bt_'+k for k in ('crusaders','brethren','champion'))
regular='unit_spm_intercessor_boltrifle_default'
former='unit_spm_infiltrat_boltcarbine_default'
assault='unit_spm_asintercessor_chainswd_default'
blade='unit_spm_bladeguard_default'
officers=['unit_bt_helbrecht','unit_bt_grimaldus','unit_bt_castellan']
excluded={former,assault,blade,'unit_spm_eliminator_boltsniper_default','unit_spm_invictor_incendium_default','unit_spm_chflibruniq_default'}
def identifier(s):return byid[s['Unit']['m_PathID']]
def options(n):return {identifier(r):r for r in refs(n,'UnitBuildOptionData')}
content={op['unit']:op for op in ops if op['op']=='cloneUnit'}
templates=['unit_spm_'+t+'uniq_default' for t in ('termcpt','chaplain','phoboscpt')]
collection=table['strat_col_spm']
assert table['strat_spm_reinforce_terminator']['ShoutId']=='termcptuniq'
cry=table['abi_spm_termcptuniq_battlecry']
assert cry['ShoutIdentifiers']==['battlecry_call'] and not cry['TriggerShoutOnExecuteInsteadOfOnOrder']
call,=[r for r in table['shouts_spm_termcptuniq']['ShoutItems'] if r['ShoutId']=='action_use_battlecry_call']
assert call['AudioCollection']['m_PathID'] and call['Settings']['m_PathID']
print('Wrath voice: native Terminator Captain action_use_battlecry_call, order-time VO, collection referenced; no playback.')
assert collection['SimulationData']['Faction']==1
marine=[byid[r['m_PathID']] for r in collection['Stratagems']]
assert len(marine)==len(set(marine))==6
for hero,key in zip(templates,('reinforce_terminator','debuff_globalcombat','attack_bombingrun')):
    expected=['strat_spm_buff_veterancy','strat_spm_'+key,'strat_spm_attack_orbitalbeam']
    active=[s for s in marine if table[s]['SimulationData']['Type']==0 or
            byid.get(table[s]['ConnectedHero']['m_PathID'])==hero]
    assert active==expected and [table[s]['SimulationData']['Type'] for s in active]==[0,1,0]
    assert not any(table[s]['IsWIP'] for s in active)
    assert all(table[s]['ConnectedHero']['m_PathID']==0 for s in active[::2])
    assert all(not linked(s,table[s]['Conditions']['rid'])['_list'] for s in active)
native_strategy={
    'buff_veterancy':(2,120),'attack_bombingrun':(7,35),'debuff_globalcombat':(4,180),
    'reinforce_terminator':(8,240),'attack_orbitalbeam':(13,260),'util_globalreveal':(0,240)}
for key,quote in native_strategy.items():
    name='strat_spm_'+key
    assert name in marine
    model=table[name]['SimulationData']
    assert not model['ResourceCosts']
    assert (overrides(model).get('OVERRIDE_KEY_CommandPointsCost',model['_commandPointsCost']),model['_cooldown'])==quote
print('Commands: 6 native Patch 2 command point / cooldown baselines; fixed Marshal. No assertion on a local strategy substitution.')
prices={2:(500,45,28),3:(850,100,40)}
terminator='unit_spm_terminator_stormbolter_default'
seats={k.replace('unit_bt_',f'unit_bt_t{tier}_'):(template,tier)
       for tier in prices for k,template in zip(officers,[templates[0],templates[1],terminator])}
bike='unit_spm_outrider_standard_default'
trigger,=refs(bike,'ExecuteOnTriggerData')
assert trigger['SimulationData']['ExecuteOnTriggerType']==4 and refs(bike,'ChangeChargeImpactActionConfigData')
assert native_stats(bike)==(36,8,5)
assert {o['op'] for o in ops}=={'addFaction','cloneStructure','cloneUnit','startingStructureOverride',
                                'setRecruits','setResearch','setText','setUnitAppearance'}
assert all(not op.get('unit','').startswith('unit_spm_') for op in ops)
assert 'unit_bt_outrider' not in json.dumps(manifest) and bike not in json.dumps(single('setText'))
sidegrades={'unit_bt_redemptor':('unit_spm_dreadnoughtrdm_onsgatling_default',565,65,30,50,12,8),
            'unit_bt_gladiator':('unit_spm_gladiator_reaper_default',630,70,30,50,12,9),
            'unit_bt_repulsor':('unit_spm_repulsorexec_plasmainci_default',735,90,45,82,15,10),
            'unit_bt_terminator':('unit_spm_terminator_stormbolter_default',585,40,30,46,8,8)}
assert set(content)=={line,elite,champ,*seats,*sidegrades} and content[line]['template']==assault
for key,(tpl,req,power,seconds,upkeep,pop,armor) in sidegrades.items():
    row=content[key]
    assert row['template']==tpl and row['faction']=='SpaceMarine'
    assert all(op.get('unit')!=tpl for op in ops)
    assert row['cost']==dict(Requisition=req,Power=power) and row['buildTime']==seconds,key
    assert (row['requisitionUpkeep'],row['population'],row['armor'])==(upkeep,pop,armor),key
assert len(content)==sum(op['op']=='cloneUnit' for op in ops)
infantry={line:(440,0,19,36,8,4),elite:(520,30,24,45,8,5),champ:(500,40,28,40,5,6)}
for key,(req,power,seconds,upkeep,pop,armor) in infantry.items():
    row=content[key]
    assert row['template']==(assault if key==line else blade) and row['faction']=='SpaceMarine'
    assert row['cost']==dict(Requisition=req,Power=power) and row['buildTime']==seconds,key
    assert (row['requisitionUpkeep'],row['population'],row['armor'])==(upkeep,pop,armor),key
assert [native_stats(name) for name in templates]==[(40,None,7),(40,None,5),(28,None,3)]
assert len(refs('unit_imp_guardsman_lasgun_default','PopulationCostOptionData'))==1
for template,count,assigned in zip(templates,(9,8,9),(7,7,8)):
    record=table[template]
    assert record['SimulationData']['IsHeroUnit'] and record['Models']==[] and [m['Amount'] for m in record['Vehicles']]==[1]
    assert all(len(refs(template,k))==1 for k in ('HeroData','ReviverData','UpgradeSlotsData','UIEntityData'))
    assert not refs(template,'AbilityLinkData') and not refs(template,'PopulationCostOptionData')
    assert len(refs(template,'ExecuteAbilityOrder'))==2
    upgrades=[byid[o['Upgrade']['m_PathID']] for o in refs(template,'SlotUpgradeOptionData')]
    assert len(set(upgrades))==count
    assert sum(len(refs(up,'AssignAbilityActionConfigData')) for up in upgrades)==assigned
    print(f'{template}: one native hero body; {count} upgrades / {assigned} ability assignments / 2 execute orders; direct AbilityLinkData=0.')
members=[(byid[x['Model']['m_PathID']],x['Amount']) for x in table[terminator]['Models']]
assert members==[('md_spm_terminator_stormbolter',4),('md_spm_terminatorsgt_stormbolter',1)]
assert not table[terminator]['SimulationData']['IsHeroUnit'] and not table[terminator]['Vehicles']
# ReviverData is present on this stock squad; it is not a HeroData component.
assert not refs(terminator,'HeroData') and len(refs(terminator,'ReviverData'))==1
assert len(refs(terminator,'UpgradeSlotsData'))==1
for (member,_),hp in zip(members,(600,700)):
    assert table[member]['_identifier']==member[3:]
    model=table[member]['SimulationData']
    assert model['_maxHealth']==hp and overrides(model)['OVERRIDE_KEY_Health']==hp
assert sidegrades['unit_bt_terminator'][0]==terminator and 'squadSize' not in content['unit_bt_terminator']
for key,(donor,tier) in seats.items():
    slot=content[key]
    req,power,duration=prices[tier]
    assert slot['template']==donor and slot['faction']=='SpaceMarine'
    assert slot['cost']==dict(Requisition=req,Power=power) and slot['buildTime']==duration and slot['population']==6
    if key.endswith('_castellan'):
        assert donor==terminator and donor!=templates[2]
        assert len(slot)==10 and (slot['squadSize'],slot['armor'],slot['requisitionUpkeep'])==(1,8,28)
        assert not any(k in slot for k in ('health','healthMultiplier','maxHealth'))
    else:
        assert len(slot)==7 and 'armor' not in slot and 'requisitionUpkeep' not in slot and 'squadSize' not in slot
    assert all(single('setText')['texts'][key+'_'+suffix] for suffix in ('name','role','description'))
print('Castellan II/III: stock Terminator donor has 4 x 600 + 1 sergeant x 700. Private squad size 1, armour 8, pop 6, upkeep 28. Verify actual member selection and 2800 cap separately.')
assert [content[k]['squadSize']for k in (line,elite,champ)]==[8,4,1]
assert [m['Amount'] for m in table[assault]['Models']]==[4,1] and [m['Amount']for m in table[blade]['Models']]==[2,1]
faction=single('addFaction')
assert faction['heroes']==officers[:1] and faction['value']==9 and faction['baseFaction']=='SpaceMarine'
expected={keep:[line,templates[0]]+list(seats),bar:[line,elite,champ,regular],
          arm:[bike,'unit_bt_redemptor','unit_bt_gladiator','unit_bt_repulsor'],
          san:['unit_spm_eradic_meltarifle_default','unit_bt_terminator']}
menus={op['structure']:op for op in ops if op['op']=='setRecruits'}
assert set(menus)==set(expected) and sum(op['op']=='setRecruits' for op in ops)==4
assert [menus[x]['donor'] for x in (keep,bar,arm,san)]==[
    'bdg_spm_hq_s1','bdg_spm_production1_s1','bdg_spm_production2_s2','bdg_spm_production3_s2']
# Patch 2 skirmish projection: Req, Power, seconds, upkeep, population, armour.
stock={regular:(400,0,15,32,5,4), 'unit_spm_eradic_meltarifle_default':(450,20,25,36,6,5)}
assert all(op.get('unit') not in {*stock,bike} for op in ops),'Direct native unit operation'
for name,menu in menus.items():
    ids=[r['unit']for r in menu['recruits']]
    assert ids==expected[name] and not excluded.intersection(ids) and not any('psyk' in key or 'libr' in key for key in ids)
    for r in menu['recruits']:
        assert r['template'] in options(menu['donor']),(name,r['template'])
        option=options(menu['donor'])[r['template']]
        if name!=keep:
            assert not linked(menu['donor'],option['Conditions']['rid'])['_list'],('unreachable stock upgrade',r)
            assert not option['AlwaysHide'] and not option['SimulationData']['SpawnsBuildingInsteadOfUnit']
        if r['unit']==bike:
            assert r==dict(unit=bike,template=bike,cost=dict(Requisition=415,Power=15),buildTime=18)
            print('Outriders: native Spawn -> ChangeChargeImpact retained; Armoury-only 415/15/18s; native upkeep 36.')
        if r['unit'] in sidegrades:
            assert r['template']==sidegrades[r['unit']][0]
        if r['unit'] in seats:
            assert r['template']==former and name==keep
        if r['unit'] in infantry:
            assert r['template']==(former if name==keep else assault)
        if r['unit'] in content:
            assert all(r[k]==content[r['unit']][k] for k in ('cost','buildTime')),r
        if r['unit'] in stock:
            key=r['unit']
            assert r==dict(unit=key,template=key),('unexpected native order override',r)
            native=options(menu['donor'])[key]['SimulationData']
            stats=(*price(native),overrides(native).get('OVERRIDE_KEY_Duration',native['_buildTime']),*native_stats(key))
            assert stats==stock[key],(key,stats)
            print(f'Unmodified: {key} | skirmish projection: {stats[0]:g}/{stats[1]:g}, {stats[2]:g}s; upkeep/pop/armour={stats[3]:g}/{stats[4]}/{stats[5]}')
        if r['unit'] in (line,regular) or r['unit'] in seats:
            template=options(menu['donor'])[r['template']]
            assert linked(menu['donor'],template['Conditions']['rid'])['_list']==[]
            assert not template['HideIfConditionsFail'] and not template['AlwaysHide']
            assert not template['SimulationData']['SpawnsBuildingInsteadOfUnit']
assert sum(map(len,expected.values()))==18
assert not any(k in json.dumps(single('setText')) for k in ('Infiltrators','Eliminators','Invictor'))
assert not any(op['op'] in ('cloneResearch','setWargear')for op in ops)
hq=menus[keep]['donor']
assert menus[keep]['recruits'][1]==dict(unit=templates[0],template=templates[0])
primary=options(hq)[templates[0]]
assert price(primary['SimulationData'])==(450,50) and primary['SimulationData']['_buildTime']==40
assert not overrides(primary['SimulationData']) and primary['HideIfConditionsFail']
hero_gate,research_gate=[linked(hq,k['rid']) for k in linked(hq,primary['Conditions']['rid'])['_list']]
assert byid[hero_gate['HeroUnit']['m_PathID']]==templates[0] and not hero_gate['SimulationData']['Inverse']
assert research_gate['Research']['m_PathID']==3947145991884937709 and research_gate['SimulationData']['Inverse']
assert all(key not in expected[keep] for key in templates[1:]+officers)
unlocked=[k for k,r in options(hq).items() if not linked(hq,r['Conditions']['rid'])['_list']]
assert unlocked==[former]
assert menus[keep]['recruits'][0]['template']==former
assert menus[keep]['recruits'][0]['cost']==menus[bar]['recruits'][0]['cost']==dict(Requisition=440,Power=0)
assert menus[keep]['recruits'][0]['buildTime']==menus[bar]['recruits'][0]['buildTime']==19
for key in (assault,regular,former):
    assert refs(key,'ConquerorData') and 'HelperTag_BuilderFallback_Infantry' in tags(key)
    assert not refs(key,'ConstructorData')
assert 'Set_StarterUnits' in tags(former)
print('Native Patch 2: 18/18 quotes resolve in 4 carrier menus. Native Marshal order 450/50/40, 6 paid II/III declarations, 2 reachable seat orders for each tier.')
print('Crusader donor, basic Intercessors and native starting Infiltrators: ConquerorData + BuilderFallback_Infantry; no dedicated ConstructorData. Opening spawn is a separate runtime check.')
# These four private declarations are order carriers, never playable
# construction options. Empty research arrays strip *their* inherited rows.
structures={op['structure']:op for op in ops if op['op']=='cloneStructure'}
assert len(structures)==sum(op['op']=='cloneStructure' for op in ops)==4
assert set(structures)==set(expected)
assert single('startingStructureOverride')==dict(op='startingStructureOverride',faction='blacktemplars',template=hq,structure=keep)
for target,kind in zip((keep,bar,arm,san),('hq','production1','production2','production3')):
    assert structures[target]==dict(op='cloneStructure',structure=target,template='bdg_spm_'+kind+'_s1',
                                    faction='blacktemplars',inheritUpgradeSlots=False)
research=[o for o in ops if o['op']=='setResearch']
assert 'setResearch' in manifest['requires'] and len(research)==3 and {o['structure'] for o in research}=={bar,arm,san}
assert all(o==dict(op='setResearch',structure=o['structure'],donor=hq,research=[]) for o in research)
assert not any(k.startswith(('bdg_spm_','unit_spm_','res_spm_','con_spm_','upg_spm_')) for k in single('setText')['texts'])
assert not refs(hq,'ResearchOptionData')

# Native records on this installation: evaluate skirmish overrides separately
# from the stock base. The two phase durations are construction points / rate.
native_build={
    'hq':(550,20,25,20),'production1':(200,0,20,20),'production2':(400,45,30,20),'production3':(400,25,20,20),
    'researchcenter':(100,5,15,20),'redeployment':(150,15,10,20),'turretsmall_base':(250,20,10,10),
    'turretlarge_base':(450,80,5,5)}
def children(name,ptr):
    return [linked(name,p['rid']) for p in linked(name,ptr['rid'])['_list']]
def duration(name,kind):
    item,=refs(name,'Construction'+kind+'PhaseData')
    data=item['_simulationData']
    assert data['AutoGainedConstructionPointsPerSecond']>0
    return data['MaxConstructionPoints']/data['AutoGainedConstructionPointsPerSecond']
for kind,quote in native_build.items():
    site='bdg_spm_'+kind+'_s1'
    con='con_spm_'+kind+'_s1'
    op=table[con]
    cfg=op['SimulationData']
    assert byid[op['_previewStructure']['m_PathID']]==site and table[site]['SimulationData']['Faction']==1
    assert cfg['Faction']==1 and cfg['Provider']==0 and not cfg['Hidden']
    assert not children(con,op['Conditions']) and not children(con,op['ConditionalBuffs'])
    assert (*price(cfg),duration(site,'Site'),duration(site,'Marker'))==quote,con
    action,=children(con,op['ConstructionPlacementEffects'])
    group,=children(con,action['Conditions'])
    dist,skip=children(con,group['OrConditions'])
    assert byid[dist['Structure']['m_PathID']]==hq
    assert dist['SimulationData']==dict(Inverse=0,ValidateTargetInstead=0,PlayerOwned=1,ConstructionSitesAreConsidered=0,Distance=120.,CompareType=0)
    assert byid[skip['Research']['m_PathID']]=='res_spm_reservespeed_skipmarker_1'
    assert all(t['SimulationData']==dict(Inverse=0,ValidateTargetInstead=0) for t in (group,skip))
    for branch,phase in [('FulfilledActions',2),('FailedActions',1)]:
        result,=children(con,action[branch])
        assert byid[result['Structure']['m_PathID']]==site and result['SimulationData']['StructurePhase']==phase
    if kind in ('hq','production1','production2','production3'):
        abilities=[byid.get(x['Ability']['m_PathID'],'') for x in refs(site,'AbilityLinkData')]
        repair,=[x for x in abilities if x.startswith('abi_spm_general_structure_selfrepair')]
        assert refs(site,'FinishedStructurePhaseData')[0]['_simulationData']['Repairable']
        skill=table[repair]['SimulationData']
        assert (skill['_cooldown'],skill['PauseTimerCooldown'],skill['CostPercent'])==(0,5,0)
for kind in ('EnterableData','StructureTransitRouteData','AddUnitToReserveActionConfigData','DeployReserveEntityActionConfigData'):
    assert refs('bdg_spm_redeployment_s1',kind)
print('Native build: HQ + 7 global construction options, own completed HQ <=120 OR skip-marker research, distinct site/marker phases and skirmish prices. No BT construction overrides.')

def topics(name):
    rows=linked(name,table[name]['UnitySystemData']['rid'])['_list']
    cards={r['rid']:r['data'] for r in table[name]['references']['RefIds'] if r['type']['class']=='ResearchOptionData'}
    found={}
    for ref in rows:
        if ref['rid'] not in cards:continue
        card=cards[ref['rid']]
        key=byid[card['Research']['m_PathID']]
        assert key not in found
        found[key]=children(name,card['Conditions'])
    assert len(cards)==len(found)
    return found
basic=[f'bdg_spm_production{i}_s1' for i in (1,2,3)]
advanced=[n[:-1]+'2' for n in basic]
chapter='bdg_spm_researchcenter_s1'
catalog={}
for i,(base,next_stage,cost,n,locked) in enumerate(zip(basic,advanced,[(200,10,10),(350,40,20),(250,30,10)],(5,5,4),(2,3,2)),1):
    assert table[next_stage]['SimulationData']['Faction']==1
    upgrade=f'upg_spm_production{i}_upgrade1'
    assert len(refs(base,'UpgradeSlotsData'))==1
    slot,=refs(base,'SlotUpgradeOptionData')
    assert byid[slot['Upgrade']['m_PathID']]==upgrade
    conversion,=refs(upgrade,'ConvertStructureActionConfigData')
    assert byid[conversion['StructureData']['m_PathID']]==next_stage
    data=table[upgrade]['SimulationData']
    assert data['Faction']==1 and (*price(data,'_upgradeCost'),overrides(data).get('OVERRIDE_KEY_UpgradeTime',data['_upgradeTime']))==cost
    first,second=topics(base),topics(next_stage)
    assert list(first)==list(second) and len(first)==n and not any(second.values())
    assert sum(bool(r) for r in first.values())==locked
    for gates in first.values():
        if not gates:continue
        test,=gates
        assert byid[test['Upgrade']['m_PathID']]==upgrade and not test['SimulationData']['Inverse']
    catalog.update(first)
chapter_topics=topics(chapter)
assert len(chapter_topics)==5 and not any(chapter_topics.values())
catalog.update(chapter_topics)
timing={
    'startingunits_armor_1':60,'conquerspeed_1':60,'stealth_strength_1':120,'vanguard_armor_1':180,'productionspeed_prod1':180,
    'vehicle_listeningpost_toughness_1':180,'outrider_meleedamage_1':180,'tank_invulsave_1':180,'walker_toughness_1':180,
    'veterancy_production2_1':150,'production3_xp_buff_1':150,'aoc_boost_1':150,'advancedprod_damage_1':180,
    'production2_productionspeed_terminator':180,'reservespeed_skipmarker_1':120,'resistance_meleedamage_1':90,
    'veterancy_common_1':150,'reserve_slots_1':180,'redeployment_slots_1':180}
assert set(catalog)=={'res_spm_'+k for k in timing}
for name in catalog:
    item=table[name]
    data=item['SimulationData']
    assert data['Faction']==1 and data['Cost']==[] and not data['DependsOnResearch'] and not overrides(data)
    assert data['_duration']==timing[name[8:]]
    gates=children(name,item['Conditions'])
    if name not in chapter_topics or name=='res_spm_resistance_meleedamage_1':
        assert not gates
        continue
    requirement,=gates
    if name in ('res_spm_reservespeed_skipmarker_1','res_spm_veterancy_common_1'):
        matches,upgrade_any=children(name,requirement['OrConditions'])
        assert not requirement['SimulationData']['Inverse'] and not upgrade_any['SimulationData']['Inverse']
        leaves=children(name,upgrade_any['OrConditions'])
        assert [byid[r['Structure']['m_PathID']] for r in leaves]==advanced
        assert all(r['SimulationData']['Amount']==1 and not r['SimulationData']['IncludesAllStructuresPhases']
                   and not r['SimulationData']['Inverse'] for r in leaves)
        needed=basic
    else:
        matches,needed=requirement,advanced
    assert matches['SimulationData']==dict(Inverse=0,ValidateTargetInstead=0,EntriesNeededForFulfillment=2,
                                          NeedsUniqueEntries=1,ConstructionSitesContributeToCount=0)
    assert [(byid[r['Structure']['m_PathID']],r['Amount']) for r in matches['Structures']]==[(n,1) for n in needed]
print('Native research: 19 distinct topics, 5/5/4 military + 5 Strategium. All 3 S1 -> S2 conversions and 7 gated topics verified. Two Strategium gates = two unique finished S1 OR any S2; two more require two distinct finished S2.')
print('Vanguard topics retained from stock: presence does not imply a valid recipient in the private roster.')
native=options(menus[bar]['donor'])[regular]['SimulationData']
assert price(native)==(400,0) and native['_buildTime']==15
assert set(x for x in native['_skirmishOverrides']['_serializedOverrideEntries'] if x)=={'ResourceCostArray|OVERRIDE_KEY_ResourceCost|[{"TypeOfResource":0,"Amount":400.0}]','Float|OVERRIDE_KEY_Duration|15.0'}
phases=sorted(n for n in table if n.startswith('gp_spm_')and n.endswith('_default'))
assert len(phases)==7
for n in phases:
    d=table[n]
    assert d['BuilderUnit']['m_PathID']==0
    original=[byid[k['m_PathID']]for k in d['DesiredProductionStructures']]
    assert basic[0] in original
print('AI: 7 native Space Marine phases; no BT AI operation or donor remap.')
# Mutually exclusive budget examples: net income after upkeep, not a prediction of map settings.
def earliest(opening,net,cost):
    if opening>=cost:return 0
    return math.ceil(60*(cost-opening)/net) if net else math.inf
def play(opening,net,branch):
    bank=opening*60
    built=None
    for t in range(181):
        if branch=='keep' and bank>=440*60:return t+19
        if branch=='barracks':
            if built is None and bank>=200*60:bank-=200*60;built=t+20
            if built is not None and built<=t and bank>=400*60:return t+15
        bank+=net
    return math.inf
cases=0
for opening in (0,1,199,200,399,400,439,440,600,1000):
    for net in (0,100,150,163,164,200,218,219,310,400,700):
        for branch in ('keep','barracks'):
            actual=play(opening,net,branch)
            want=earliest(opening,net,440)+19 if branch=='keep' else max(earliest(opening,net,200)+20,earliest(opening,net,600))+15
            assert min(actual,181)==min(want,181)
            if net>=(164 if branch=='keep' else 219):assert actual<=180
            cases+=1
assert play(439,0,'keep')==math.inf and play(440,0,'keep')==19
assert play(599,0,'barracks')==math.inf and play(600,0,'barracks')==35
assert play(0,163,'keep')==181 and play(0,164,'keep')==180
assert play(0,200,'keep')==151 and play(0,200,'barracks')==195
assert play(0,218,'barracks')==181 and play(0,219,'barracks')==180
assert play(0,310,'keep')==105 and play(0,310,'barracks')==132
print(f'Opening 0..180s: {cases} budget cases. Zero starting bank / 200 net per minute: Keep 151s, barracks+rifles 195s (outside window); at 310 net: 105s / 132s. Minimum integer net/min to finish by 180s: 164 / 219. No actual spawn, AI, resource ticks or repair animation executed.')

# The two officers use the same Keep. Neither a missing resource nor a queued
# second officer can be treated as a completed prerequisite for the third.
def seats_finish(req,power,req_per_min,power_per_min,sanctum_at):
    r2,p2,t2=prices[2]
    r3,p3,t3=prices[3]
    second=max(earliest(req,req_per_min,r2),earliest(power,power_per_min,p2))+t2
    third=max(second,sanctum_at,earliest(req,req_per_min,r2+r3),earliest(power,power_per_min,p2+p3))+t3
    return second,third

for r,p in ((499,45),(500,44),(0,0)):
    assert seats_finish(r,p,0,0,0)==(math.inf,math.inf)
for r,p in ((500,45),(1349,145),(1350,144)):
    assert seats_finish(r,p,0,0,0)==(28,math.inf)
assert seats_finish(1350,145,0,0,0)==(28,68)
assert seats_finish(1350,145,0,0,29)==(28,69)
assert seats_finish(0,0,500,45,0)==(88,234)
assert seats_finish(1349,144,1,1,0)==(28,100)
print('Seat budget: 10 boundary cases, including zero income and one-unit shortfalls. Fully funded from military tier II: II 28s; III 68s if the Sanctum is ready by 28s. Excludes queue and spawn latency.')
