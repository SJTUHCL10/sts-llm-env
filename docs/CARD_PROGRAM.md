# 卡牌协议 v12

LLM 返回 `{"cards":[...]}`。游戏侧校验卡牌定义，通过原生命令执行，并从定义生成牌面文案。v12 新增能力变化方向筛选、绝对值和取余。候选池使用协议号 12。旧卡牌不迁移，尤其是受伤反击规则要把攻击者写为 `event.actor`。

## 两个完整形态

```json
{
  "name": "涅奥的低语",
  "type": "attack",
  "rarity": "common",
  "forms": [
    {"cost":{"energy":1},"effects":[{"kind":"damage","target":"enemy","amount":7}]},
    {"cost":{"energy":1},"effects":[{"kind":"damage","target":"all_enemies","amount":9},{"kind":"draw","amount":1}]}
  ]
}
```

`forms[0]` 为基础形态，`forms[1]` 为升级形态，必须恰好两个。每个形态独立声明费用、关键词、即时效果与规则。名称、类型、稀有度及可选 `tags`、`flavor` 属于整张卡。

`tags` 可以声明 `strike/defend/shiv/minion/wah/cho/ki`，每项至多一次。射击与奥斯提攻击会分别推导出 `shoot`、`osty_attack`，两个形态必须在这些推导标签上保持一致。原生牌和生成牌都可以通过 `filter.tag` 读取这些标签。生成时，客户端会移除与两个形态都一致的单次冗余声明（`shoot`、`osty_attack`）。仅在模型回复中，卡牌顶层的 `cost/keywords/effects/rules` 若与基础形态对应字段完全相同也会被移除。冲突、未知字段和缺失的必填字段仍会被拒绝。存档和离线 `validate` 仍严格遵守声明规则。旋律标签按声明顺序显示在牌名前，保存的牌名保持原样。

费用为 `cost:{energy?,stars?,energy_x?,stars_x?}`，固定费用数值非负。省略 `energy` 默认为 0，省略 `stars` 表示不使用星费用；X 费用只需 `energy_x:true` 或 `stars_x:true`，不需要额外填写对应的固定费用。例如 `cost:{energy:1,stars_x:true}` 消耗 1 能量和全部星。X 标记优先于同种资源的固定费用，兼容已有显式填写 0 的定义。关键词：`exhaust/ethereal/retain/innate/sly`；能力牌允许 `retain` 和已启用职业的 `sly`，但不能带 `exhaust`。`effects`、`rules`、`keywords` 可省略。每个形态共有 1～24 个动作、最多 8 条规则；每条规则 1～8 个动作。

## 动作与目标

动作公共字段：`kind,target?,amount?,repeat?,condition?`。显式填写 `actor:"self"` 等同于省略执行者。默认目标为自己、重复一次；动作按顺序执行，随机目标每次重新抽取。无关字段会被拒绝。

| kind | 必要参数 / 附加参数 |
| --- | --- |
| damage | amount、敌人目标；actor 可为 osty |
| block / draw / gain_energy / gain_stars / heal / lose_hp | amount |
| gain_max_hp / lose_max_hp | amount；生物目标默认 self |
| gain_gold / lose_gold | amount；仅玩家自身 |
| apply_power | amount、power；力量/集中可用 until:turn |
| discard / exhaust / upgrade / play | 卡牌目标；exhaust 可用 as 绑定成功数量 |
| move | 卡牌目标、to |
| select | 卡牌目标、as；不得附带条件或重复 |
| copy | 卡牌目标、to；count 默认 1 |
| transform | 卡牌目标、card |
| create_card | card、to；count 默认 1 |
| add_keyword / remove_keyword | 卡牌目标、keyword |
| set_cost | 卡牌目标、amount、until:turn 或 combat |
| summon / forge / channel / orb_slots | amount；channel 还需 orb |
| evoke / orb_passive | 球目标；evoke 可用 remove:false |
| shoot_arrow | 攻击牌即时动作，target 为 enemy 或 random_enemy，hits 默认为 1。可嵌套在 on_shoot 和 on_fatal，禁用 rules 和 repeat |
| gain_arrow_slots | amount 个本场战斗箭位，每个新箭位自带一支箭 |
| dislodge_arrow | 敌人、随机敌人、全体敌人或事件目标；按敌人取回自己的箭，count 省略则全部取回 |

生物目标：`self/enemy/all_enemies/random_enemy/osty/event.actor/event.source/event.target/event.targets`。规则没有玩家当前选定的 `enemy`，应使用随机、全体或事件目标。即时攻击使用原生攻击修正；规则和技能中的直接伤害使用 Unpowered。`lose_hp` 绕过格挡并触发原生伤害流程。


`gain_max_hp/lose_max_hp` 使用原生最大生命命令，玩家的变化永久保留。增加上限后按实际增加量调用回血；降低上限时，当前生命超过新上限的部分走原生扣血流程（来源为卡牌）。`gain_gold/lose_gold` 永久改变玩家金币，获得金币沿用原生修正与钩子，失去金币使用 Lost 类型且最低为零。四种动作都接受非负数值或动态表达式，可用于普通 effects、rules 或 on_fatal；不限制职业。

### 斩杀

`damage` 和 `shoot_arrow` 可以附带非空 `on_fatal:[动作]`。

```json
{"kind":"damage","target":"enemy","amount":10,"on_fatal":[{"kind":"gain_max_hp","amount":3},{"kind":"gain_gold","amount":20}]}
```

伤害前记录各目标的原生 `ShouldOwnerDeathTriggerFatal()`，伤害后使用 `DamageResult.WasTargetKilled` 判断本次伤害是否击杀符合斩杀资格的目标；随从和原生特殊敌人的限制沿用游戏。每次 damage 动作最多执行一次斩杀组，全体伤害击杀多名敌人也只执行一次，包括因条件或目标数值不同而拆开的原生命令。repeat 的每次伤害独立判定；跳过或未击杀不触发。

斩杀组在伤害动作内部执行，击杀最后一个敌人仍完成已触发的组。组内可以继续使用带斩杀的 `damage`。攻击牌的即时分支还可继续发射箭矢。组继承当前打出或规则的选定目标、事件数据和来源牌。结束阶段各动作能否生效由原生命令决定，玩家死亡后停止结算。

嵌套组可读取外层绑定，组内新增绑定在离开时释放。嵌套最多六层，子动作计入形态和规则的总数，运行共享 4096 次操作预算。前序槽位先编号父动作，再编号 `on_fatal`，随后编号 `on_shoot`。斩杀收益里的 `damage_dealt` 是最近一次攻击动作的总伤害。

### 愚者

- `wah/cho/ki` 对应哇、啾、叽。即时效果能读到本牌获得的旋律，原生效果清空旋律后可以在同一回合重新获得。`{stat:"melody_count"}` 读取目前持有的不同旋律数，`{stat:"melody",id:"ki"}` 读取是否持有叽（0 或 1）。`melody_gained` 在获得旋律的牌打出后触发，携带来源牌和 `event_amount:1`，可用 `where.melody` 筛选。
- `arrow_capacity` 读取总箭位，`arrows_available` 读取可用箭数，`{stat:"impaled_arrows",of:"target"}` 读取目标身上自己的箭数。愚者有原生初始箭位，其他角色可以在射击牌进入进行中的战斗牌堆时获得首个箭位。射击用掉一支箭，`hits` 表示该次攻击的段数，计算结果为零时跳过。瞄准 `aim` 沿用原生攻击修正，拉伸 `stretch` 沿用原生格挡修正，两者都施加给自己。
- 每次 `shoot_arrow` 独立检查可用箭矢，`hits` 只消耗一支箭并命中同一目标。即使只有嵌套射击，两种形态也都需要带射击动作，自动推断发射标签。`enemy` 仍指打牌时的指定目标，已死亡时不会自动转火。`random_enemy` 每箭从当前可命中敌人中随机选择一个。没有箭或目标时跳过该箭及其收益。
- `on_shoot` 在原生射击命令返回成功后运行一次，晚于同一箭攻击的 `on_fatal`，受普通战斗结束规则约束。提前死亡使已发射的箭退回时，原生命令仍可能返回成功；此时斩杀组须由这次箭攻击实际击杀才会执行。
- `arrow_shot` 只观察实际发射，`arrow_impaled` / `arrow_dislodged` 携带受影响的生物。三种事件的 `event_amount` 都为 1，来源牌可能为空。松脱事件发生在该支箭恢复可用之前。
- `joy/sadness` 可用作固定来源和 ID 筛选。喜悦可升级，悲伤为保留、不可打出的原生状态，固定来源可创建悲伤。使用 `exhaust.as` 命名消耗结果，再用 `{stat:"result_count",id:"spent"}` 读取同组前序动作实际消耗的张数，未发生消耗时为 0。

完整示例见 [examples/fool-cards.json](../examples/fool-cards.json)。

### 奥斯提的生成限制

本机 v0.111.0 中，攻击先对原始目标计算伤害修正、荆棘和角色格挡，再由 `DieForYouPower` 将未格挡的攻击伤害转给奥斯提，最后对实际承伤者计算生命损失修正。因此奥斯提自己的格挡不会抵挡转移伤害；荆棘和易伤也不会在转移后重新计算。新生成卡禁止 `block(target:osty)`，`apply_power(target:osty)` 只允许下列别名，并继续受当前局角色机制开关限制：

| power | 奥斯提上的实际用途 |
| --- | --- |
| strength / vigor | 增加奥斯提的原生攻击伤害；技能伤害及规则触发伤害使用 Unpowered，不享受这些加成 |
| weak | 降低奥斯提的原生攻击伤害；属于负面效果 |
| buffer / intangible | 在转移后免除一次生命损失／将生命损失限制为 1 |
| artifact | 阻止直接施加给奥斯提的减益；不会代替角色阻止角色收到的减益 |
| poison / doom | 中毒扣血／灾厄达到生命值时死亡，属于负面效果；中毒仍需启用静默机制 |

禁止给奥斯提施加 dexterity/vulnerable/frail/focus/thorns/plating：分别依赖自身格挡、原始受击目标或充能球，无法改善它的常规攻击与抵挡流程。该限制只约束新生成，不删除全局状态目录，也不自动重写已保存卡的无效效果。旧定义的读取与数值语义见下方 v6 说明；旧候选池不迁移。

卡牌目标：`this_card`、`event.card`、`selected:名称`，或统一选择器：

```json
{"pile":"hand","pick":"choose","count":2,"filter":{"type":"attack"},"up_to":true}
```

- `pile`: hand/draw/discard/exhaust。
- `pick`: random/choose/any/all/first/last。`any` 由玩家选择零张至全部符合条件的牌（如储君“护驾！！！”）；`all` 自动选中全部。两者均不带 `count` 或 `up_to`。其余模式数量默认 1，数量会缩至可用张数；随机选择不重复。`up_to: true` 仅用于 `choose`，允许选零张；例如 `pick:choose,count:10,up_to:true` 表示至多选 10 张，`up_to` 本身不是数量。
- `filter`: id/type/rarity/cost/min_cost/max_cost/tag/upgraded/keyword，可组合，匹配同一张牌。cost 为等值；min_cost/max_cost 为包含边界的区间，不能与 cost 混用。费用筛选使用当前能量费用并排除 X。tag 为 strike/defend/shiv/minion/osty_attack/shoot/wah/cho/ki/tarot。`tarot` 仅用于筛选，匹配原生 `TarotCards.All` 的 22 张牌。
- `select` 绑定一次选择，后续多个动作使用同一批实例。用 `{"stat":"result_count","id":"名称"}` 读取选择完成时的张数，未选中时为 0。之后移动、弃掉或消耗这些牌都不会改变该值。绑定在当前动作组及其嵌套组内有效。
- 牌堆选择排除正在执行的来源牌。动作只操作战斗中的牌；不修改永久牌组。`this_card` 在持久规则中通过内部实例标识解析，复制品拥有新标识。

例如任意选择手牌中的状态牌并变化为小刀（选择一次，后续动作复用）：

```json
[
  {"kind":"select","target":{"pile":"hand","pick":"any","filter":{"type":"status"}},"as":"statuses"},
  {"kind":"transform","target":"selected:statuses","card":{"id":"shiv"}}
]
```

目的地 `to` 使用同一组牌堆名称；抽牌堆位置 `position` 为 top（默认）/bottom/random。多张弃牌使用原生批量命令，保证奇巧的结算顺序。自动打出通过原生 AutoPlay 选择目标与处理费用。

## 生成、变化与复制

固定来源与卡池来源共用 `card`：

```json
{"kind":"create_card","card":{"pick":"random","filter":{"tag":"minion"}},"to":"hand","count":2}
{"kind":"create_card","card":{"pick":"choose","filter":{"tag":"tarot"}},"to":"hand"}
{"kind":"create_card","card":{"id":"soul"},"to":"hand","count":2}
{"kind":"transform","target":{"pile":"hand","pick":"choose","filter":{"type":"status"}},"card":{"pool":"character","pick":"random"}}
{"kind":"create_card","card":{"pool":"colorless","pick":"choose","options":3,"filter":{"type":"skill"},"upgraded":true},"to":"hand"}
```

固定来源使用受支持的别名：soul/shiv/wound/dazed/burn/void/slimed/fuel/debris/minion_strike/minion_sacrifice/minion_dive/sovereign_blade。牌池来源的 `pool` 可省略，显式指定 character/colorless 时仅搜索该牌池。random 随机生成，choose 展示备选并选择一张，options 默认 3、上限 10。使用原生解锁与可生成性筛选，不接受任意模型路径。固定来源也支持 upgraded:true。

省略 `pool` 时，无标签默认本角色。有 `filter.tag` 时搜索所有角色牌池及符合条件的衍生牌，包括跨角色的打击和防御，不包含无色池。仆从和塔罗牌只在衍生牌池中，必须省略 `pool`。其他筛选条件仍需同时满足。牌堆筛选和事件监听只检查对应牌堆或事件的牌。

生成与变化都使用同一种来源；变化保留原生变化流程与牌堆位置。复制保留来源牌的当前原生状态。所有这些操作均局限于本场战斗。

## 数值与条件

普通数值允许整数和小数，动态数值使用小型表达式：

```json
{"add":[5,{"mul":[{"stat":"power","of":"target","id":"poison"},2]}]}
{"div":[{"stat":"max_hp","of":"osty"},2]}
{"op":"lt","left":{"stat":"hp"},"right":{"mul":[{"stat":"max_hp"},0.5]}}
```

表达式为 decimal 字面量、stat、add、sub、mul、div、abs、mod 之一；add/mul 有 2～4 个操作数，sub/div/mod 恰好两个。单目绝对值写作 `{"abs":{"stat":"event_amount"}}`。取余写作 `{"mod":[{"stat":"hand_size"},2]}`，保留小数，非零余数与被除数同号，除数为零时的处理同 div。sub 表示减法；div 使用 decimal 普通除法，中间运算不转成整数，嵌套最多六层。字面分母不能为零；运行时零分母和 decimal 溢出会中止效果。decimal 精度是有限的，不是任意精度有理数。上述半血条件在 39/79 时成立、40/80 时不成立；mul 0.5 与 div 2 等价。旧的 add 与负数乘积仍显示为减法。

表达式的整数化发生在最终使用处：repeat、生成/复制/选牌 count、channel、forge、set_cost 向零截断，非负数量负值按零处理；orb_slots 保留符号后向零截断。伤害、格挡、生命、最大生命、金币、能量、星、状态层数和召唤量保留 decimal 进入原生命令，由游戏在最终状态变更时处理整数；正数抽牌量沿用原版向上取整（1.5 抽 2 张），预览一致。固定费用、过滤费用、options、turns、occurrence 和 limit 仍为整数。离散效果优先设计成整数量。

v6 直接替换旧 div 语义，旧候选池不迁移；读取已有卡牌时也使用普通除法。新的小数语义不改为伤害倍率钩子：表达式先算出基础效果数值，再进入原生修正流程。

生物数值 `hp/max_hp/block/power` 的 `of` 默认为 `self`，其中 `power` 必须带 `id`。

| of | 读取对象 |
| --- | --- |
| self / osty | 玩家自身或奥斯提 |
| target | 当前动作的作用对象。群体动作按每个对象分别读取。没有当前对象时依次回退到事件首个目标、打牌目标 |
| enemy | 打出本牌时指定的敌人。即时动作的条件、数量或嵌套表达式中出现此引用就需要选敌，规则禁用 |
| all_enemies | 所有存活敌人的属性总和 |
| event.actor / event.source / event.target | 事件执行者、来源生物、首个受影响对象，仅规则可用 |
| event.targets | 本次事件所有受影响对象去重后的属性总和，仅规则可用 |

求和保留正负号，空集合为 0。`impaled_arrows` 必须指定 `of`，允许 target、enemy、all_enemies、event.target、event.targets，只统计自己的箭矢。`enemy_count` 统计可攻击的敌人数，不接受 `of`。存活但不可攻击的敌人参与属性求和，不计入此数量。

例如，以下三个独立动作分别根据指定敌人的易伤获得力量、根据所有存活敌人的中毒总层数获得格挡、按可攻击敌人的数量生成冰霜球。

```json
[
  {"kind":"apply_power","power":"strength","amount":{"stat":"power","id":"vulnerable","of":"enemy"}},
  {"kind":"block","amount":{"stat":"power","id":"poison","of":"all_enemies"}},
  {"kind":"channel","orb":"frost","amount":{"stat":"enemy_count"}}
]
```

满槽生成充能球会先激发最右侧的球。此时为即将入列的球预留一个栏位，`orb_count` 计入该球。激发期间的嵌套生成和减少栏位只能使用额外空位，超出部分跳过。主动激发不预留栏位，仍可通过规则补球。

玩家数值：gold/energy/stars/hand_size/draw_size/discard_size/exhaust_size/orb_count/orb_capacity。上下文数值：paid_energy/paid_stars（安装规则那次打出的实付资源快照）、event_amount、damage_dealt（最近一个伤害动作的 TotalDamage）。v8 新增 event_total_damage/event_unblocked_damage（逐段伤害事件）、event_paid_energy/event_paid_stars（card_played 的触发出牌实付资源）、event_target_count（本次事件去重后的目标数，包括随后已死亡的目标）。状态在动作执行时读取。

条件为比较 `eq/ne/gt/ge/lt/le`，或 all/any/not。条件满足后执行动作；数值不存在的事件载荷为零，不存在的卡牌/目标不产生操作。目标相关条件按每个目标评估。

## 规则、事件与计数

```json
{
  "trigger":{"event":"card_played","filter":{"type":"attack"},"occurrence":{"first":1}},
  "lifetime":"combat",
  "effects":[{"kind":"draw","amount":1},{"kind":"block","amount":3}]
}
```

规则把触发器和一组效果分开，多个收益只占一次额度。基础事件：turn_start/turn_end/card_played/card_drawn/card_discarded/card_exhausted/card_generated/damage_received/summoned/orb_channeled/orb_evoked。其余事件如下：

| event | 触发点与 event_amount | 默认范围 |
| --- | --- | --- |
| block_gained | AfterBlockGained，原生正数格挡增益量 | 自己获得格挡 |
| damage_given | AfterDamageGiven，每段每目标，TotalDamage（含格挡） | 自己造成伤害；包含奥斯提须显式指定 where.actor |
| power_amount_changed | AfterPowerAmountChanged，非零带符号变化量 | 自己身上的能力变化 |
| forged | AfterForge，正数原生铸造量 | 自己铸造 |
| stars_gained | AfterStarsGained，正数原生获得量 | 自己获得星 |
| stars_spent | AfterStarsSpent，正数原生支出量，付款期间、出牌前 | 自己花费星 |

`filter` 在五个卡牌事件中匹配事件卡；在 damage_received/damage_given/block_gained/power_amount_changed/forged 中匹配来源卡。来源卡不存在时不匹配，不用安装规则的卡补充。伤害动作现在向原生命令保留来源卡；原生没有提供来源卡的其他回调仍可能为空。

抽到／丢弃／消耗／生成一张牌时的 event.card 是被操作的牌，不能据此推断“引起该动作的模型是卡牌”；这些回调没有暴露因果模型时 source_kind 保持 unknown。card_played 的来源模型则是正在执行的卡牌。生成牌回调可以知道 creator 生物，但仍不猜测引起生成的卡牌或能力。

`where` 是与卡牌 filter 分开的事件筛选，各字段为 AND：

| 字段 | 值与限制 |
| --- | --- |
| actor / target / source | self/osty/self_or_osty/enemy/any，分别为执行者、受影响者和来源生物；any 仍要求有已知生物 |
| source_kind | card/power/relic/orb/other/unknown，原生暴露的来源模型类别；未知不表示没有原因 |
| own_turn | true 仅己方回合，false 仅非己方回合；不等同于 lifetime:turn |
| attack | 原生 powered attack 性质，只用于 damage_given/damage_received；不是按来源卡的 type 猜测 |
| direction | 仅 power_amount_changed，increase 匹配正值，decrease 匹配负值，any（默认）匹配所有非零变化。event_amount 始终带符号。 |
| power / power_type / temporary | 仅 power_amount_changed；power 为能力别名，power_type 为 buff/debuff，temporary 筛选 ITemporaryPower；按本次带符号变化判断正负面，减力量可以是 debuff |
| orb | 仅两个球事件；lightning/frost/dark/plasma/glass |
| from_hand_draw | 仅 card_drawn；true 为回合初始抽牌，false 排除初始抽牌 |
| caused_by_ethereal | 仅 card_exhausted，是否由虚无造成 |
| auto_play / last_in_series | 仅 card_played，是否自动打出／连打系列最后一次 |

显式 actor 可扩大默认执行者范围。damage_received/block_gained 的 target 可扩大默认受影响者范围；power_amount_changed 仅在 actor 和 target 都省略时默认 target=self。显式给出任一字段后只按指定关系筛选。只写 actor=self 可监听自己施加给任意对象的变化。只写 target=self 可匹配无施加者的自动消耗，actor=any 要求施加者已知。其余情况沿用默认范围。例如只写 own_turn 并不会将“自己造成伤害”扩大为“所有生物造成伤害”。多目标事件的 target 筛选表示任一目标匹配，event.targets 仍保留完整目标集合，不将其裁剪。turn_start/turn_end 的对象和阶段固定，不使用 where。原生星回调不提供来源卡、模型或来源生物，不能使用来源筛选；其他回调的未知来源也不会猜成卡牌、能力或遗物。

```json
{
  "trigger":{"event":"power_amount_changed","where":{"actor":"self","target":"enemy","power_type":"debuff"}},
  "effects":[{"kind":"damage","target":"event.target","amount":4}]
}
```

`event.actor` 是执行者，`event.source` 是已知来源生物。`event.targets` 包含本次事件所有受影响的生物，`event.target` 总是其中第一个。逐段伤害事件只有单次命中目标，激发球时保留所有目标。多目标动作仅对去重后的存活目标执行。缺失引用不操作，缺失生物数值读 0。card_played 的 target 来自该次出牌，非单目标牌可以为空。

damage_received 和 damage_given 都用 `event.actor` 表示攻击者，用 `event.target` 表示受伤者。damage_received 的 event_amount 是未格挡伤害。damage_given 按每段、每个目标分别触发，event_amount 为 TotalDamage，完全格挡仍可为正数；要求实际掉血时使用 event_unblocked_damage > 0。`where.target` 始终筛选真实受影响对象。

“黑洞”式支出后收益应使用 `card_played + where.last_in_series:true + condition event_paid_stars > 0`，避免连打重复结算实付星；不要同时给同一个支出收益再加 stars_spent 监听。stars_spent 适合“群星之子”式付款时立即获得格挡。可执行例子见 [event-cards.json](../examples/event-cards.json)。

- `occurrence:{first:N|nth:N|every:N,within:turn|combat}` 仅用于五个卡牌事件，表示原生事件的序号，默认按回合。包括规则建立以前的匹配事件；历史筛选属性（包括费用区间与标签）在事件发生时快照，之后升级牌不会改写历史。每回合第一张攻击使用 first:1。原生历史不保留完整 where 上下文，因此 occurrence 不能与 where 混用；事件筛选后的成功生效额度使用 limit。
- `limit:{count:N,within:turn|combat}` 表示规则满足自身条件后最多生效次数，默认按回合。失败条件不消耗额度；没有 limit 就不限次。它替代旧 max_per_turn，和“第几张牌”语义不同。
- `lifetime` 默认为 combat。turn 包含建立当回合，turns 默认 1；turn_start 的有限时长计数未来回合开始。next_turn 仅允许 turn_start，下一回合检查一次后到期，条件失败也到期。
- 规则在即时动作之后建立，忽略建立它的那一次打出。每次打出创建独立实例并捕获当时形态、变量与实付资源，之后升级来源牌不会改写已建立规则。
- event.card 来自卡牌事件；card_played 还提供目标。damage_received 提供攻击者与未格挡伤害；damage_given 提供单次命中的来源卡、目标与伤害；summoned 提供数量；orb_evoked 提供首个目标。

防止自递归重入，并限制触发深度和单次解析操作数量。它们是防卡死保护，不是卡牌强度限制。

## 原生状态与角色范围

状态别名：strength/dexterity/weak/vulnerable/frail/poison/doom/focus/vigor/thorns/plating/intangible/artifact/buffer。状态本身使用原生持续与叠加规则。until:turn 的力量/集中增减交给原生临时能力，在目标方回合结束时恢复。

角色扩展按[16 组机制](MECHANIC_COVERAGE.md#角色机制解锁)分别开放。角色自带本角色的全部组，棱彩宝石开放全部 16 组，跨角色原生牌只开放自身涉及的组。生成牌不作为解锁证据。开放的机制均为可选能力，没有频率或必选主题。

具体覆盖和限制见 [MECHANIC_COVERAGE.md](MECHANIC_COVERAGE.md)，可验证示例见 examples/mechanic-cards.json。

### 充能球种类与玻璃球

`channel` 的 `orb` 支持 `lightning`（闪电）、`frost`（冰霜）、`dark`（黑暗）、`plasma`（等离子）、`glass`（玻璃）以及 `random`（交给原生游戏随机选择，并非第六种球）。例如 `{"kind":"channel","orb":"glass","amount":1}`。五种球及随机选择已有协议校验、原生执行映射和中文文案支持；各球的背景说明同样进入机器人范围的 system prompt。

玻璃球的被动与激发均对所有敌人造成伤害。每次正值被动触发都会将基础值减少 1，最低为 0，额外 `orb_passive` 也会造成此衰减；正常回合结束会触发被动。激发伤害为当前经集中修正的被动值的两倍。玻璃受集中影响，等离子不受集中影响。实际数值、修正与触发仍交给原生球实现；协议不能直接修改单个球的内部存储值。
