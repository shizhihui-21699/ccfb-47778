using System.Text.Json;
using WellDesign.Core.Modeling;
using WellDesign.Core.Reporting;
using WellDesign.Core.Tools;
using Xunit;

namespace WellDesign.Core.Tests;

/// <summary>
/// 经过真实入口(Agent 循环 -> 工具分发 -> 引擎 -> JSON 回灌 -> 报告解析)的端到端测试,
/// 而不是直接调底层设计函数。
/// </summary>
public class AgentEndToEndTests
{
    [Fact]
    public async Task DemoScript_DrivesRealDesignTool_AndReturnsRecommendedPlan()
    {
        var orchestrator = DemoScenario.CreateOrchestrator();
        var run = await orchestrator.RunAsync(DemoScenario.EngineerBrief);

        // 假模型两轮: 第一轮带工具调用, 第二轮给最终固定回复
        var modelEvents = run.Events.Where(e => e.Kind == "model-reply").ToList();
        Assert.Equal(2, modelEvents.Count);

        var callEvent = run.Events.Single(e => e.Kind == "tool-call");
        Assert.NotNull(callEvent.ToolCall);
        Assert.Equal(CasingDesignTool.ToolName, callEvent.ToolCall!.Name);
        Assert.Contains("异常高压气层", callEvent.ToolCall.ArgumentsJson);

        var resultEvent = run.Events.Single(e => e.Kind == "tool-result");
        Assert.NotNull(resultEvent.ToolResultJson);
        Assert.Contains("recommended", resultEvent.ToolResultJson);

        // 从工具结果 JSON 解析出的报告与引擎口径一致
        Assert.NotNull(run.Design);
        Assert.Equal(new[] { 250.0, 900.0, 2600.0, 3400.0, 4200.0, 5000.0 },
            run.Design!.Recommended.SeatDepthsM);
        Assert.Equal(16_401_000, run.Design.Recommended.TotalCostYuan);

        // 最终回复是非空固定文本, 且循环正常结束(没有耗尽轮次)
        Assert.Contains("1640.1", run.FinalText);
        Assert.Contains("250/900/2600/3400/4200/5000", run.FinalText);
    }

    [Fact]
    public async Task FakeModel_ReplaysFixedScript_WithoutAnyNetwork()
    {
        var model = DemoScenario.CreateFakeModel();
        var tools = DemoScenario.CreateToolRegistry();
        var reply1 = await model.CompleteAsync(Array.Empty<ChatMessage>(), tools.Descriptors);
        var reply2 = await model.CompleteAsync(Array.Empty<ChatMessage>(), tools.Descriptors);
        var reply3 = await model.CompleteAsync(Array.Empty<ChatMessage>(), tools.Descriptors);

        Assert.NotNull(reply1.ToolCalls);
        Assert.Single(reply1.ToolCalls!);
        Assert.Null(reply2.ToolCalls);
        Assert.Equal(reply2.Text, reply3.Text); // 剧本播完后重复最后一轮固定回复
        Assert.Equal("fake-fixed-reply-model", model.Name);
    }

    [Fact]
    public async Task UnknownToolCall_ReturnsErrorJson_AndLoopContinues()
    {
        var registry = new ToolRegistry().Register(new CasingDesignTool());
        var fake = new FakeModelService(new[]
        {
            new ModelReply("调用一个不存在的工具", new[] { new ToolCallRequest("c1", "no_such_tool", "{}") }),
            new ModelReply("结束"),
        });
        var orchestrator = new AgentOrchestrator(fake, registry);
        var run = await orchestrator.RunAsync("测试");

        var toolResult = run.Events.Single(e => e.Kind == "tool-result").ToolResultJson!;
        using var doc = JsonDocument.Parse(toolResult);
        Assert.Contains("未注册", doc.RootElement.GetProperty("error").GetString());
        Assert.Equal("结束", run.FinalText);
    }

    [Fact]
    public void Report_ContainsKeyNumbers_AndNoBrokenFormatSpecifiers()
    {
        var result = new WellDesign.Core.Engineering.CasingDesignEngine()
            .DesignComparison(DemoScenario.CanonicalProfile);
        var text = ReportFormatter.RenderComparison(result);

        Assert.Contains("1534.5", text);
        Assert.Contains("1806.5", text);
        Assert.Contains("1640.1", text);
        Assert.Contains("250/900/2600/3400/4200/5000", text);
        // 回归: 早期误用 Python 风格格式符曾输出 "-F+3f"
        Assert.DoesNotContain("F+3f", text);
        Assert.DoesNotContain("-+0.000", text);
    }
}
