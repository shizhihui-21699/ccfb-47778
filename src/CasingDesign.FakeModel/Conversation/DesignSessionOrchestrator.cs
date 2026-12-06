using System.Text.Json;
using CasingDesign.Core.Domain;
using CasingDesign.Core.Engineering;
using CasingDesign.Core.Tools;
using CasingDesign.FakeModel.Intake;

namespace CasingDesign.FakeModel.Conversation;

/// <summary>一轮设计会话的完整产出。</summary>
public sealed record DesignSessionResult
{
    public required bool Ok { get; init; }
    public required PressureProfile Profile { get; init; }
    public required IReadOnlyList<ChatMessage> Transcript { get; init; }
    public required IReadOnlyDictionary<string, ToolResult> ToolResults { get; init; }
    public ReconciliationReport? Reconciliation { get; init; }
    public string? Error { get; init; }
}

/// <summary>
/// 设计会话编排器：口述资料 → 压力剖面 → 驱动假模型与工具注册表之间的
/// “模型决策→工具调用→结果回填”循环，直到模型不再请求工具。
/// 这是未来接入真实 LLM 时唯一需要适配协议的位置。
/// </summary>
public sealed class DesignSessionOrchestrator
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly ICasingDesignModel _model;
    private readonly ToolRegistry _registry;
    private readonly SpokenPressureParser _parser = new();

    public DesignSessionOrchestrator(ICasingDesignModel model, ToolRegistry registry)
    {
        _model = model;
        _registry = registry;
    }

    /// <summary>从口述文本直接跑完整设计会话。</summary>
    public DesignSessionResult RunFromSpokenInput(string spokenText, DesignConstraints? constraints = null)
    {
        var parsed = _parser.Parse(spokenText);
        if (!parsed.Ok && parsed.Records.Count < 2)
        {
            return new DesignSessionResult
            {
                Ok = false,
                Profile = null!,
                Transcript = Array.Empty<ChatMessage>(),
                ToolResults = new Dictionary<string, ToolResult>(),
                Error = $"口述资料解析失败：{parsed.Summary}；" +
                        string.Join("；", parsed.Failures.Select(f => $"“{f.RawText}”{f.Reason}"))
            };
        }

        var profile = new PressureProfile(parsed.Records.Select(r =>
            new PressurePoint(r.DepthM, r.PoreDensity, r.FractureDensity, r.CollapseDensity)));

        var profileErrors = profile.Validate();
        if (profileErrors.Count > 0)
        {
            return new DesignSessionResult
            {
                Ok = false,
                Profile = profile,
                Transcript = Array.Empty<ChatMessage>(),
                ToolResults = new Dictionary<string, ToolResult>(),
                Error = "压力剖面自检未通过：" + string.Join("；", profileErrors)
            };
        }

        return Run(profile, constraints ?? new DesignConstraints(), parsed.Summary);
    }

    /// <summary>从已构造的压力剖面跑设计会话。</summary>
    public DesignSessionResult Run(
        PressureProfile profile, DesignConstraints constraints, string? openingNote = null)
    {
        var history = new List<ChatMessage>
        {
            ChatMessage.User(openingNote ?? $"邻井压力剖面已就绪，控制点 {profile.Points.Count} 个，目标井深 {profile.TotalDepth:F0} m。")
        };
        var toolResults = new Dictionary<string, ToolResult>(StringComparer.OrdinalIgnoreCase);

        // 安全上限：固定脚本只有 5 次工具调用，防止实现缺陷造成死循环
        for (var turn = 0; turn < 12; turn++)
        {
            var response = _model.Respond(history, profile, constraints, toolResults);
            history.Add(response);

            if (response.ToolCalls.Count == 0)
            {
                return new DesignSessionResult
                {
                    Ok = toolResults.GetValueOrDefault("validate_program")?.Ok ?? false,
                    Profile = profile,
                    Transcript = history,
                    ToolResults = toolResults,
                    Reconciliation = toolResults.GetValueOrDefault("reconcile_designs")?.Payload as ReconciliationReport
                };
            }

            foreach (var call in response.ToolCalls)
            {
                ToolResult result;
                try
                {
                    var args = JsonSerializer.Deserialize<ToolArguments>(call.ArgumentsJson, JsonOpts)
                               ?? new ToolArguments();
                    result = _registry.Invoke(call.ToolName, args);
                }
                catch (Exception ex)
                {
                    result = ToolResult.Failure($"工具 {call.ToolName} 执行异常：{ex.Message}");
                }

                toolResults[call.ToolName] = result;
                history.Add(ChatMessage.Tool($"{call.ToolName} → {(result.Ok ? "OK" : "FAIL")}：{result.Summary}"));
            }
        }

        return new DesignSessionResult
        {
            Ok = false,
            Profile = profile,
            Transcript = history,
            ToolResults = toolResults,
            Error = "超过最大对话轮次，假模型脚本未正常收敛"
        };
    }
}
