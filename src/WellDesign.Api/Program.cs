using WellDesign.Core.Modeling;
using WellDesign.Core.Tools;

// 井身结构设计助手的 HTTP 宿主。模型环仍是固定回复假服务(DemoScenario 剧本),
// 但设计工具是真实确定性引擎; 接入真实大模型时只需替换 IModelService 实现。
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<CasingDesignTool>();
var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    service = "WellStructureAssistant.Api",
    modelRing = "FakeModelService(fixed-reply)",
    tool = CasingDesignTool.ToolName,
}));

/// <summary>直接调用设计工具: 请求体为 DesignToolArguments JSON(profile + options + strategy)。</summary>
app.MapPost("/api/design", async (HttpContext http, CasingDesignTool tool) =>
{
    var body = await new StreamReader(http.Request.Body).ReadToEndAsync(http.RequestAborted);
    var json = await tool.InvokeAsync(body, http.RequestAborted);
    return Results.Content(json, "application/json; charset=utf-8");
});

/// <summary>跑内置“邻井A-1”完整 Agent 剧本: 工程师口述 -> 假模型固定回复(含工具调用) -> 真实设计工具 -> 报告。</summary>
app.MapPost("/api/assistant/demo", async () =>
{
    var orchestrator = DemoScenario.CreateOrchestrator();
    var run = await orchestrator.RunAsync(DemoScenario.EngineerBrief);
    return Results.Ok(new
    {
        model = "fake-fixed-reply-model",
        finalText = run.FinalText,
        eventCount = run.Events.Count,
        design = run.Design,
    });
});

app.Run();
