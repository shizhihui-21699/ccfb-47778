namespace CasingDesign.Core.Tools;

/// <summary>
/// 工具注册表：对“模型”暴露的全部 function。假模型与未来的真实 LLM
/// 都只通过名称+JSON 参数调用这里注册的工具，模型侧不直接引用工程类。
/// </summary>
public sealed class ToolRegistry
{
    private readonly Dictionary<string, IDesignTool> _tools = new(StringComparer.OrdinalIgnoreCase);

    public ToolRegistry(IEnumerable<IDesignTool>? tools = null)
    {
        foreach (var t in tools ?? Defaults())
            _tools[t.Name] = t;
    }

    public static IEnumerable<IDesignTool> Defaults() =>
    [
        new BottomUpDesignTool(),
        new TopDownDesignTool(),
        new ReconcileTool(),
        new ValidateProgramTool(),
        new EstimateCostTool()
    ];

    public IReadOnlyCollection<IDesignTool> All => _tools.Values;

    public IDesignTool Resolve(string name) =>
        _tools.TryGetValue(name, out var tool)
            ? tool
            : throw new KeyNotFoundException($"未注册的设计工具：{name}");

    public ToolResult Invoke(string name, ToolArguments args) => Resolve(name).Execute(args);

    public bool Exists(string name) => _tools.ContainsKey(name);
}
