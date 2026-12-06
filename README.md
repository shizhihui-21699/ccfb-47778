# 井身结构设计助手（Casing Design Assistant）

面向油田钻井工程师的井身结构设计辅助工具。工程师用口语描述邻井资料中各层段的
孔隙压力、破裂压力（可选坍塌压力），由“模型”决定调用哪些设计工具，
工具链给出**套管层次、每层下深与对应泥浆密度**，并对自下而上、自上而下两套
方案做权衡协调与整体复验。

> 当前“模型”环节由**固定回复的假服务**（脚本化状态机）代替，不依赖任何外部 LLM。
> 假模型与真实模型实现同一接口、走同一条 JSON 工具调用边界，将来替换时
> 只需新增一个 `ICasingDesignModel` 实现，工程内核与编排层不变。

## 工程难点与建模方式

| 工程难点 | 约束（当量密度 g/cm³） | 代码位置 |
| --- | --- | --- |
| 泥浆压住孔隙压力，且给起钻抽吸留余量 | ρ_m ≥ ρ_p + 抽吸余量(0.05) | `WellboreValidator.CheckInterval` |
| 不能压裂地层，且给下钻激动留余量 | ρ_m + 激动余量(0.05) ≤ ρ_f | 同上 |
| 裸眼段压差过大会粘卡钻具 | 0.00981·(ρ_m−ρ_p)·D ≤ 15 MPa | 同上 |
| 井壁坍塌（有资料时） | ρ_m ≥ ρ_坍塌 + 坍塌余量(0.02) | 同上 |
| 溢流关井鞋部承压，决定上一层套管下多深 | ρ_m + (ρ_m−ρ_p)·D_井/D_鞋 ≤ ρ_f(鞋) | `WellboreValidator.CheckKickAtShoe` |

要点：

- **导管不承担关井承压**，只封浅部松软层、建立循环；第一个承压鞋是表层套管鞋。
  设计器与复验器都从表层套管鞋起做关井承压校核。
- 泥浆密度取可行窗口**下界**（孔隙压力+抽吸余量），密度最低则压差最小，
  对防粘卡与鞋部承压都最有利。
- 两条设计路线共用同一个 `WellboreValidator`，方案差异只来自搜索方向，
  不来自约束口径不一致。

## 两条设计路线

- **自下而上**（`BottomUpDesigner`）：从目标井深 TD 起，把套管鞋尽量上提，
  鞋越浅单层裸眼越长、套管层数越少；逐层固化直到表层封固深度。
- **自上而下**（`TopDownDesigner`）：从导管鞋向深推进，在任一约束突破前
  下入下一层套管；关井承压不通过时把候选井深调浅重试。
- **权衡协调**（`Reconciler`）：两路线鞋深不一致时按教材保守原则取较深者，
  重算各段泥浆窗口，再整体复验，并给出层数-成本权衡说明。

## 解决方案结构

```
src/
  CasingDesign.Core/        工程内核（无外部依赖的类库）
    Domain/                 压力剖面、约束参数、套管程序、尺寸序列
    Engineering/            约束校核器、两条设计路线、协调器、成本估算
    Tools/                  工具抽象、5 个设计工具、工具注册表
  CasingDesign.FakeModel/   假模型（可整体替换）
    Intake/                 中文口述资料解析器（正则 NLU 占位）
    Conversation/           对话消息、脚本化假模型、会话编排器
  CasingDesign.App/         控制台交互入口与中文报告渲染
tests/
  CasingDesign.Core.Tests/  42 个 xUnit 测试（约束、两路线、协调、工具链、解析）
samples/
  邻井口述资料-示例.txt
```

工具注册表中的 5 个工具（即对模型暴露的 function schema）：

1. `design_bottom_up` — 自下而上设计
2. `design_top_down` — 自上而下设计
3. `reconcile_designs` — 两路线权衡协调
4. `validate_program` — 完整方案整体复验
5. `estimate_cost` — 相对成本估算

## 运行

需要 .NET 11 SDK。

```bash
# 还原 + 构建
dotnet build CasingDesign.slnx

# 跑全部测试
dotnet test

# 用示例口述资料生成设计报告
dotnet run --project src/CasingDesign.App -- samples/邻井口述资料-示例.txt

# 交互模式（逐行录入，空行结束）
dotnet run --project src/CasingDesign.App
```

口述资料每行一个控制点，例如：

```
2500米，孔隙压力1.55，破裂压力1.95，坍塌压力1.40
3000m 孔隙1.75g/cm3 破裂2.00
```

解析失败的行会原样带回失败原因（缺字段、破裂低于孔隙疑似口误等），
有效行仍保留，便于回问工程师确认。

## 将来接入真实 LLM 的替换点

1. 新增 `RealCasingDesignModel : ICasingDesignModel`，把 `Respond` 实现为
   真实对话 API 调用；工具名与 JSON 参数 schema 直接取自 `ToolRegistry`。
2. `DesignSessionOrchestrator` 的“模型→工具→回填”循环、`ToolRegistry`、
   全部工程内核代码均无需改动。
3. 中文口述解析可换成模型的信息抽取能力，`SpokenPressureParser` 即可删除。
