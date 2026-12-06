using CasingDesign.Core.Domain;
using CasingDesign.Core.Engineering;
using Xunit;

namespace CasingDesign.Core.Tests.Engineering;

public class DesignerTests
{
    private readonly DesignConstraints _c = new();

    [Fact]
    public void 自下而上_高压剖面产出可行多层方案()
    {
        var profile = TestProfiles.HighPressureTransition();
        var result = new BottomUpDesigner(new WellboreValidator(_c), _c).Design(profile);

        Assert.True(result.Feasible, string.Join("；", result.Messages));
        Assert.True(result.StringCount >= 3);
        Assert.Equal(50, result.Strings[0].SettingDepthM, 1);   // 导管
        Assert.Equal(300, result.Strings[1].SettingDepthM, 1);  // 表层

        // 鞋深严格递增、末层到 TD
        for (var i = 1; i < result.Strings.Count; i++)
            Assert.True(result.Strings[i].SettingDepthM > result.Strings[i - 1].SettingDepthM);
        Assert.Equal(profile.TotalDepth, result.Strings[^1].SettingDepthM, 1);
    }

    [Fact]
    public void 自上而下_高压剖面产出可行方案且鞋深递增()
    {
        var profile = TestProfiles.HighPressureTransition();
        var result = new TopDownDesigner(new WellboreValidator(_c), _c).Design(profile);

        Assert.True(result.Feasible, string.Join("；", result.Messages));
        Assert.Equal(50, result.Strings[0].SettingDepthM, 1);
        for (var i = 1; i < result.Strings.Count; i++)
            Assert.True(result.Strings[i].SettingDepthM > result.Strings[i - 1].SettingDepthM);
        Assert.Equal(profile.TotalDepth, result.Strings[^1].SettingDepthM, 1);
    }

    [Fact]
    public void 两路线方案_均通过独立整体复验()
    {
        var profile = TestProfiles.HighPressureTransition();
        var validator = new WellboreValidator(_c);
        var bu = new BottomUpDesigner(validator, _c).Design(profile);
        var td = new TopDownDesigner(validator, _c).Design(profile);

        foreach (var design in new[] { bu, td })
        {
            double prev = 0;
            for (var i = 0; i < design.Strings.Count; i++)
            {
                var s = design.Strings[i];
                Assert.Empty(validator.CheckInterval(profile, prev, s.SettingDepthM, s.MudWeightGcc));
                // 导管（i==0）不承担关井承压
                if (prev > 0 && i >= 2)
                    Assert.Null(validator.CheckKickAtShoe(profile, s.MudWeightGcc, prev, s.SettingDepthM));
                prev = s.SettingDepthM;
            }
        }
    }

    [Fact]
    public void 温和剖面_套管层数少于高压剖面()
    {
        var gentle = TestProfiles.Gentle();
        var tough = TestProfiles.HighPressureTransition();

        var gentleBu = new BottomUpDesigner(new WellboreValidator(_c), _c).Design(gentle);
        var toughBu = new BottomUpDesigner(new WellboreValidator(_c), _c).Design(tough);

        Assert.True(gentleBu.Feasible && toughBu.Feasible);
        Assert.True(gentleBu.StringCount < toughBu.StringCount);
    }

    [Fact]
    public void 权衡协调_产出可行方案并通过复验()
    {
        var profile = TestProfiles.HighPressureTransition();
        var validator = new WellboreValidator(_c);
        var bu = new BottomUpDesigner(validator, _c).Design(profile);
        var td = new TopDownDesigner(validator, _c).Design(profile);

        var report = new Reconciler(validator, _c, new CostEstimator()).Reconcile(profile, bu, td);

        Assert.True(report.Feasible, report.Summary);
        Assert.Empty(report.RecheckViolations);
        Assert.NotNull(report.ReconciledCost);
        Assert.True(report.ReconciledCost!.TotalWan > 0);
    }

    [Fact]
    public void 窗口反转剖面_设计判不可行并给出原因()
    {
        var profile = new PressureProfile(TestProfiles.InvertedWindow());
        var errors = profile.Validate();
        Assert.NotEmpty(errors);

        var result = new BottomUpDesigner(new WellboreValidator(_c), _c).Design(profile);
        Assert.False(result.Feasible);
        Assert.NotEmpty(result.Messages);
    }

    [Fact]
    public void 成本估算_层数越多辅助费越高且逐层计价()
    {
        var profile = TestProfiles.HighPressureTransition();
        var design = new BottomUpDesigner(new WellboreValidator(_c), _c).Design(profile);
        var report = new CostEstimator().Estimate(design);

        Assert.Equal(design.StringCount, report.PerStringWan.Count);
        Assert.True(report.TotalWan > report.CasingCostWan); // 含辅助费
        Assert.All(report.PerStringWan, w => Assert.True(w > 0));
    }

    [Fact]
    public void 泥浆密度始终落在防喷防漏窗口内()
    {
        var profile = TestProfiles.HighPressureTransition();
        var validator = new WellboreValidator(_c);
        var design = new TopDownDesigner(validator, _c).Design(profile);

        double prev = 0;
        foreach (var s in design.Strings)
        {
            for (var d = prev + _c.ScanStepM; d <= s.SettingDepthM; d += _c.ScanStepM)
            {
                var (min, max) = validator.MudWindowAt(profile, d);
                Assert.InRange(s.MudWeightGcc, min - 1e-9, max + 1e-9);
            }
            prev = s.SettingDepthM;
        }
    }
}
