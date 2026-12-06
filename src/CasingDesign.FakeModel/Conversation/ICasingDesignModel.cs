using CasingDesign.Core.Domain;
using CasingDesign.Core.Tools;

namespace CasingDesign.FakeModel.Conversation;

/// <summary>
/// 假模型服务。当前不接入任何真实 LLM，而是按固定脚本（状态机）推进：
/// 收到压力剖面后依次发出 design_bottom_up → design_top_down → reconcile_designs
/// → validate_program → estimate_cost 五个工具调用，每次只发一个，
/// 工具结果回填后推进到下一状态。将来替换真实模型时，只需实现同接口的新类，
/// 编排层（App）与工具注册表均无需改动。
/// </summary>
public interface ICasingDesignModel
{
    string ModelName { get; }

    /// <summary>把工程师一轮输入与历史消息交给模型，得到模型的下一条回复（可能携带工具调用）。</summary>
    ChatMessage Respond(
        IReadOnlyList<ChatMessage> history,
        PressureProfile? profile,
        DesignConstraints constraints,
        IReadOnlyDictionary<string, ToolResult> latestToolResults);
}
