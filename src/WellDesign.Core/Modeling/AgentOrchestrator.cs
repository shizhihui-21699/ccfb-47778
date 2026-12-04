using System.Text.Json;
using WellDesign.Core.Domain;
using WellDesign.Core.Serialization;
using WellDesign.Core.Tools;

namespace WellDesign.Core.Modeling;

/// <summary>轨迹中的一个事件(模型回复 / 工具调用 / 工具结果), 供 CLI 与测试核对真实链路。</summary>
public sealed record TranscriptEvent(
    string Kind,
    string Role,
    string? Text,
    ToolCallRequest? ToolCall,
    string? ToolResultJson);

/// <summary>Agent 一轮会话的结果: 最终文本、完整消息、事件轨迹, 以及从设计工具结果中解析出的报告。</summary>
public sealed record AgentRunResult(
    string FinalText,
    IReadOnlyList<ChatMessage> Messages,
    IReadOnlyList<TranscriptEvent> Events,
    CasingDesignResult? Design);

/// <summary>
/// 最小 Agent 工具调用循环: 用户发言 -> 模型回复(可含工具调用) -> 分发真实工具 ->
/// 工具结果作为 tool 消息回灌 -> 模型再回复, 直到模型不再请求工具。
/// 模型实现可以是假服务或未来的真实大模型, 循环本身不关心。
/// </summary>
public sealed class AgentOrchestrator
{
    private const int MaxToolRounds = 8;

    private readonly IModelService _model;
    private readonly ToolRegistry _tools;

    public AgentOrchestrator(IModelService model, ToolRegistry tools)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
    }

    public async Task<AgentRunResult> RunAsync(string userUtterance, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userUtterance))
        {
            throw new ArgumentException("用户发言不能为空", nameof(userUtterance));
        }

        var messages = new List<ChatMessage> { new("user", userUtterance) };
        var events = new List<TranscriptEvent>();
        CasingDesignResult? design = null;
        var descriptors = _tools.Descriptors;

        for (var round = 0; round < MaxToolRounds; round++)
        {
            var reply = await _model.CompleteAsync(messages, descriptors, cancellationToken);
            events.Add(new TranscriptEvent("model-reply", "assistant", reply.Text, null, null));
            messages.Add(new ChatMessage("assistant", reply.Text ?? string.Empty, reply.ToolCalls));

            if (reply.ToolCalls is null || reply.ToolCalls.Count == 0)
            {
                return new AgentRunResult(reply.Text ?? string.Empty, messages, events, design);
            }

            foreach (var call in reply.ToolCalls)
            {
                events.Add(new TranscriptEvent("tool-call", "assistant", null, call, null));

                string resultJson;
                if (!_tools.TryGet(call.Name, out var tool) || tool is null)
                {
                    resultJson = WellDesignJson.Serialize(new { error = $"模型请求了未注册的工具: {call.Name}" });
                }
                else
                {
                    resultJson = await tool.InvokeAsync(call.ArgumentsJson, cancellationToken);
                }

                events.Add(new TranscriptEvent("tool-result", "tool", null, call, resultJson));
                messages.Add(new ChatMessage("tool", resultJson, ToolCallId: call.Id));

                if (string.Equals(call.Name, CasingDesignTool.ToolName, StringComparison.OrdinalIgnoreCase))
                {
                    design = TryParseDesignResult(resultJson);
                }
            }
        }

        throw new InvalidOperationException($"Agent 在 {MaxToolRounds} 轮工具调用后仍未给出最终回复");
    }

    /// <summary>设计工具 compare 分支返回 {"tool":..., "result":{...}}; 单策略分支返回 {"program":...,"comparison":...}。</summary>
    private static CasingDesignResult? TryParseDesignResult(string resultJson)
    {
        try
        {
            var envelope = WellDesignJson.Deserialize<DesignToolEnvelope>(resultJson);
            if (envelope?.Result is not null)
            {
                return envelope.Result;
            }

            return envelope?.Comparison;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed class DesignToolEnvelope
    {
        public CasingDesignResult? Result { get; init; }
        public CasingDesignResult? Comparison { get; init; }
    }
}
