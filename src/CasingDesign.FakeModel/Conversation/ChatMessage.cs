using System.Text.Json.Serialization;

namespace CasingDesign.FakeModel.Conversation;

/// <summary>
/// 模型消息的角色，与真实 LLM 对话 API 的 role 对齐：
/// user=工程师输入，assistant=模型回复，tool=工具执行结果回填。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ChatRole
{
    User,
    Assistant,
    Tool
}

/// <summary>模型发起的一次工具调用（名称+JSON 字符串参数），与 function-calling 协议对齐。</summary>
public sealed record ModelToolCall(string ToolName, string ArgumentsJson);

/// <summary>
/// 一条对话消息。假模型返回 Assistant 消息时通过 <see cref="ToolCalls"/> 声明要调用的工具；
/// 编排层执行工具后以 Tool 角色把结果回填，再请模型“继续”。
/// </summary>
public sealed record ChatMessage
{
    public required ChatRole Role { get; init; }
    public required string Content { get; init; }
    public IReadOnlyList<ModelToolCall> ToolCalls { get; init; } = Array.Empty<ModelToolCall>();

    public static ChatMessage User(string content) => new() { Role = ChatRole.User, Content = content };
    public static ChatMessage Assistant(string content, IReadOnlyList<ModelToolCall>? calls = null) =>
        new() { Role = ChatRole.Assistant, Content = content, ToolCalls = calls ?? Array.Empty<ModelToolCall>() };
    public static ChatMessage Tool(string content) => new() { Role = ChatRole.Tool, Content = content };
}
