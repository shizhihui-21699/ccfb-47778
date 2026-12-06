using CasingDesign.App.Reporting;
using CasingDesign.Core.Domain;
using CasingDesign.Core.Engineering;
using CasingDesign.Core.Tools;
using CasingDesign.FakeModel.Conversation;

// ─────────────────────────────────────────────────────────────
// 井身结构设计助手（模型环节由固定回复的假服务代替）
// 用法：
//   dotnet run                      交互模式，逐行录入口述资料
//   dotnet run -- <资料文件路径>     从文本文件读入口述资料
// ─────────────────────────────────────────────────────────────

var constraints = new DesignConstraints();
var orchestrator = new DesignSessionOrchestrator(
    new ScriptedCasingDesignModel(), new ToolRegistry());

string spoken;
if (args.Length > 0)
{
    if (!File.Exists(args[0]))
    {
        Console.Error.WriteLine($"找不到资料文件：{args[0]}");
        return 1;
    }
    spoken = await File.ReadAllTextAsync(args[0]);
    Console.WriteLine($"已载入口述资料文件：{args[0]}");
}
else
{
    spoken = ReadInteractiveInput();
    if (string.IsNullOrWhiteSpace(spoken))
    {
        Console.WriteLine("未录入任何资料，退出。");
        return 0;
    }
}

Console.WriteLine();
Console.WriteLine("正在调用设计工具链（假模型脚本：自下而上 → 自上而下 → 权衡 → 复验 → 成本）…");
var session = orchestrator.RunFromSpokenInput(spoken, constraints);

if (!session.Ok)
{
    Console.Error.WriteLine($"设计会话失败：{session.Error}");
    return 2;
}

// 打印模型与工具的对话过程（让“模型调用工具”可见）
Console.WriteLine();
foreach (var msg in session.Transcript)
{
    var tag = msg.Role switch
    {
        ChatRole.User => "工程师",
        ChatRole.Assistant => "假模型",
        ChatRole.Tool => "工具回填",
        _ => msg.Role.ToString()
    };
    Console.WriteLine($"[{tag}] {msg.Content}");
    foreach (var call in msg.ToolCalls)
        Console.WriteLine($"    ↳ 调用工具 {call.ToolName}，参数 {Truncate(call.ArgumentsJson, 100)}");
}

var bu = (CasingDesignResult)session.ToolResults["design_bottom_up"].Payload!;
var td = (CasingDesignResult)session.ToolResults["design_top_down"].Payload!;
var view = new DesignSessionResultView(
    bu, td, session.Reconciliation,
    new CostEstimator().Estimate(bu),
    new CostEstimator().Estimate(td));

Console.WriteLine();
Console.WriteLine(DesignReportRenderer.Render(session.Profile, constraints, view));
return 0;

static string ReadInteractiveInput()
{
    Console.WriteLine("请逐行口述邻井资料，每行格式：深度(米)，孔隙压力x.xx，破裂压力x.xx[，坍塌压力x.xx]");
    Console.WriteLine("密度单位默认 g/cm³。录入空行结束。");
    var lines = new List<string>();
    while (true)
    {
        Console.Write($"{lines.Count + 1}> ");
        var line = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(line)) break;
        lines.Add(line);
    }
    return string.Join('\n', lines);
}

static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
