using System.Text.Json.Serialization;
using CasingDesign.Core.Domain;

namespace CasingDesign.Core.Tools;

/// <summary>
/// 工具入参。所有设计工具共用一个 DTO，未使用的字段留空——
/// 模拟真实 LLM function-calling 的 JSON 参数对象。
/// 显式 JsonPropertyName 即对“模型”承诺的参数 schema 键名（snake_case）。
/// </summary>
public sealed record ToolArguments
{
    [JsonPropertyName("pressure_profile")]
    public PressureProfile? Profile { get; init; }

    [JsonPropertyName("constraints")]
    public DesignConstraints? Constraints { get; init; }

    [JsonPropertyName("bottom_up_result")]
    public CasingDesignResult? BottomUpResult { get; init; }

    [JsonPropertyName("top_down_result")]
    public CasingDesignResult? TopDownResult { get; init; }

    [JsonPropertyName("candidate")]
    public CasingDesignResult? Candidate { get; init; }
}

/// <summary>工具执行结果：状态标记 + 文本摘要（给模型读）+ 结构化载荷（给编排层用）。</summary>
public sealed record ToolResult(bool Ok, string Summary, object? Payload = null)
{
    public static ToolResult Success(string summary, object? payload = null) => new(true, summary, payload);
    public static ToolResult Failure(string summary, object? payload = null) => new(false, summary, payload);
}

/// <summary>设计工具抽象。名字与参数模式即对“模型”暴露的 function schema。</summary>
public interface IDesignTool
{
    string Name { get; }
    string Description { get; }
    ToolResult Execute(ToolArguments args);
}
