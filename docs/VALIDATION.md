# 验证指南

目标游戏版本为 `v0.115.0`（公开测试分支），生成适用于标准单人模式。核心测试无需游戏或外部服务。GameSmoke 读取本机游戏程序集，在控制台中运行。两者均以退出码和本次输出为准。

## 自动检查

```powershell
dotnet run --project tests/Forge.Tests -c Release
$env:STS2_GAME_DIR = 'C:\Games\Slay the Spire 2'
dotnet run --project tests/Forge.GameSmoke -c Release
# 或运行完整测试、编译与打包：
.\build.ps1 -GameDir $env:STS2_GAME_DIR
```

核心测试覆盖两个完整形态、统一选择/来源/表达式、规则组额度与事件序号、有限生命周期、16 组角色机制校验、设计视图精简，以及网络、取消、诊断与候选池流程。GameSmoke 使用真实 v0.115.0 程序集，检查六角色的卡池与能量图标、标准模式生成资格、原生模型别名、升级后的目标/效果结构/费用/关键词、X 资源费用、保存恢复、实例引用、规则快照与历史事件筛选、原生伤害预览及 Harmony 契约。

这些检查不能证明实际 UI 布局、卡牌平衡、游戏中的效果执行或任意战斗检查点恢复正确。不要把历史测试数量当作当前验证结果。

生成持续效果使用嵌入 DLL 的 Ciallo 涅奥图标：64px 用于血条下方与悬浮说明，256px 用于施加、移除及闪烁效果。GameSmoke 检查两份 RGBA PNG 的打包、尺寸及纹理 getter 补丁；不在控制台创建 Godot 纹理。实机仍需检查施加生成能力后的小图标、悬浮说明和动画，并核对力量、敏捷等原生状态保持自己的图标，以及读档后图标正常。

v9 事件检查覆盖逐段伤害等回调、正数格挡/铸造/星与带符号能力变化、攻击逐段计数、含格挡/未格挡伤害、来源卡/来源类别/来源生物、能力正负面与临时性、抽牌/虚无原因、球类型、多目标去重、触发出牌实付资源、规则克隆/保存恢复和旧版本候选池拒绝。检查移除的整次攻击事件不能解析、提示词不再暴露该事件、实付资源与连打筛选只允许 card_played。文案检查中英文主语、伤害来源与受伤者、未知施加者和原生保存恢复，避免协议字段标签出现在牌面。实机用 examples/event-cards.json 分别验证：多段及群体攻击每目标触发；完全格挡时 damage_given 与实际掉血条件的区别；减力量触发 debuff 筛选；铸造和星收益不会重入同一规则实例；自动连打只在 last_in_series 支付收益；雷霆式多目标反应涵盖全部原生命中目标；读档保持筛选和额度。原生未暴露的来源应显示/保留未知，不从当前安装规则推断。

`pick:any` 检查覆盖 JSON 校验/读档、中英文“任意张”文本、四个战斗牌堆的原生选择命令、零张/部分/全部选择（候选超过 10 张）、筛选、本牌排除、空候选不弹窗，以及旧 `choose,count:10,up_to:true` 和 `all` 行为。控制台仅跳过依赖 Godot 的选择日志与无敌人的战斗结束判断。实机应参照储君“护驾！！！”核对零张确认、部分选择、全部选择与取消后的后续效果。“刃舞节拍”式能力省略“每回合”前缀，但保留原程序的回合计数重置；首次/第 N 次和战斗范围仍显示范围。Boss 及第二 Boss 房间的 `planning.bosses` 应为 `[]`，普通/精英房间仍保留列表，精英规划不变；旧观测投影同样检查。

构筑规划检查覆盖角色背景按原生牌机制及棱彩宝石开放、未知敌人不补机制、旧观测兼容、地图字段不进入 LLM 输入及投影不修改输入。GameSmoke 检查原生 Boss/第二 Boss、精英抽袋去重与重新装袋、按可达路线场次数合并候选、无未来精英时切换下一幕及第三幕空池、保存后恢复、未消耗预定顺序不影响候选、四幕怪物 ID 与机制目录的对应，以及采集前后遭遇队列和 RNG 不变。实机仍需将生成请求中的 planning 与当前 Boss 图标、已遇精英、实际可走路线核对，并检查跨幕、读档、事件房间和替代幕；真实 LLM 的印卡质量需要实际生成后评估。

怪物信息检查另覆盖女王/三骑士的组合、四园丁数量、寄生蛙本体与后续召唤物的区分、未知阵容省略和初始生命范围保留。GameSmoke 对进阶 0/7/8/10 检查原生固定生命与生命范围在进阶 8 的变化，并确认这些读取不修改 RNG 或遭遇保存数据。机制说明核对本地 v0.111.0 怪物、状态牌和能力实现；未启动游戏验证 UI 或实际 LLM 构筑效果。

卡牌文案的批量导出、原版措辞核对表、费用／星图标与触发格挡回归流程见 [CARD_TEXT.md](CARD_TEXT.md)。

原生模型转协议 JSON、基础／升级文案对照与能力缺口分类见 [NATIVE_CARD_AUDIT.md](NATIVE_CARD_AUDIT.md)。该审计通过已核对的效果映射输出定义，保留未核对清单；不是全量原生行为等价证明。

## 本地接口联调

在一个终端运行固定响应服务：

```powershell
python tools/mock_provider.py --port 8000
```

另一个终端使用仓库示例配置：

```powershell
dotnet run --project src/Forge.Tool -- generate config.example.json examples/context.json generated.local.json
dotnet run --project src/Forge.Tool -- validate generated.local.json
dotnet run --project src/Forge.Tool -- prompt config.example.json examples/context.json prompt.local.json
```

`generate` 会实际调用本地 HTTP 服务，并默认写入 `generated.local.json.response.local.json` 响应诊断；`prompt` 完全离线。可用 `--fixture examples/complex-cards.json --card-index N`（N 为 0–4）或 `--fixture examples/star-cards.json --card-index N`（N 为 0–2）切换模拟卡牌。星机制观测示例为 `examples/regent-context.json`。

所有卡牌夹具均可直接交给 `validate`：`cards.json`、`complex-cards.json`、`high-cost-cards.json`、`star-cards.json`、`mechanic-cards.json`。模拟接口只验证传输与协议，不代表真实模型的生成质量。

## 实机验收

使用 [愚者示例牌](../examples/fool-cards.json) 检查基础与升级共享标签、哇／啾／叽组合和嵌套自动出牌只在获得旋律时触发、清空后同回合重获旋律可再次触发。检查多段射击只用一支箭、瞄准应用到射击组、松脱后箭位恢复、最后一击结算斩杀，以及悲伤的实际消耗数。GameSmoke 覆盖相关程序集契约，实机需核对箭矢动效、悬浮提示与奖励界面。

使用测试存档，记录游戏/Mod 版本、配置及复现步骤；分享材料前检查凭据与日志内容。

1. **生成时机**：本局第一场战斗入场时立即启动首次请求，无需出牌或结束回合；首战按本局房间历史判断，包括事件战斗，不限定第 2 层。后续战斗仍在敌方首回合结束后启动，包括完全格挡、敌方不攻击；未发起请求就获胜时应提交最终摘要。检查入场请求与回合/出牌触发不会重复并发、每场预算和请求间隔，读档及跨章节不会把后续战斗当作首战；已展示的奖励读档不应重新生成。`wait_on_reward` 模式在原版创建奖励列表前请求并等待，随后与原版候选一同创建生成卡、判定随机升级并处理遗物。
2. **奖励稳定**：可用候选追加到原版选项；慢请求或失败时默认模式立即给出原版奖励。晚到结果不改变已打开界面，可供之后战斗使用。分别用转经轮打普通战斗、白星打精英战斗，确认每组按 `generated_cards_per_reward` 从剩余候选中取不同的生成牌；候选不足时少放或不放，不能复用其他组的牌。检查多于两组、分别选牌/跳过、重开、重掷和 SL 后各组稳定且互不影响，日志中的选择状态仅更新对应组。
3. **候选池与读档**：重新打开、跳过、重掷、保存/加载奖励，确认无重复且选项固定，包括空奖励。重开同种子新局不得沿用上一局候选。
4. **生命周期**：同一局 SL 仅取消当前层发出的请求（包括战斗结束后仍在途的请求）；历史层请求继续生成，并通过复用的候选池供后续奖励使用。分别检查战斗中、奖励界面、下一层事件房间及连续 SL；已冻结奖励不得变化。死亡、放弃、通关、关闭游戏和切换新局时清理全部请求，旧结果不能进入新局。检查 `wait_on_reward` 和其他修改奖励的 Mod 共存。
5. **即时效果**：实际打出攻击/技能，核对力量、虚弱、易伤、格挡、全体伤害、抽牌、能量、中毒及关键词。
6. **触发效果**：逐一使用复杂示例，核对条件、多次命中、缩放、未来回合效果、随机牌堆操作、事件额度及多个独立能力实例。虚无消耗应发生在有限事件效果到期之前；递归触发不得卡死。
7. **星资源**：储君获得/支付星、按剩余星缩放，以及能量/星费用升级；核对费用图标、文本和原生扣费。
8. **保存与显示**：升级、复制、保存/加载及降级后定义与数值一致。核对卡牌/能力描述换行、占位图标、条件和动态数值；零升级增量不应误标绿色。战斗中恢复范围以原生检查点为准。
9. **白银熔炉**：前三次奖励的生成牌随原版候选升级，不额外消耗次数；后续原版随机升级不能强制生成牌升级。检查读档和重掷。
10. **日志与服务**：确认旧配置即使保留 `record_combat:true` 也不再创建或追加 `data/combats`；关闭提示词、reasoning 记录后核对开关，保留生成审计时应仍有请求结果和取消诊断。真实服务的参数支持、耗时和卡牌有效率需单独验证。
11. **多人**：确认跳过生成，保留原版奖励。
12. **结算与历史**：结算牌组包含至少 5 种不同生成牌时，历史界面分别显示各自定义与数量，不得合并成第一张牌的多份副本，也不得因此获得“熟能生巧”。实际拥有 5 张同种生成牌时仍应获奖，升级与附魔不拆分奖章计数。另检查 Highlander 的非基础牌无重复判定，以及原生非基础牌的五张计数和基础牌排除。GameSmoke 已覆盖原生历史分组、生成定义、复制、升级、附魔、保存恢复与两种奖章；实际历史界面和结算展示仍需实机验收。

v6 还需逐项实机验收：

- 基础形态与升级形态改变攻击范围、增加/移除动作、改变关键词与规则；升级预览、实际升级、复制、读档、降级一致。
- summon 与 Osty 攻击/治疗、Soul 放入不同牌堆、Doom 阈值结算。
- 每种球的生成/溢出/首末与全部激发、remove:false、被动与槽位改变、正负/暂时 Focus。
- Forge 强化或生成君王之剑；固定/随机/发现生成、状态变化、变化后的牌堆位置与升级。
- 多张弃牌的 Sly 顺序、小刀触发、select 绑定后的费用与临时保留/奇巧、自动打出。
- 每回合第一张匹配牌包括规则建立前的历史；条件失败不消耗 limit；规则组多个收益只占一次额度；建立规则的打出不触发自身。
- 有限 turn_start/next_turn 到期、规则来源升级后快照不变、this_card 指向原实例而非复制品。
- literal 资源图标、动态公式、力量/虚弱/易伤与格挡预览、不同角色能量颜色。
- OBSERVATION_JSON 不含会话/协议元数据与原始嵌套 state；完整内部审计仍保留；查看器同时显示基础与升级形态。

自动检查不能替代这些实机项目，也不能证明任意战斗检查点恢复正确。

## 发布前检查

- 查看 `git status` 与待提交差异，确认 `config.example.json` 无凭据。
- 检查当前文件及 Git 历史中的凭据；`.gitignore` 不会移除已跟踪文件或历史内容。
- 确认包中只有 Mod 文件、无凭据的示例配置和公开文档/示例，不含 `config.json`、`data`、日志或游戏程序集。
- 发布说明列明实际执行的检查、目标游戏版本及未完成的实机项目。

本轮 v6 额外实机验收：暗影飞刃升级时小刀 1→2 的 2 应绿色高亮，复制/重复/选牌数量同样检查；战斗日志应区分 monster/elite/boss 和事件来源，生成牌打出记录 origin:generated；生命 39/79 的 hp < max_hp × 0.5 或 hp < max_hp ÷ 2 应触发、40/80 不触发。检查有力量、虚弱、易伤时的小数伤害预览与实际结算，确认没有提前取整。


v7 实机验收：狂宴式单体伤害斩杀增最大生命与回血、贪婪之手式金币收益；击杀随从不触发、特殊分段敌人沿用原版资格；全体伤害击杀多名敌人只结算一次，目标表达式不同的拆分伤害同样一次；repeat 每次独立判定，最后一击仍结算全部斩杀收益。检查非永久战斗动作（抽牌、生成、状态、嵌套伤害）的原生结束阶段行为，普通后续动作不在战斗结束后执行。检查金币减少归零、最大生命减少及当前生命扣减，基础/升级斩杀数值高亮、手牌预览、规则描述与存档读写。

### Native reward pipeline regression

- Verify generated cards receive native random upgrades (including later acts), all three eggs, Fresnel Lens and Silver Crucible on the reward screen before selection. The crucible consumes one charge per reward, including its third charge.
- Verify listener-only block cards cannot receive Nimble; immediate block, including nested on-fatal block, remains eligible. Mixed cards receive enchantment bonuses only on immediate block.
- Verify prefetch never waits and freezes at reward creation; waiting mode waits before reward population. Reopening does not duplicate cards or relic charges. Native rerolls retain frozen generated definitions; pool replacement remains deferred.
- Verify save/load retains generated definitions, native upgrades and enchantments; manual/event/shop rewards remain unchanged.
