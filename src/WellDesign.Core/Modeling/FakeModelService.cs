using WellDesign.Core.Tools;

namespace WellDesign.Core.Modeling;

/// <summary>
/// 固定回复的假模型服务: 按预先写好的剧本逐轮返回 <see cref="ModelReply"/>,
/// 不调用任何外部模型、不产生网络请求。剧本里的工具调用参数模拟“模型把工程师口头描述
/// 抽成结构化压力剖面”这一步; 工具执行结果由真实设计引擎计算后回灌, 但假服务的下一轮
/// 回复仍是固定文本(当前阶段的既定替代方案)。
/// </summary>
public sealed class FakeModelService : IModelService
{
    private readonly IReadOnlyList<ModelReply> _script;
    private int _turn;

    public FakeModelService(IReadOnlyList<ModelReply> script, string name = "fake-fixed-reply-model")
    {
        _script = script ?? throw new ArgumentNullException(nameof(script));
        if (_script.Count == 0)
        {
            throw new ArgumentException("假模型剧本至少要有一轮回复", nameof(script));
        }

        Name = name;
    }

    public string Name { get; }

    public int TurnCount => _turn;

    public Task<ModelReply> CompleteAsync(
        IReadOnlyList<ChatMessage> messages,
        IReadOnlyList<ToolDescriptor> tools,
        CancellationToken cancellationToken = default)
    {
        // 忽略上下文与工具清单(固定回复), 按剧本顺序回放; 超出剧本后重复最后一轮。
        var reply = _script[Math.Min(_turn, _script.Count - 1)];
        _turn++;
        return Task.FromResult(reply);
    }
}
