using CasingDesign.Core.Domain;
using CasingDesign.Core.Engineering;
using CasingDesign.Core.Tools;
using Xunit;

namespace CasingDesign.Core.Tests.Tools;

public class ToolRegistryTests
{
    [Fact]
    public void 注册表包含全部五个设计工具()
    {
        var registry = new ToolRegistry();
        foreach (var name in new[]
                 {
                     "design_bottom_up", "design_top_down", "reconcile_designs",
                     "validate_program", "estimate_cost"
                 })
            Assert.True(registry.Exists(name));
    }

    [Fact]
    public void 自下而上工具_返回结构化设计载荷()
    {
        var registry = new ToolRegistry();
        var result = registry.Invoke("design_bottom_up",
            new ToolArguments { Profile = TestProfiles.HighPressureTransition() });

        Assert.True(result.Ok, result.Summary);
        var design = Assert.IsType<CasingDesignResult>(result.Payload);
        Assert.True(design.StringCount >= 3);
    }

    [Fact]
    public void 缺少剖面_工具返回失败而非抛异常()
    {
        var registry = new ToolRegistry();
        var result = registry.Invoke("design_top_down", new ToolArguments());

        Assert.False(result.Ok);
        Assert.Contains("pressure_profile", result.Summary);
    }

    [Fact]
    public void 未注册工具_抛出可识别异常()
    {
        var registry = new ToolRegistry();
        Assert.Throws<KeyNotFoundException>(() => registry.Resolve("no_such_tool"));
    }

    [Fact]
    public void 完整工具链_自下而上_自上而下_协调_复验_成本()
    {
        var registry = new ToolRegistry();
        var profile = TestProfiles.HighPressureTransition();
        var args = new ToolArguments { Profile = profile, Constraints = new DesignConstraints() };

        var bu = registry.Invoke("design_bottom_up", args);
        var td = registry.Invoke("design_top_down", args);
        Assert.True(bu.Ok && td.Ok);

        var reconcile = registry.Invoke("reconcile_designs", args with
        {
            BottomUpResult = (CasingDesignResult)bu.Payload!,
            TopDownResult = (CasingDesignResult)td.Payload!
        });
        Assert.True(reconcile.Ok, reconcile.Summary);
        var report = (ReconciliationReport)reconcile.Payload!;

        var validation = registry.Invoke("validate_program", args with
        {
            Candidate = report.Reconciled
        });
        Assert.True(validation.Ok, validation.Summary);

        var cost = registry.Invoke("estimate_cost", new ToolArguments { Candidate = report.Reconciled });
        Assert.True(cost.Ok);
    }
}
