# Warhammer 40,000: Dawn of War IV — Black Templars: Eternal Crusade (ModKit Slot 9)

- **Nexus Mods Release:** [Black Templars - Eternal Crusade (#167)](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/167)
- **Sister Chapter Repo:** [dow4-ultramar-faction (Slot 7)](https://github.com/yanxingsheng2021gz-max/dow4-ultramar-faction)
- **License:** MIT (`LICENSE`). Third-party `SharpGLTF.Core.dll` (1.0.6, MIT) and portraits/icons are omitted from this source repo; place `SharpGLTF.Core.dll` in `lib/` to build locally.

---

# 黑色圣堂：永恒远征 V1.0 | Black Templars: Eternal Crusade

本版用于新开的本地单人遭遇战。大厅选独立的「黑色圣堂」，固定首将为大元帅海尔布雷希特。进战后由星际战士原生规则管理基地、资源、研究、战甲、建筑升级和命令点。黑堂自己的兵表、三将与誓言只作用于本机确认的黑堂玩家。仅给普通星际战士换上黑堂涂装不会激活本模组。

## 开局和发展

- 开局遵守地图的英雄规则。允许自动派将时由游戏派出一次；若对局要求招募主将，仍由原生总部处理。标准遭遇战保留 1 队原版渗透者，不改地图出兵，不额外送英雄或十字军。8 人十字军可从总部或兵营招募。
- 用原建造键（默认 B）或锤子开菜单。使用原版总部和七种建造选项。原版判断己方已完工总部附近 120 范围；远端工地需额外的起始阶段，相应研究仍可省去这个阶段。场景限制和地块规则照常。
- 原版生产建筑 I、II 级都能提供黑堂兵表。原版礼拜堂要求两种生产建筑时，两座兵营只算一种；研究若明确要求两类二级建筑，需分别升级。原生建筑身份与科技前置保留，黑堂对四项研究单独调整了受益单位。
- 兵营可招十字军、爆弹步枪仲裁者。建好军械库后，同一兵营可再招剑卫小队和一名帝皇冠军。只有实物完工才计入军械库和副将前置，工地和研究中心不算。
- 总部可在牧师格里马尔杜斯与堡主之间选第二位。第二位首次出场才确定顺位；取消训练可以改选。第三位要求三座军事建筑齐备且第二位曾经出场，第二位阵亡不重置。副将阵亡按原价重招。收费、取消和退款由游戏负责。

| 单位 | 征用 / 电力 | 时间 | 人口 | 说明 |
| --- | ---: | ---: | ---: | --- |
| 大元帅海尔布雷希特 | 按原生规则 | 按场景 | 原生 | 唯一大厅主将；使用原生终结者连长身份 |
| 第二位（II） | 500 / 45 | 28 秒 | 6 | 兵营 + 军械库，在总部二选一 |
| 第三位（III） | 850 / 100 | 40 秒 | 6 | 另建英杰圣所，第二位曾出场，在总部招剩余一人 |
| 十字军小队 | 440 / 0 | 19 秒 | 8 | 8 人，近伤 ×0.95，维护 36，总部和兵营同价 |
| 剑卫小队 | 520 / 30 | 24 秒 | 8 | 4 人，近伤 ×1.25，穿甲 +2，维护 45 |
| 帝皇冠军 | 500 / 40 | 28 秒 | 5 | 单人，护甲 6，维护 40，本方在场和生产队列合计限一 |

帝皇冠军不占指挥官名额。近战武器目标倍率 ×2.15、穿甲 +3、对英雄额外 ×1.25，常驻免疫踉跄和击倒。基础生命 ×3.5，上限 3,600；上一实机版本在本机原型上读回 800 → 2,800、穿甲 5 → 8。常规配置的动力剑原型为 2,800/分钟；按倍率算为 6,020/分钟，对英雄 7,525/分钟，均是未扣减伤的理论值，不是面板保证值或命中测量。战斗日志会区分基础与实际可读的修正。

第二位指挥官、剑卫和冠军共 1,520 征用、115 电力、19 人口。三笔基础训练时长相加 80 秒；总部和单座兵营空闲且并行时，兵营两笔合计 52 秒，不含等资源和移动。

## 大元帅与堡主

- 海尔布雷希特：基础近战倍率 ×1.25，穿甲 +1。使用原生战吼时，保留原生技能效果和冷却，发动后 8 秒内，本人及身边 22 范围内的圣堂近战步兵近战攻速额外提高 8%。
- 堡主：最高模型精度使用深红甲、象牙白盔、黑肩白十字和金边；其余可见精度沿用原生材质与简化分色，避免远景加载独立材质，可独立缩放的外观放大 22%，不改战斗判定。以一名终结者军士出场，固定动力拳与风暴爆弹枪，不可换装突击炮或重喷火器。不能编入小队或倒地救起，阵亡后回总部按原顺位重招。护甲 8，人口 6，维护 28。基本生命 700，按独立单人编制修正至 2,800；近战 ×1.45，穿甲 +1，远程不额外减伤。保留追击光环与集火标记。两种招募顺位同一套战斗数值，不能重复招一位堡主。
- 牧师：保留原生牧师装备与祷文、近身支援和回血，不占主将英雄位。第二、第三位仍在总部招募。

## 战团研究

只有研究完成才生效。沿用原研发表、耗时和建筑前置，不会因切换阵营送科技或重复叠加。

- 狂热进军：替换兵营先遣隐匿科技，十字军和四人剑卫基础移速 +5%。
- 圣堂铁律：替换升级兵营的先遣耐久科技，十字军和四人剑卫承伤 ×0.94。
- 军械库老练：原有单位之外，加入黑堂救赎者无畏、角斗士和反重力行刑者。战团礼拜堂的战斗演练回想另加入十字军、剑卫和剑卫终结者。两项均针对新招单位的初始老练，不追加帝皇冠军和指挥官。
- 其他研究依原版标签判定。例如基础步兵护甲仍有步枪仲裁者目标，不保证覆盖替换后的每个单位。

## 圣战之怒和誓言

**圣战之怒 / Crusader's Wrath** 占用原生大元帅个人策略格（默认 F2），不额外加按钮。仅适用于允许策略、计费与冷却吻合的遭遇战，原版命令点系统扣 2 点，持续 18 模拟秒，冷却 75 秒。生效后不再召唤终结者。若原生模板、权限或费用未通过核验，保持原版，不额外发点。

以在场且未倒地的大元帅为中心，24 米内本方大元帅、十字军、剑卫、堡主、剑卫终结者和冠军近伤 +25%、穿甲 +2、移速 +15%、抗踉跄和击倒 +50 个百分点；叠加「挑战」时额外近伤变为 +35%。出圈不再受益，主将倒地或离场终止。穿甲上限 10，抗性上限 100%。不作用于远程补位部队或车辆。发动时从大元帅的语音库选取原生战吼，交给游戏语音系统播放，不额外施放战吼技能。金色冲击环从大元帅脚下向外展开，随后显示跟随主将的淡金色范围圈。

四格誓言独立于三项原生策略。首格「憎巫」常驻，后面「挑战」「荣誉」「净化」互斥，切换冷却 35 秒。常规光环半径 22；大元帅强化近战并决斗，牧师减伤回血，堡主提速追击、标记集火。十字军的近战与冲锋单击倍率（含本体、光环、集火和誓言）最高 ×1.20，圣战之怒期间最高 ×1.45，不限制原版科技、攻速与目标修正。其他单位非策略时支援伤害倍率上限 ×1.45，大元帅决斗时本人最高 ×1.75，追击提速上限 20%，常规抗踉跄和击倒最高 70%，冠军例外。没有智库和老兵晋升。

## 载具与重装

- 先锋骑手 415/15、18 秒，保留原版冲锋与维护 36，仅受指挥官支援；救赎者无畏 565/65、30 秒，仅受誓言；剑卫终结者 585/40、30 秒，光环与誓言均生效，常规抗性 +10 个百分点。
- 圣堂角斗士 630/70、30 秒；圣堂反重力行刑者 735/90、45 秒。锁定 18 格以内敌方载具或重步兵时，远伤 ×1.18、穿甲 +1，其他目标 ×0.88。均不受誓言、光环和集火。根除者保留原版。
- 换跳包或载具武器可能转换为另一原生单位。转换后以该单位实际属性为准，不承诺继承所有黑堂改装。

## 安装和回退

要求 Steam Patch 2（7153.120364 / build 27447005）、BepInEx IL2CPP 6.0.0-be.793、DoW4.ModKit 0.5.0；MCM 0.5.6 可选。9 号阵营槽须空闲。不要开启 AllowUnknownBuild。未适配战役、行星征服、联机、最后抵抗、回放和读档续战。AI 使用原版规则，不把人类玩家的专用生产表和战斗机制套给电脑。

退出游戏后，以含 DawnOfWar4.exe 的内层目录为根，合并 ZIP 的 BepInEx 文件夹，不要替换整个 plugins。升级或回退先在游戏外备份下面两处，个人模型及设置另存。仅替换或移走这两个黑堂目录，不混用不同修订。本版在选中面板和建造菜单悬停处使用黑堂建筑名，保留原版图标、资源成本与前置。

- `BepInEx/plugins/BlackTemplars/`
- `BepInEx/plugins/DoW4.ModKit.Packs/BlackTemplars/`

大厅的阵营徽标是透明底银白粗铁十字，指挥官栏是大元帅特写，圣战之怒使用骷髅盔缩略图。底栏与招募采用人物卡，右下角选中详情使用原生图像和黑堂说明。帝皇冠军沿用剑卫军士模型，黑甲黑盔、象牙白肩、黑十字、金边与骨白战袍；只调现有颜色槽。若持续检测到错误着色器，该模型回退至原生涂装。默认黑堂方案使用游戏内置底色与角色配色，个人涂装优先。MCM 可切中英文字、战团涂装、可选 GLB 和局部替换。四个外挂位置为空，不提供低模占位物。使用说明见 `Assets/Regalia/GLB_DROPIN_SPEC.md`。

出现问题请在重启前保留 BepInEx/LogOutput.log，关注 [BT Native]、[BT Tech UI]、[BT Names]、[BT Recruit]、[BT Opening]、[BT Production]、[BT Paint]、[BT Voice]、[BT Wrath]、[Triad] 和 [Combat]。本次为离线验证的本机候选，需新对局确认。

## English

Select Black Templars (lobby slot 9) for a new local single-player skirmish. High Marshal Helbrecht is the only starting commander. The battle uses Space Marine rules and the stock Terminator Captain. Native construction, base distance, research, equipment, resources and command points remain in charge. Only the confirmed local chapter receives the private recruitment roster and vows. Standard skirmishes keep one native Infiltrator Squad. Recruit eight-model Crusader Squads from the Keep or Barracks. Crusader melee and charge damage starts at 0.95x and is capped after chapter buffs at 1.20x (1.45x during Wrath), before attack speed and native modifiers. The Champion uses a black helm, ivory pauldrons, black crosses, gold trim and bone cloth where supported. Persistent shader errors revert that model to stock paint. A stock Space Marine with the same paint or hero does not qualify.

Choose Grimaldus or the Castellan at HQ after Barracks and Armoury (500 requisition / 45 power, 28s, 6 population). Add the Sanctum after the first deployment of II to recruit the remaining officer (850/100, 40s, 6 population). Either building tier counts; duplicate buildings cannot substitute for a missing family. The Champion is separate, capped at one, and immune to stagger and knockdown.

Helbrecht has a 1.25x melee profile and grants 8% extra melee attack speed within 22 range for 8 seconds after Battle Cry. The Castellan now uses a single Terminator Sergeant with power fist, storm bolter, 2,800 base health after scaling, armour 8 and 1.45x melee damage. He retains pursuit and focus fire. His loadout is fixed; he cannot attach or be revived. Rehire him at HQ in the same seat after death. The highest detail Castellan wears crimson armour with an ivory helmet and gold trim. Other visible levels use stock materials with simplified colours. An isolated visual rig is scaled to 122% when available.

Zealous Advance (+5% movement) and Templar Discipline (6% less damage) replace two scout-only topics for Crusaders and Sword Brethren. Starting veterancy extends to three Templar vehicles and three infantry squads, not the Champion or officers.

Crusader's Wrath routes the Terminator Captain's Battle Cry line to the game's voice director without casting Battle Cry. It replaces the High Marshal's native reinforcement stratagem when verified. It costs 2 CP, lasts 18s and has a 75s cooldown. Within 24 m, Helbrecht and friendly signature melee infantry gain +25% melee damage (+35% with Challenge), +2 penetration, +15% move speed and +50 percentage points of stagger and knockdown resistance. A gold ring follows the Marshal. The effect ends if he falls. No extra command-point grant or additional button.

Merge BepInEx beside DawnOfWar4.exe after backing up both BlackTemplars folders listed above. Preserve personal configurations and models. Restore both folders together to revert. Stock AI, game-provided artwork and the default loadout rules are retained. No multiplayer, campaign, Conquest, replay or save-resume support. The supplied thumbnail and headshot are for this local build. Offline verification is not live gameplay validation.

Includes [SharpGLTF.Core 1.0.6](https://www.nuget.org/packages/SharpGLTF.Core/1.0.6), net6.0, by Vicente Penades, MIT; see SharpGLTF-LICENSE.txt. No third-party mod art, game assets, music or executable scripts are redistributed. Unofficial, non-commercial fan project.
