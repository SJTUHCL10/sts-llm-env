# 配置与排错

配置文件位于游戏的 `mods/NeowsCompany/config.json`。完整默认值见 [config.example.json](../config.example.json)。不要把真实凭据填入示例文件。

## 游戏内修改

涅奥默认位于主菜单和暂停菜单的左下角。按住左键拖动，右键点击展开菜单。勾选或取消“开启生成”会立即保存配置。选择“打开设置”可编辑完整配置，选择“恢复位置”可将涅奥移回左下角。两个菜单分别将相对位置保存在 `data/main-button.json` 和 `data/pause-button.json`，调整窗口大小后按钮会留在可见范围内。

两个入口共用同一个独立 Godot 窗口。保存时验证配置并原子替换文件，取消或 Esc 放弃未保存的编辑。“重新读取配置”会放弃编辑并应用磁盘文件。文件在外部被修改时，请先重新读取。若启动时配置损坏，先修复文件再重新读取。

| 生效时间 | 设置 |
|---|---|
| 保存后立即 | 暂停 AI 奖励，取消当前和历史战斗的待处理请求，保留已生成的牌和候选池。重新开启后从下一场战斗发起新请求 |
| 下一次请求 | 服务地址、模型、超时、温度等服务端参数。进行中的请求沿用原值。密钥需在文件或环境变量设置，修改服务地址会改变接收密钥的服务器 |
| 下一场战斗 | 请求预算和间隔、提示词限制、日志开关 |
| 下一局 | 机制模式和手动组、奖励牌数、生成时机、候选池容量、风格名称与提示词文本 |

标准单人局开始时会在 `data/runs` 的候选池存档中写入玩法快照，即使暂停生成也会保存。旧存档首次加载时使用当前玩法配置补齐快照。续局保留已有候选与冻结奖励。快照包含所选风格的自定义文本，请勿将凭据写入风格。

## 机制模式

例如在 `config.json` 顶层加入以下字段，开局选择铸造和充能球并允许自动扩展。

```json
"mechanics": { "mode": "custom_expand", "enabled": ["forge", "orbs"] }
```

- `auto`（默认）根据角色、原生牌与棱彩宝石判定，忽略手动列表。
- `custom_expand` 用手动组替代角色默认机制。初始牌组和后来加入的原生牌仍会扩展，棱彩宝石开放全部组。
- `custom_only` 仅采用手动列表，即使拥有棱彩宝石也不追加。空列表保留通用动作。

可选单组为 `poison`、`shiv`、`sly`、`stars`、`forge`、`generation`、`osty`、`soul`、`doom`、`orbs`、`status`、`melodies`、`emotions`、`stretch`、`archery`、`tarot`。自动扩展在每次生成时按当时的永久牌组重新判定，不追溯筛除池中已生成的候选牌。

## 生成与记录

| 字段 | 默认 | 含义 |
| --- | --- | --- |
| `enabled` | `true` | 是否生成和追加新牌；已有生成牌仍可正常使用 |
| `generated_cards_per_reward` | `1` | 每份战斗卡牌奖励追加 0–3 张牌，原版选项不减少 |
| `generation_timing` | `"prefetch"` | 战斗中提前请求，只展示已完成结果；可选 `"wait_on_reward"`，原版创建奖励列表前请求并最多等待配置的超时 |
| `max_requests_per_combat` | `2` | 每场最多请求次数，失败也占一次；没有自动网络重试 |
| `prefetch_minimum_interval_seconds` | `15` | 两次请求启动的最小间隔，从上一次请求启动时计时；同一场最多一个请求在途。若上次请求耗时已超过此值，完成后下一个战斗事件即可触发新请求，不会额外等待此秒数 |
| `prefetch_initial_card_plays` | `2` | 兼容旧配置的字段，现已忽略；本局第一场入场即调用，后续战斗等敌方首回合结束 |
| `candidate_pool_capacity` | `24` | 本局未展示候选池容量，超出淘汰最旧候选 |
| `active_style` | `"balanced"` | 使用 `styles` 中的哪个配置 |
| `styles.<name>.system_prompt` | 见示例 | 风格系统提示词；Mod 会追加固定的效果协议 |
| `styles.<name>.instructions` | 见示例 | 风格、叙事、构筑偏好提示；可新增任意命名风格 |
| `prompt_event_limit` | `60` | 内存中保留的近期战斗事件数量，用于生成观测；累计战斗摘要独立保留 |
| `prompt_history_limit` | `100` | 生成历史最多取最新 k 张，范围 0–1000；按生成顺序，不区分状态；0 不发送历史 |
| `max_prompt_characters` | `60000` | 提示词总字符上限；超限时从生成历史移除最早记录，保留最新记录；必要观测仍超限则报错 |
| `record_combat` | 已移除 | 仅兼容读取旧配置，值为 `true` 也不会写入战斗日志；新示例配置省略此字段 |
| `record_generation` | `true` | 在 `data/generation` 记录 LLM 调用和奖励审计 |
| `record_generation_prompts` | `true` | 在调用日志中保存提示词；关闭后仍记录调用次数、耗时、结果和失败原因，需开启 `record_generation` |
| `record_generation_reasoning` | `true` | 保存服务端 reasoning_content；需开启 record_generation |
| `provider.reasoning_effort` | `null` | 不传参数，使用服务默认；可设置思考强度或关闭思考，见下方说明 |

`prefetch_initial_card_plays` 仅用于读取旧配置，不控制当前调用时机。本局第一场战斗入场即预生成，后续战斗在敌方首回合结束后开始；后续战斗若在此之前胜利，则可使用最终摘要开始首次请求。候选池与奖励冻结规则见 [LLM_PROTOCOL.md](LLM_PROTOCOL.md#奖励与候选池)。

最后一幕的 Boss 战斗没有原生卡牌奖励，因此不会创建生成会话或请求 LLM，包括进阶 10 的两场 Boss。判断与游戏奖励逻辑一致，使用当前幕索引、幕列表和遭遇的 Boss 类型，不依赖层数；前两幕 Boss 与第三幕普通/精英战斗照常生成。

## Provider

`base_url` 填 OpenAI 兼容 API 根地址，例如本地服务的 `http://127.0.0.1:8000/v1`。客户端追加 `/chat/completions`。远端服务应使用 HTTPS。

| 字段 | 默认值 | 说明 |
| --- | --- | --- |
| `base_url` | `http://127.0.0.1:8000/v1` | API 根地址，不接受用户名、密码、查询串或片段 |
| `model` | `local-model` | 服务端提供的模型名称 |
| `api_key` | 空字符串 | 本地凭据；不要提交到 Git |
| `api_key_environment_variable` | `NEOWS_COMPANY_API_KEY` | 非空环境变量优先于 `api_key` |
| `timeout_seconds` | `120` | 单次请求超时，范围 1–120 秒 |
| `max_tokens` | `32768` | 输出预算，范围 128–32768；服务可能将推理 token 计入预算 |
| `token_limit_parameter` | `max_tokens` | 可改为 `max_completion_tokens` |
| `temperature` | `null` | 为 `null` 时不发送温度参数，使用服务默认；可设置 0–2 的数值 |
| `include_temperature` | `true` | 温度参数发送开关；设为 `false` 时，即使配置了温度数值也不发送，保留以兼容旧配置 |
| `json_mode` | `false` | 开启时发送 `response_format: {"type":"json_object"}` |
| `reasoning_effort` | `null` | 省略此请求字段，使用服务默认 |
| `max_response_bytes` | `131072` | 响应大小上限，范围 1024–1048576 字节 |

`reasoning_effort` 接受 `null`、`none`、`minimal`、`low`、`medium`、`high`、`xhigh`、`max`、`ultra`。非空值原样发送，客户端不转换别名，也不根据模型名称切换参数。配置校验通过不代表服务支持该值；请按所用服务的参数要求设置。

环境变量应在启动 Steam/游戏之前设置，已有进程不会自动继承新值。程序不会自动重试不兼容的参数。升级 Mod 保留已有配置，不会用新的默认值覆盖它。

## 数据与日志

所有路径相对于 Mod 安装目录：

| 路径 | 内容与清理方式 |
| --- | --- |
| `data/runs/*.json` | 本局候选池、历史与冻结奖励；需要恢复当前局奖励时必须保留 |
| `data/rewards/` | 旧版奖励缓存，仅作为当前局的兼容导入来源 |
| `data/combats/*.jsonl` | 旧版完整战斗日志，已停止写入；退出游戏后可删除，不参与生成或读档 |
| `data/generation/*.jsonl` | 请求、响应诊断与奖励审计；退出游戏后可删除 |

生成日志暂无自动清理，后台写入队列在异常退出时可能丢失末尾记录。可关闭 `record_generation_prompts` 和 `record_generation_reasoning`，保留 `record_generation` 以诊断调用结果。战斗事件和累计摘要仅保留在内存中，不再逐事件写入完整状态快照。

游戏信息与自定义提示词会发送至你配置的服务。API key 通过 Authorization 请求头发送，不作为提示词字段。日志不主动记录请求头、HTTP 错误体或任意异常消息；reasoning 中匹配到的已知密钥及服务地址会被替换。这不等于对任意模型文本的全面脱敏，分享日志前仍需检查内容。

## 没有出现生成牌

先检查 Mod 已启用、配置有效、服务可访问且模型名正确。默认模式只展示原版创建奖励候选牌时已经完成并通过校验的结果；慢请求可能到后续战斗才出现。奖励首次创建即冻结，空结果也会保存，读档不会重新生成。

在 `data/generation` 中查找 `generation_request`、`generation_ready`、`generation_failed`；失败条目包含 `stage`、`reason`、`elapsed_ms` 和可用的 `http_status`。连接异常另记录安全枚举 `http_request_error`（例如 NameResolutionError、ConnectionError、SecureConnectionError）；不记录异常消息、服务地址或任意 HTTP 错误正文。旧日志缺少此字段时，只有 HttpRequestException 与空 http_status 无法区分 DNS、连接和 TLS 失败。

| 原因 | 检查方向 |
| --- | --- |
| `completion_token_limit` | 响应被截断；检查输出预算和推理消耗 |
| `invalid_response_json_or_schema` | 输出 JSON 或字段不符合协议 |
| 校验阶段失败 | 检查效果结构、目标、数值范围与协议版本 |
| `provider_timeout` | 检查响应耗时与超时设置 |
| `reward_frozen_or_session_ended` | 会话已结束或取消；SL 仅取消当前层请求，历史层请求继续进入本局候选池；默认模式冻结奖励本身不会取消在途请求 |

`wait_on_reward` 会在原版创建奖励列表前等待请求，但不能绕过服务错误、校验失败或已经冻结的空奖励。
