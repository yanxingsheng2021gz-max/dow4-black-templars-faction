"""Read Patch 2 authoring tables, not game art. No Unity process or game hooks."""
import argparse
import json
import sys
from pathlib import Path

args = argparse.ArgumentParser()
args.add_argument("game", type=Path)
args.add_argument("pack", type=Path)
args.add_argument("deps", type=Path)
args.add_argument("--report", type=Path)
args.add_argument("--stdout", action="store_true")
opt = args.parse_args()
sys.path.insert(0, str(opt.deps))
import UnityPy

if not __debug__:
    raise RuntimeError("Run this check without -O")
base = opt.game.parent / "Addressables/Base"
documents, names, refs = {}, {}, {}
for prefix in ("8ed2b", "1a588", "a1372", "e7d93"):
    bundle, = base.glob(prefix + "*.bundle")
    assert bundle.stat().st_size <= 1024**2, bundle
    env = UnityPy.load(str(bundle))
    for obj in env.objects:
        if obj.type.name != "MonoBehaviour":
            continue
        doc = obj.read_typetree()
        name = doc.get("m_Name", "")
        if not name.startswith(("unit_", "upg_", "abi_")):
            continue
        assert name not in documents and obj.path_id not in names, name
        names[obj.path_id] = name
        documents[name] = doc
        refs[name] = {r["rid"]: (r["type"]["class"], r["data"])
                      for r in doc.get("references", {}).get("RefIds", [])}

def ref_name(ptr):
    return names[ptr["m_PathID"]]

def data(name, kind):
    return [item for class_name, item in refs[name].values() if class_name == kind]

def attached(name, link):
    """Traverse the object's actual serialized list rather than counting all references."""
    _, wrapper = refs[name][link["rid"]]
    return [refs[name][row["rid"]] for row in wrapper["_list"]]

def castellan():
    donor = "unit_spm_terminator_stormbolter_default"
    ids = ["unit_bt_t2_castellan", "unit_bt_t3_castellan"]
    for name, price in zip(ids, [(500, 45, 28), (850, 100, 40)]):
        row = clones[name]
        assert row["template"] == donor and row["faction"] == "SpaceMarine"
        assert (row["squadSize"], row["population"], row["armor"], row["requisitionUpkeep"]) == (1, 6, 8, 28)
        assert (row["cost"]["Requisition"], row["cost"]["Power"], row["buildTime"]) == price
        assert "upgrades" not in row
    assert not documents[donor]["SimulationData"]["IsHeroUnit"]
    assert not data(donor, "HeroData") and not data(donor, "AbilityLinkData")
    equipment, = data(donor, "UpgradeSlotsData")
    (_, slot), = attached(donor, equipment["UpgradeSlots"])
    assert slot["SlotTag"] == "equipment" and slot["SlotType"] == 2 and not slot["PreInstalledUpgradeData"]["m_PathID"]
    options = [ref_name(o["Upgrade"]) for _, o in attached(donor, slot["AvailableUpgradeOptions"])]
    assert options == ["upg_spm_terminator_hvyflamer", "upg_spm_terminator_assaultcannon"]
    for key in options:
        assert [k for k, _ in attached(key, documents[key]["UpgradeEffects"])] == ["ReplaceModelInUnitActionConfigData"]
    profile, = data(donor, "UIEntityData")
    orders = [ref_name(d["Ability"]) for _, group in attached(donor, profile["GridElementsNew"])
              for kind, d in attached(donor, group["Orders"]) if kind == "ExecuteAbilityOrder"]
    assert not profile["AttachAbility"]["m_PathID"] and orders == ["abi_com_retreat", "abi_spm_general_unit_reinforcement_slow"]
    print("Castellan II/III: stock donor has 2 model replacements; paired private loadout removes both.")
    return {"clones": ids, "donor": donor, "choices": options, "orders": orders}

def role(hero, pattern, choices, active, reach):
    donor = "unit_spm_" + pattern + "_default"
    ids = ["unit_bt_t" + str(t) + "_" + hero for t in (2, 3)]
    for name in ids:
        row = clones[name]
        assert row["template"] == donor and row["faction"] == "SpaceMarine"
        assert "upgrades" not in row and row["population"] == 6
    source = documents[donor]
    assert source["SimulationData"]["IsHeroUnit"] and len(data(donor, "HeroData")) == 1
    assert not data(donor, "AbilityLinkData")
    profile, = data(donor, "UIEntityData")
    equipment, = data(donor, "UpgradeSlotsData")
    slots = attached(donor, equipment["UpgradeSlots"])
    assert len(slots) == 5
    defaults, options, orders, layouts = [], [], [], []
    root_links = {}
    for kind, slot in slots:
        assert kind == "UpgradeSlotData" and not slot["IgnoreUpgradeActions"]
        standard = slot["PreInstalledUpgradeData"]
        layout = {"tag": slot["SlotTag"], "type": slot["SlotType"], "default": None, "options": []}
        layouts.append(layout)
        if standard["m_PathID"]:
            defaults.append(ref_name(standard))
            layout["default"] = defaults[-1]
        for opt_type, choice in attached(donor, slot["AvailableUpgradeOptions"]):
            assert opt_type == "SlotUpgradeOptionData"
            assert not attached(donor, choice["UpgradeConditions"]), (donor, choice)
            options.append(ref_name(choice["Upgrade"]))
            layout["options"].append(options[-1])
    assert len(options) == len(set(options)) == choices
    assert len(defaults) == len(set(defaults)) == 3
    for up in dict.fromkeys(defaults + options):
        record = documents[up]
        assert not record["IsWIP"] and not record["HideIfConditionsFail"]
        assert not attached(up, record["PauseUpgradeConditions"])
        grants = [ref_name(action["Ability"]) for kind, action in attached(up, record["UpgradeEffects"])
                  if kind == "AssignAbilityActionConfigData"]
        root_links[up] = grants
    grid = attached(donor, profile["GridElementsNew"])
    assert len(grid) == 5
    for _, group in grid:
        orders.extend(ref_name(d["Ability"]) for k, d in attached(donor, group["Orders"])
                      if k == "ExecuteAbilityOrder")
    assert sorted(orders) == ["abi_com_general_hero_reinforcement", "abi_com_retreat"]
    direct = [x for values in root_links.values() for x in values]
    assert len(root_links) == 11 and len(set(direct)) == len(direct) == 9
    actual = sorted(a for a in direct if documents[a]["SimulationData"]["Execution"] == 0)
    assert actual == sorted("abi_spm_" + pattern + "_" + part for part in active), actual
    graph = {}
    pending = set(direct + orders + [ref_name(profile["AttachAbility"])])
    events = []
    while pending:
        name = pending.pop()
        record = documents[name]
        dependencies = set()
        for kind, datum in refs[name].values():
            if "Hero" in kind:
                events.append([name, kind, datum.get("OnlyCheckForSelf")])
            if "Condition" in kind and not kind.endswith("List"):
                assert kind in {"IsRetreatingConditionData", "IsMeleeBoundConditionData",
                                "IsInCombatConditionData", "IsUnitAttachedConditionData"}, (name, kind)
            for key, value in datum.items():
                if "ability" in key.lower() and isinstance(value, dict) and value.get("m_PathID"):
                    child = ref_name(value)
                    assert child.startswith("abi_")
                    dependencies.add(child)
        gates = [{"type": k, "inverse": bool(d["SimulationData"].get("Inverse", 0))}
                 for k, d in attached(name, record["ExecutionConditions"])]
        graph[name] = {"mode": ("active", "passive", "hidden")[record["SimulationData"]["Execution"]],
                       "conditions": gates, "dependencies": sorted(dependencies)}
        pending.update(dependencies - graph.keys())
    assert len(graph) == reach
    assert events == ([["abi_spm_termcptuniq_aoc_onhit_new", "OnHeroMeleeDamageTriggeredActionData", 0]]
                      if hero == "helbrecht" else [])
    tags = [ref["classRef"].split(",")[0].split("+")[-1] for ref in source["SpawnlordTags"]]
    assert not tags
    print(f"{hero} II/III: 5 slots, 3 presets + {choices} menu options = 11 distinct upgrades; "
          f"9 direct grants, {len(actual)} active candidates, {reach} reachable ability records. "
          f"Native orders={len(orders)}; hero melee listeners={len(events)}.")
    return {"clones": ids, "donor": donor, "preset": defaults, "choices": options, "orders": orders,
            "slots": layouts, "attachment": ref_name(profile["AttachAbility"]),
            "barType": profile["HealthBarType"], "tags": tags, "grants": root_links,
            "activeCandidates": actual, "heroEvents": events, "abilities": graph}

ops = json.loads(opt.pack.read_text(encoding="utf-8-sig"))["ops"]
clones = {row["unit"]: row for row in ops if row["op"] == "cloneUnit"}
faction, = (row for row in ops if row["op"] == "addFaction" and row["id"] == "blacktemplars")
assert faction["heroes"] == ["unit_bt_helbrecht"] and faction["baseFaction"] == "SpaceMarine"
assert all(row["faction"] == "SpaceMarine" for row in clones.values())
crusaders = clones["unit_bt_crusaders"]
donor = crusaders["template"]
assert donor == "unit_spm_asintercessor_chainswd_default" and "upgrades" not in crusaders
equipment, = data(donor, "UpgradeSlotsData")
menu = {}
for kind, slot in attached(donor, equipment["UpgradeSlots"]):
    assert kind == "UpgradeSlotData" and not slot["PreInstalledUpgradeData"]["m_PathID"]
    assert not slot["IgnoreUpgradeActions"] and slot["SlotTag"] not in menu
    choices = menu[slot["SlotTag"]] = []
    for option, choice in attached(donor, slot["AvailableUpgradeOptions"]):
        assert option == "SlotUpgradeOptionData" and not attached(donor, choice["UpgradeConditions"])
        choices.append(ref_name(choice["Upgrade"]))
assert menu == {"equipment": ["upg_spm_asintjumppack_chainswd"],
                "sergeant": ["upg_spm_asintercessorsgt_pwrflame", "upg_spm_asintercessorsgt_hmrplasma"]}
pack, = menu["equipment"]
kind, action = attached(pack, documents[pack]["UpgradeEffects"])[0]
assert kind == "ConvertUnitActionConfigData" and ref_name(action["UnitData"]) == "unit_spm_asintjumppack_jump"
print("Crusaders donor: 2 empty slots; equipment=1 (converts to native jump squad), sergeant=2.")
summary = [
    role("helbrecht", "termcptuniq", 9,
         ("battlecry", "emergencyreserve", "cannon_attack_switch_toggle", "offense_debuff"), 15),
    role("grimaldus", "chaplainuniq", 8, ("boost_defense", "boost_offence", "charge"), 13),
    castellan(),
]
if opt.report:
    opt.report.parent.mkdir(parents=True, exist_ok=True)
    opt.report.write_text(json.dumps(summary, sort_keys=True, indent=2) + "\n", encoding="utf-8")
if opt.report or opt.stdout:
    # Keep the live gear fixture tied to the actual option/slot pairs, including
    # every additional native squad type reached by a weapon conversion.
    queue = {name: row["template"] for name, row in clones.items()}
    for native in ("unit_spm_termcptuniq_default", "unit_spm_intercessor_boltrifle_default", "unit_spm_outrider_standard_default",
                   "unit_spm_eradic_meltarifle_default"):
        queue[native] = native
    gear, done = [], set()
    while queue:
        unit, donor = queue.popitem()
        done.add(unit)
        for component in data(donor, "UpgradeSlotsData"):
            for _, slot in attached(donor, component["UpgradeSlots"]):
                for _, choice in attached(donor, slot["AvailableUpgradeOptions"]):
                    key = ref_name(choice["Upgrade"])
                    if unit in ("unit_bt_t2_castellan","unit_bt_t3_castellan"):
                        assert key in ("upg_spm_terminator_hvyflamer","upg_spm_terminator_assaultcannon")
                        continue
                    sim = documents[key]["SimulationData"]
                    assert sim["Faction"] == 1 and slot["SlotTag"] == sim["SlotTag"]
                    assert key.startswith("upg_spm_")
                    actions = attached(key, documents[key]["UpgradeEffects"])
                    targets = [ref_name(row["UnitData"]) for typ, row in actions if typ == "ConvertUnitActionConfigData"]
                    for target in targets:
                        if target not in done:
                            queue[target] = target
                    gear.append(dict(unit=unit, tag=slot["SlotTag"], id=key, targets=targets))
    assert {"unit_spm_asintjumppack_jump", "unit_spm_termcptuniq_default",
            "unit_bt_t2_grimaldus", "unit_bt_terminator"} <= {item["unit"] for item in gear}
    assert not any(item["unit"].endswith("_castellan") for item in gear)
    if opt.report:
        opt.report.with_name("gear.json").write_text(json.dumps(gear, sort_keys=True, indent=2) + "\n", encoding="utf-8")
    print(f"Gear: {len(gear)} unit-option pairs from {len(done)} unit identities; {len({x['id'] for x in gear})} distinct upgrades.")
print("PASS: six officer templates. No explicit hero/level gate in the traced slot or execution conditions. "
      "Hero reinforcement, attachment, on-hit event and native activation still require a local skirmish.")
if opt.stdout:
    print(json.dumps(summary, separators=(",", ":"), sort_keys=True))
