using System.Text.Json;
using WellDesign.Core.Domain;
using WellDesign.Core.Engineering;

namespace WellDesign.Core.Tools;

/// <summary>模型调用设计工具时传入的参数: 结构化压力剖面 + 可选设计口径 + 可选单策略。</summary>
public sealed class DesignToolArguments
{
    public PressureProfile? Profile { get; init; }
    public DesignOptions? Options { get; init; }

    /// <summary>compare(默认, 双方向+调和) | bottom-up | top-down | optimal | recommended。</summary>
    public string? Strategy { get; init; }
}

/// <summary>工具描述(供模型侧做 function calling 的 schema 说明)。</summary>
public sealed record ToolDescriptor(string Name, string Description, string JsonSchema);

/// <summary>工具调用入参/出参的最小抽象, Agent 循环只依赖这个接口。</summary>
public interface ITool
{
    ToolDescriptor Descriptor { get; }
    Task<string> InvokeAsync(string argumentsJson, CancellationToken cancellationToken = default);
}

/// <summary>
/// 井身结构设计工具 —— 模型环之外的确定性工程核心。
/// 模型只负责把工程师的口头描述抽成结构化剖面(假服务里这段是固定剧本),
/// 套管层次与每层下深全部由本工具的工程引擎计算, 模型不编造深度。
/// </summary>
public sealed class CasingDesignTool : ITool
{
    public const string ToolName = "design_casing";

    public ToolDescriptor Descriptor { get; } = new(
        Name: ToolName,
        Description: "根据邻井各层段的孔隙压力与破裂压力当量密度剖面, 完成井身结构设计: " +
                     "校核泥浆密度窗口(压住孔隙压力且不压裂地层, 含起钻抽吸/下钻激动余量)、" +
                     "裸眼压差粘卡、溢流关井套管鞋承压, 给出自下而上与自上而下两套套管层次及每层下深, " +
                     "并在套管层数与成本之间给出成本最优与余量推荐方案。",
        JsonSchema: """
        {
          "type": "object",
          "properties": {
            "profile": {
              "type": "object",
              "description": "邻井压力剖面, 层段按深度首尾相接",
              "properties": {
                "wellName": { "type": "string" },
                "totalDepthM": { "type": "number" },
                "segments": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "name": { "type": "string", "description": "层位名称" },
                      "topDepthM": { "type": "number" },
                      "bottomDepthM": { "type": "number" },
                      "porePressureEmw": { "type": "number", "description": "孔隙压力当量密度 g/cm3" },
                      "fracturePressureEmw": { "type": "number", "description": "破裂压力当量密度 g/cm3" }
                    },
                    "required": ["name", "topDepthM", "bottomDepthM", "porePressureEmw", "fracturePressureEmw"]
                  }
                }
              },
              "required": ["wellName", "totalDepthM", "segments"]
            },
            "options": { "type": "object", "description": "可选设计余量与成本口径, 缺省用行业经验默认值" },
            "strategy": { "type": "string", "enum": ["compare", "bottom-up", "top-down", "optimal", "recommended"] }
          },
          "required": ["profile"]
        }
        """);

    public Task<string> InvokeAsync(string argumentsJson, CancellationToken cancellationToken = default)
    {
        DesignToolArguments? args;
        try
        {
            args = Serialization.WellDesignJson.Deserialize<DesignToolArguments>(argumentsJson);
        }
        catch (JsonException ex)
        {
            return Task.FromResult(Serialization.WellDesignJson.Serialize(new { error = $"工具参数 JSON 解析失败: {ex.Message}" }));
        }

        if (args?.Profile is null)
        {
            return Task.FromResult(Serialization.WellDesignJson.Serialize(new { error = "缺少 profile 参数(压力剖面)" }));
        }

        try
        {
            // 经过工厂校验, 把口头/JSON 数据的问题挡在工程计算之前。
            var profile = PressureProfile.Create(
                args.Profile.WellName, args.Profile.Segments, args.Profile.TotalDepthM);
            var engine = new CasingDesignEngine(args.Options ?? DesignOptions.Default);
            var result = engine.DesignComparison(profile);

            // 单策略模式: 工具返回里只突出指定方案(完整比较仍在结果对象中)。
            if (!string.IsNullOrWhiteSpace(args.Strategy) && args.Strategy != "compare")
            {
                var program = args.Strategy.Trim().ToLowerInvariant() switch
                {
                    "bottom-up" => result.BottomUp,
                    "top-down" => result.TopDown,
                    "optimal" or "cost-optimal" => result.CostOptimal,
                    "recommended" => result.Recommended,
                    _ => result.Recommended,
                };
                return Task.FromResult(Serialization.WellDesignJson.Serialize(new
                {
                    tool = ToolName,
                    strategy = args.Strategy,
                    program,
                    comparison = result,
                }));
            }

            return Task.FromResult(Serialization.WellDesignJson.Serialize(new { tool = ToolName, result }));
        }
        catch (Exception ex)
        {
            return Task.FromResult(Serialization.WellDesignJson.Serialize(new { error = $"设计计算失败: {ex.Message}" }));
        }
    }
}

/// <summary>按名称分发工具调用的简单注册表。</summary>
public sealed class ToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new(StringComparer.OrdinalIgnoreCase);

    public ToolRegistry Register(ITool tool)
    {
        _tools[tool.Descriptor.Name] = tool;
        return this;
    }

    public IReadOnlyList<ToolDescriptor> Descriptors => _tools.Values.Select(t => t.Descriptor).ToList();

    public bool TryGet(string name, out ITool? tool) => _tools.TryGetValue(name, out tool);
}
