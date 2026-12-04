# 井身结构设计助手 (WellStructureAssistant)

用 C# / .NET 11 实现的钻井井身结构设计助手。钻井工程师用口语汇报邻井各层段的孔隙压力与破裂压力,
模型把口述资料结构化成压力剖面并调用**设计工具**, 由确定性工程引擎给出套管层次与每层下深;
引擎同时跑**自下而上**与**自上而下**两条推演路线, 调和分歧, 在套管层数与成本之间给出权衡方案。

> 按题目要求, “模型那一环”当前用固定回复的假服务 `FakeModelService` 代替(不调用任何外部模型、无网络请求);
> 但 Agent 工具调用循环、工具分发、结果回灌、JSON 契约都是真实链路, 设计计算全部在本地引擎完成。

## 快速开始

```bash
# 一键自检: 构建 + 26 个测试 + demo + 样例文件
bash scripts/smoke.sh

# 跑内置“邻井A-1”场景: 工程师口述 -> 假模型 -> design_casing 工具 -> 中文设计报告
dotnet run --project src/WellDesign.Cli -- demo

# 输出设计结果 JSON
dotnet run --project src/WellDesign.Cli -- demo --json

# 用自己的压力剖面 JSON 出报告(契约见 samples/offset-well-a1.json)
dotnet run --project src/WellDesign.Cli -- design samples/offset-well-a1.json
dotnet run --project src/WellDesign.Cli -- design samples/offset-well-a1.json --json

# HTTP 服务(默认 http://127.0.0.1:5188)
dotnet run --project src/WellDesign.Api
curl -s http://127.0.0.1:5188/health
curl -s -X POST http://127.0.0.1:5188/api/design -H 'Content-Type: application/json' \
  --data-binary @samples/offset-well-a1.json
curl -s -X POST http://127.0.0.1:5188/api/assistant/demo
```

仅跑测试: `dotnet test WellStructureAssistant.sln`。
最近一次完整 demo 的实际输出存档在 [`docs/sample-demo-output.txt`](docs/sample-demo-output.txt)。

## 题目难点与实现对应

| 题面难点 | 实现位置 | 处理口径 |
|---|---|---|
| 泥浆密度要压住孔隙压力又不能压裂地层 | `Engineering/SectionEvaluator.cs` | 每段设计密度 `ρ = 段内最高孔隙当量密度 + 抽吸余量`; 要求 `ρ + 激动余量 ≤ 段内最弱破裂当量密度`, 输出窗口余量 |
| 起下钻抽吸/激动留余量 | `DesignOptions.SwabMarginEmw/SurgeMarginEmw`(默认 0.08/0.10 g/cm³) | 抽吸抬高泥浆密度下限, 激动压缩窗口上限, 两个余量分别进约束 |
| 裸眼段压差过大会粘卡 | `SectionEvaluator.EvaluateSection` + `ConstraintCode.DifferentialSticking` | 逐地质层段底端算 `ΔP = (ρ − PoreEmw)·g·D/1000`(MPa), 超过 `MaxDifferentialPressureMpa`(默认 12)即阻断并定位深度/层位 |
| 溢流关井承压决定上一层套管下多深 | `SectionEvaluator.EvaluateKickScenarios` + `KickContainment` 违约 | 段内每个层段底端都作为可能溢流点; 简化 U 型管 `P_shoe = P_pore(kick) − ρ_mud·g·(kick−shoe)/1000`; 鞋处破裂压力取界面两侧最弱梯度, 再扣 `KickSafetyMarginMpa`, 余量为负即要求加深/加层 |
| 自下而上与自上而下方案不一致 | `CasingDesignEngine.DesignBottomUp/DesignTopDown` | 底-up: 从总深向上取“能成段的最浅界面”(省套管长度); 顶-down: 从导管向下取“仍满足硬约束的最深界面”(保守)。`PlanReconciler.BuildDifferences` 逐层对齐分歧并给工程解释 |
| 权衡套管层数与成本 | `SearchPrograms` 穷举 + `PlanReconciler` + `Domain/CasingCatalog` | 候选鞋位=地质界面; 枚举导管/总深固定下的全部组合(≤20 中间界面), 同一评估口径排序; 成本 `Σ(单价·鞋深 + 固定费)`; 给出成本最优、满足目标余量的最省推荐、Pareto 式可行集表 |
| 模型环用固定回复假服务 | `Modeling/FakeModelService.cs`、`Modeling/DemoScenario.cs` | 剧本两轮: 第一轮固定回复携带 `design_casing` 工具调用(参数是口述资料抽出的 7 段剖面), 第二轮固定总结; `IModelService` 接口预留真实大模型替换点 |
| 模型调用设计工具 | `Tools/DesignTool.cs`、`Modeling/AgentOrchestrator.cs` | 带 JSON Schema 的工具描述、名称分发、参数校验、异常信封; Agent 循环把工具结果回灌模型; CLI/API/测试都走这条链路 |

## 解决方案结构

```
WellStructureAssistant.sln
├── src/WellDesign.Core/          # 无第三方依赖的领域+工程核心
│   ├── Domain/                   # PressureSegment/Profile, DesignOptions, CasingCatalog, 结果记录
│   ├── Engineering/              # PressureMath, SectionEvaluator, ProgramEvaluator,
│   │                             # CasingDesignEngine(两方向+穷举), PlanReconciler
│   ├── Tools/DesignTool.cs       # design_casing 工具(模型可调用的确定性入口)
│   ├── Modeling/                 # IModelService, FakeModelService, AgentOrchestrator, DemoScenario
│   ├── Reporting/ReportFormatter.cs  # 中文终端表格(显示宽度对齐)
│   └── Serialization/           # 统一 camelCase JSON 口径
├── src/WellDesign.Cli/           # well-design 命令行: demo / design <json> [--json]
├── src/WellDesign.Api/           # ASP.NET Core 最小 API: /health, /api/design, /api/assistant/demo
├── tests/WellDesign.Core.Tests/  # xUnit 26 项: 公式 oracle、剖面校验、演示井数字契约、
│                                 # 约束机制、Agent 全链路、工具契约与样例文件
├── samples/                      # offset-well-a1.json(工具参数契约)、engineer-brief.txt(口述原文)
├── scripts/smoke.sh             # 构建+测试+demo+样例 一键自检
└── docs/sample-demo-output.txt   # 实测 demo 输出存档
```

## 演示井的真实推演结果

内置“邻井A-1”是一口 5000m、7 个压力层段的井(0–250m 弱松散层破裂当量仅 1.42;
3400–4200m 异常高压气层孔压 1.74/破裂 2.02; 4200–5000m 目的层反而低压 1.38/破裂 1.72)。
默认口径: 抽吸 0.08、激动 0.10 g/cm³, 压差上限 12 MPa, 关井余量 0.5 MPa,
推荐目标余量窗口 0.05 g/cm³、关井 0.8 MPa; 成本目录为 6 档套管(508→139.7mm)。

| 方案 | 鞋深序列(m) | 层数 | 造价(万元) | 最小窗口余量 | 最小关井余量 | 结论 |
|---|---|---|---|---|---|---|
| 自下而上 | 250/900/3400/4200/5000 | 5 | 1534.5 | ≈0.000 | +0.94 | 硬约束通过、成本最优, 但 1800–2600 过渡带窗口卡零 |
| 自上而下 | 250/2600/3400/4200/5000 | 5 | 1806.5 | +0.100 | +1.69 | 余量厚, 但 339.7 表层套管多下 1700m, 贵 272.0 万(+17.7%) |
| 成本最优(穷举) | 同自下而上 | 5 | 1534.5 | ≈0.000 | +0.94 | 31 个候选组合中 6 套硬可行, 此为最低价 |
| **调和推荐** | **250/900/2600/3400/4200/5000** | **6** | **1640.1** | **+0.100** | **+0.94** | 取底-up 的 900m 浅层封隔 + 顶-down 的 2600m 过渡带屏障; 比最省多 105.6 万买余量, 比顶-down 省 166.4 万(多加一层小尺寸套管使深层串规格降级) |

约束机制的反例也被引擎实证: 凭直觉的 `[250/5000]` 两层方案在 250–5000m 单段用 1.82 密度,
窗口超压 0.32 g/cm³、目的层压差 21.58 MPa(近上限两倍); `[250/2600/5000]` 三层方案还在
2600m 鞋位对 4200m 高压气层的关井校核中得到 **−0.26 MPa** 余量(鞋处破裂 43.4 MPa vs 计算鞋压 43.1 MPa),
正是“上一层套管必须下深/加层”的量化依据; 插入 3400m 鞋位后链条恢复可行。

## 工程假设与边界

- 按直井、测深≈垂深处理; 压力剖面以“当量密度梯度 × 深度”表达(邻井资料口头汇报的常见形式),
  界面处鞋位破裂梯度取相邻层段最弱值(保守)。
- 关井校核是简化 U 型管压力传递口径, 用于套管鞋深度的方案级筛选; 完整井控设计还需气体运移、
  压井循环、套管抗内压/抗外挤强度与 LEAK-OFF 试验数据, 本工程未做套管机械强度校核。
- 候选鞋深取自层段界面(地质分层通常也是套管鞋首选位置); 如需在约束解析深度下鞋, 可把
  `SectionEvaluator` 求出的绑定深度加入候选集。
- 成本单价为演示用标定数据, 非真实报价; `DesignOptions.CasingSizes` 可替换为企业目录。
- 假模型剧本中的总结数字与内置演示剖面绑定; 接入真实模型后, 总结应由模型基于工具返回 JSON 生成。

## 接入真实模型

实现 `WellDesign.Core.Modeling.IModelService`(把 `ChatMessage`/`ToolDescriptor` 发给任一
function-calling 模型, 把模型的 tool_calls 映射为 `ToolCallRequest`), 用它替换
`DemoScenario.CreateFakeModel()` 注入 `AgentOrchestrator` 即可; `CasingDesignTool` 的 JSON Schema
已在 `ToolDescriptor.JsonSchema` 中给出。CLI/API/测试无需改动。
