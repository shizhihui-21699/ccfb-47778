using CasingDesign.Core.Tools;
using CasingDesign.FakeModel.Conversation;
using Xunit;

namespace CasingDesign.Core.Tests.FakeModel;

public class ScriptedSessionTests
{
    private const string Spoken =
        "0米，孔隙压力1.02，破裂压力1.85\n" +
        "300米，孔隙压力1.05，破裂压力1.80\n" +
        "1000米，孔隙压力1.10，破裂压力1.75\n" +
        "2000米，孔隙压力1.30，破裂压力1.85\n" +
        "2500米，孔隙压力1.55，破裂压力1.95\n" +
        "3000米，孔隙压力1.75，破裂压力2.00\n" +
        "3500米，孔隙压力1.75，破裂压力1.95";

    private static DesignSessionOrchestrator NewOrchestrator() =>
        new(new ScriptedCasingDesignModel(), new ToolRegistry());

    [Fact]
    public void 完整会话_依次调用五个工具并收敛()
    {
        var session = NewOrchestrator().RunFromSpokenInput(Spoken);

        Assert.True(session.Ok, session.Error);
        foreach (var tool in new[]
                 {
                     "design_bottom_up", "design_top_down", "reconcile_designs",
                     "validate_program", "estimate_cost"
                 })
            Assert.True(session.ToolResults.ContainsKey(tool), $"缺少工具调用 {tool}");

        // 最后一条助手消息不再携带工具调用
        var lastAssistant = session.Transcript.Last(m => m.Role == ChatRole.Assistant);
        Assert.Empty(lastAssistant.ToolCalls);
    }

    [Fact]
    public void 会话产出_协调方案通过复验且成本为正()
    {
        var session = NewOrchestrator().RunFromSpokenInput(Spoken);

        Assert.True(session.Ok, session.Error);
        Assert.NotNull(session.Reconciliation);
        Assert.True(session.Reconciliation!.Feasible);
        Assert.Empty(session.Reconciliation.RecheckViolations);
        Assert.True(session.Reconciliation.ReconciledCost!.TotalWan > 0);
    }

    [Fact]
    public void 对话记录_工具调用与回填交替出现()
    {
        var session = NewOrchestrator().RunFromSpokenInput(Spoken);

        var assistantToolCalls = session.Transcript
            .Count(m => m.Role == ChatRole.Assistant && m.ToolCalls.Count > 0);
        var toolBackfills = session.Transcript.Count(m => m.Role == ChatRole.Tool);

        Assert.Equal(5, assistantToolCalls);
        Assert.Equal(5, toolBackfills);
    }

    [Fact]
    public void 无效口述_返回错误而非抛异常()
    {
        var session = NewOrchestrator().RunFromSpokenInput("这段话说的是别的事情，没有压力数据");

        Assert.False(session.Ok);
        Assert.NotNull(session.Error);
        Assert.Empty(session.Transcript);
    }

    [Fact]
    public void 假模型自报名称_标识为脚本服务()
    {
        var model = new ScriptedCasingDesignModel();
        Assert.Contains("fake", model.ModelName);
    }
}
