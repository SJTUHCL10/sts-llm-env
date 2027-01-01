# 原版卡牌描述的金色高亮

数据来自本机 v0.115.0 (5b7e59a8) 的 `localization/{eng,zhs}/cards.json`。只统计键名以 `.description` 结尾的文本，每组 `[gold]…[/gold]` 计一次。同一描述内重复出现会重复计数。按原始内容区分大小写、单复数和动态模板，不展开变量。英文 `CHARGE.description` 多出一个结束标签，按最先配对的标签统计。

[CardHighlights.cs](../src/Forge.Core/CardHighlights.cs) 在游戏显示前处理生成牌和能力说明，沿用原有措辞。词表按生成牌支持的效果选取。原版同一个词有时有多种格式，例如 14 条英文「Shoot an Arrow」中有 13 条同时标记两个词，因此生成牌也同时标记。普通牌型和伤害描述一般保持原色。中文区分消耗牌与支付资源、生成充能球与生成牌、变化为另一张牌与层数变化。

## 英文

746 条描述中有 528 条使用金色，合计 895 处，分为 100 种原始写法。

| 标签内文本 | 次数 |
| --- | ---: |
| `Block` | 145 |
| `Hand` | 140 |
| `Draw Pile` | 47 |
| `Vulnerable` | 34 |
| `Strength` | 33 |
| `Channel` | 27 |
| `Weak` | 26 |
| `Discard Pile` | 25 |
| `Doom` | 22 |
| `Osty` | 20 |
| `Shoot` | 17 |
| `Poison` | 16 |
| `Exhaust` | 16 |
| `Arrow` | 16 |
| `Sadness` | 14 |
| `Melody` | 14 |
| `Forge` | 13 |
| `Exhausted` | 13 |
| `Summon` | 12 |
| `Aim` | 9 |
| `Lightning` | 9 |
| `Transform` | 9 |
| `Frost` | 9 |
| `Dexterity` | 8 |
| `Upgrade` | 8 |
| `Ethereal` | 8 |
| `Focus` | 8 |
| `Impaled` | 8 |
| `Soul` | 8 |
| `Upgraded` | 7 |
| `Exhaust Pile` | 7 |
| `Stretch` | 7 |
| `Retain` | 7 |
| `Dark` | 6 |
| `{Cards:plural:Shiv\|Shivs}` | 5 |
| `Sovereign Blade` | 5 |
| `Evoke` | 5 |
| `Gold` | 5 |
| `Shivs` | 4 |
| `Joy` | 4 |
| `Deck` | 4 |
| `Vigor` | 4 |
| `Fatal` | 4 |
| `Glass` | 4 |
| `Replay` | 4 |
| `Shiv` | 4 |
| `Dislodge` | 4 |
| `Intangible` | 3 |
| `Dazed` | 3 |
| `Osty's` | 3 |
| `Shot` | 3 |
| `Plating` | 3 |
| `Plasma` | 3 |
| `Thorns` | 2 |
| `Channeled` | 2 |
| `Hands` | 2 |
| `{Cards:plural:Soul\|Souls}` | 2 |
| `Debris` | 2 |
| `Sly` | 2 |
| `Powers` | 1 |
| `Rare` | 1 |
| `Forges` | 1 |
| `{IfUpgraded:show:Minion Strike+\|Minion Strike}` | 1 |
| `Rest Site` | 1 |
| `{Cards:plural:{IfUpgraded:show:Minion Dive Bomb+\|Minion Dive Bomb}` | 1 |
| `{IfUpgraded:show:Fuel+\|Fuel}` | 1 |
| `{IfUpgraded:show:Souls+\|Souls}` | 1 |
| `?` | 1 |
| `Abundance` | 1 |
| `Dislodges` | 1 |
| `Impale` | 1 |
| `Artifact` | 1 |
| `Wounds` | 1 |
| `{IfUpgraded:show:The Shot+\|The Shot}` | 1 |
| `Sandpit` | 1 |
| `{IfUpgraded:show:Minion Sacrifice+\|Minion Sacrifice}` | 1 |
| `Slimed` | 1 |
| `{Cards:plural:{IfUpgraded:show:Shiv+\|Shiv}\|{IfUpgraded:show:Shivs+\|Shivs}}` | 1 |
| `Arrows` | 1 |
| `Channels` | 1 |
| `Attack` | 1 |
| `{CalculatedShivs:plural:Shiv\|Shivs}` | 1 |
| `{Shivs:plural:Shiv\|Shivs}` | 1 |
| `Tarot` | 1 |
| `Burn` | 1 |
| `{IfUpgraded:show:Giant Rock+\|Giant Rock}` | 1 |
| `Max HP` | 1 |
| `{Repeat:plural:Arrow\|Arrows}` | 1 |
| `{IfUpgraded:show:Soul+\|Soul}` | 1 |
| `Sweeping Gaze` | 1 |
| `Frail` | 1 |
| `Melodies` | 1 |
| `{IfUpgraded:show:Shiv+\|Shiv}` | 1 |
| `Curses` | 1 |
| `{IfUpgraded:show:Shivs+\|Shivs}` | 1 |
| `Soot` | 1 |
| `Evoke Lightning` | 1 |
| `Void` | 1 |
| `Channel Lightning` | 1 |
| `Stun` | 1 |

## 简体中文

725 条描述中有 528 条使用金色，合计 894 处，分为 85 种原始写法。

| 标签内文本 | 次数 |
| --- | ---: |
| `格挡` | 145 |
| `手牌` | 141 |
| `抽牌堆` | 47 |
| `易伤` | 34 |
| `力量` | 33 |
| `生成` | 29 |
| `消耗` | 28 |
| `虚弱` | 26 |
| `弃牌堆` | 25 |
| `奥斯提` | 23 |
| `灾厄` | 22 |
| `箭矢` | 18 |
| `发射` | 17 |
| `中毒` | 16 |
| `小刀` | 15 |
| `旋律` | 15 |
| `悲伤` | 14 |
| `铸造` | 14 |
| `召唤` | 12 |
| `升级` | 10 |
| `闪电` | 10 |
| `灵魂` | 10 |
| `瞄准` | 9 |
| `变化` | 9 |
| `扎穿` | 9 |
| `敏捷` | 8 |
| `虚无` | 8 |
| `集中` | 8 |
| `消耗牌堆` | 7 |
| `拉伸` | 7 |
| `冰霜` | 7 |
| `保留` | 7 |
| `君王之剑` | 5 |
| `黑暗` | 5 |
| `激发` | 5 |
| `金币` | 5 |
| `松脱` | 5 |
| `喜悦` | 4 |
| `牌组` | 4 |
| `活力` | 4 |
| `斩杀` | 4 |
| `玻璃` | 4 |
| `重放` | 4 |
| `无实体` | 3 |
| `晕眩` | 3 |
| `射击` | 3 |
| `覆甲` | 3 |
| `等离子` | 3 |
| `{IfUpgraded:show:小刀+\|小刀}` | 3 |
| `升级过的` | 3 |
| `荆棘` | 2 |
| `碎屑` | 2 |
| `{IfUpgraded:show:灵魂+\|灵魂}` | 2 |
| `奇巧` | 2 |
| `冰霜充能球` | 2 |
| `升级过` | 2 |
| `能力` | 1 |
| `稀有` | 1 |
| `充能球` | 1 |
| `{IfUpgraded:show:仆从打击+\|仆从打击}` | 1 |
| `休息处` | 1 |
| `{IfUpgraded:show:仆从俯冲+\|仆从俯冲}` | 1 |
| `{IfUpgraded:show:燃料+\|燃料}` | 1 |
| `个黑暗` | 1 |
| `?` | 1 |
| `富足` | 1 |
| `人工制品` | 1 |
| `伤口` | 1 |
| `{IfUpgraded:show:全力射击+\|全力射击}` | 1 |
| `沙坑` | 1 |
| `{IfUpgraded:show:仆从捐躯+\|仆从捐躯}` | 1 |
| `黏液` | 1 |
| `攻击牌` | 1 |
| `塔罗牌` | 1 |
| `灼伤` | 1 |
| `{IfUpgraded:show:巨石+\|巨石}` | 1 |
| `最大生命值` | 1 |
| `扫荡凝视` | 1 |
| `脆弱` | 1 |
| `诅咒` | 1 |
| `煤灰` | 1 |
| `激发闪电` | 1 |
| `虚空` | 1 |
| `生成过` | 1 |
| `击晕` | 1 |
