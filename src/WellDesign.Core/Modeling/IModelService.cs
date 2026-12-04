using WellDesign.Core.Tools;

namespace WellDesign.Core.Modeling;

/// <summary>一轮对话消息。Assistant 消息可携带工具调用请求, Tool 消息携带工具结果。</summary>
public sealed record ChatMessage(
    string Role,
    string Content,
    IReadOnlyList<ToolCallRequest>? ToolCalls = null,
    string? ToolCallId = null);

/// <summary>模型发起的一次工具调用。ArgumentsJson 是模型生成的工具参数(JSON)。</summary>
public sealed record ToolCallRequest(string Id, string Name, string ArgumentsJson);

/// <summary>模型的一轮回复: 文本说明和/或工具调用。</summary>
public sealed record ModelReply(string? Text, IReadOnlyList<ToolCallRequest>? ToolCalls = null);

/// <summary>
/// 模型服务抽象。真实接入时实现为调用大模型( function calling )的 HTTP 客户端;
/// 当前阶段模型环用 <see cref="FakeModelService"/> 的固定回复代替,
/// 但 Agent 循环、工具分发、结果回灌都是真实链路。
/// </summary>
public interface IModelService
{
    string Name { get; }

    Task<ModelReply> CompleteAsync(
        IReadOnlyList<ChatMessage> messages,
        IReadOnlyList<ToolDescriptor> tools,
        CancellationToken cancellationToken = default);
}
