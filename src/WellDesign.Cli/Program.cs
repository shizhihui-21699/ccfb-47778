using System.Text;
using WellDesign.Core.Domain;
using WellDesign.Core.Engineering;
using WellDesign.Core.Modeling;
using WellDesign.Core.Reporting;
using WellDesign.Core.Serialization;
using WellDesign.Core.Tools;

Console.OutputEncoding = Encoding.UTF8;

if (args.Length == 0)
{
    PrintUsage();
    return 0;
}

var command = args[0].ToLowerInvariant();
try
{
    return command switch
    {
        "demo" => await RunDemoAsync(args.Skip(1).ToArray()),
        "design" => RunDesign(args.Skip(1).ToArray()),
        "help" or "--help" or "-h" => PrintUsage(),
        "version" or "--version" or "-v" => PrintVersion(),
        _ => UnknownCommand(command),
    };
}
catch (Exception ex)
{
    Console.Error.WriteLine($"运行失败: {ex.Message}");
    return 1;
}

static int PrintUsage()
{
    Console.WriteLine("""
        井身结构设计助手 (WellStructureAssistant) — C# / .NET 11

        用法:
          well-design demo                 跑内置“邻井A-1”场景: 工程师口述 -> 固定回复假模型 -> design_casing 工具 -> 中文设计报告
          well-design demo --json          同上, 但输出设计结果 JSON(供集成/校验)
          well-design design <args.json>   从 JSON 读取压力剖面与参数, 直接运行设计工具
              args.json 形如:
              {
                "profile": { "wellName": "X井", "totalDepthM": 5000,
                  "segments": [ {"name":"层位","topDepthM":0,"bottomDepthM":250,
                    "porePressureEmw":1.02,"fracturePressureEmw":1.42} ] },
                "options": { "swabMarginEmw": 0.08, "surgeMarginEmw": 0.10,
                  "maxDifferentialPressureMpa": 12.0, "kickSafetyMarginMpa": 0.5 },
                "strategy": "compare"
              }
              strategy: compare(默认) | bottom-up | top-down | optimal | recommended
          well-design design <args.json> --json   输出 JSON 而非中文报告
          well-design version              打印版本

        说明: 模型环当前由 FakeModelService 固定回复替代; 套管层次/下深/成本全部由
        WellDesign.Core.Engineering.CasingDesignEngine 确定性计算。
        """);
    return 0;
}

static int PrintVersion()
{
    Console.WriteLine("WellStructureAssistant 1.0.0 (net11.0; 模型环=FakeModelService 固定回复)");
    return 0;
}

static int UnknownCommand(string command)
{
    Console.Error.WriteLine($"未知命令: {command}");
    PrintUsage();
    return 1;
}

static async Task<int> RunDemoAsync(string[] rest)
{
    var asJson = rest.Contains("--json", StringComparer.OrdinalIgnoreCase);

    var orchestrator = DemoScenario.CreateOrchestrator();
    var run = await orchestrator.RunAsync(DemoScenario.EngineerBrief);

    if (asJson)
    {
        var jsonResult = run.Design ?? new CasingDesignEngine().DesignComparison(DemoScenario.CanonicalProfile);
        Console.WriteLine(WellDesignJson.Serialize(jsonResult));
        return 0;
    }

    Console.WriteLine("工程师(口头描述):");
    Console.WriteLine("  " + DemoScenario.EngineerBrief);
    Console.WriteLine();

    Console.Write(ReportFormatter.RenderTranscript(run));
    Console.WriteLine();

    var result = run.Design ?? new CasingDesignEngine().DesignComparison(DemoScenario.CanonicalProfile);
    Console.Write(ReportFormatter.RenderComparison(result));

    // 用真实评估器校核两个“直觉少套管”方案, 把约束机制的失败实证打出来。
    var evaluator = new ProgramEvaluator(DesignOptions.Default);
    var naiveOneLayer = evaluator.Evaluate(new[] { 250.0, 5000.0 }, "reference-few-strings", DemoScenario.CanonicalProfile);
    var naiveKick = evaluator.Evaluate(new[] { 250.0, 2600.0, 5000.0 }, "reference-kick-risk", DemoScenario.CanonicalProfile);
    Console.WriteLine();
    Console.Write(ReportFormatter.RenderReferenceChecks(new[] { naiveOneLayer, naiveKick }));

    Console.WriteLine("提示: 单元测试覆盖公式口径、双方向鞋位、成本最优/推荐与 Agent 全链路, 运行 `dotnet test` 验证。");
    return 0;
}

static int RunDesign(string[] rest)
{
    if (rest.Length == 0 || rest[0].StartsWith('-'))
    {
        Console.Error.WriteLine("design 命令需要一个 args.json 路径");
        return 1;
    }

    var path = rest[0];
    var asJson = rest.Contains("--json", StringComparer.OrdinalIgnoreCase);
    var text = File.ReadAllText(path);
    var args = WellDesignJson.Deserialize<DesignToolArguments>(text)
               ?? throw new InvalidDataException($"无法解析参数文件: {path}");
    if (args.Profile is null)
    {
        throw new InvalidDataException("参数文件缺少 profile");
    }

    var profile = PressureProfile.Create(args.Profile.WellName, args.Profile.Segments, args.Profile.TotalDepthM);
    var engine = new CasingDesignEngine(args.Options ?? DesignOptions.Default);
    var comparison = engine.DesignComparison(profile);

    if (asJson)
    {
        object payload = comparison;
        if (!string.IsNullOrWhiteSpace(args.Strategy) && args.Strategy != "compare")
        {
            payload = args.Strategy.Trim().ToLowerInvariant() switch
            {
                "bottom-up" => comparison.BottomUp,
                "top-down" => comparison.TopDown,
                "optimal" or "cost-optimal" => comparison.CostOptimal,
                "recommended" => comparison.Recommended,
                _ => comparison.Recommended,
            };
        }
        Console.WriteLine(WellDesignJson.Serialize(payload));
        return 0;
    }

    if (string.IsNullOrWhiteSpace(args.Strategy) || args.Strategy == "compare")
    {
        Console.Write(ReportFormatter.RenderComparison(comparison));
    }
    else
    {
        var program = args.Strategy.Trim().ToLowerInvariant() switch
        {
            "bottom-up" => comparison.BottomUp,
            "top-down" => comparison.TopDown,
            "optimal" or "cost-optimal" => comparison.CostOptimal,
            "recommended" => comparison.Recommended,
            _ => throw new ArgumentException($"未知 strategy: {args.Strategy}"),
        };
        Console.Write(ReportFormatter.RenderProgram(program));
    }

    return 0;
}
