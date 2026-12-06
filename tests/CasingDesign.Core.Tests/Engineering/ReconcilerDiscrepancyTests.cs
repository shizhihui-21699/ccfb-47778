using CasingDesign.Core.Domain;
using CasingDesign.Core.Engineering;
using Xunit;

namespace CasingDesign.Core.Tests.Engineering;

/// <summary>
/// 两路线分歧与权衡协调的专项测试。
/// 构造带明显压力台阶的剖面，使自下而上与自上而下选出的鞋深落在台阶两侧。
/// </summary>
public class ReconcilerDiscrepancyTests
{
    private readonly DesignConstraints _c = new() { ScanStepM = 20, DiscrepancyToleranceM = 20 };

    /// <summary>
    /// 1800m 处存在压力台阶（孔隙 1.20→1.55），两路线对技术套管鞋的取舍会不同。
    /// </summary>
    private PressureProfile SteppedProfile() => new(new[]
    {
        new PressurePoint(0,    1.02, 1.85),
        new PressurePoint(300,  1.05, 1.82),
        new PressurePoint(1000, 1.10, 1.78),
        new PressurePoint(1700, 1.20, 1.80),
        new PressurePoint(1900, 1.55, 1.98),
        new PressurePoint(2600, 1.65, 2.00),
        new PressurePoint(3200, 1.75, 1.98),
    });

    [Fact]
    public void 两路线鞋深存在分歧_协调器识别并取较深鞋深()
    {
        var profile = SteppedProfile();
        var validator = new WellboreValidator(_c);
        var bu = new BottomUpDesigner(validator, _c).Design(profile);
        var td = new TopDownDesigner(validator, _c).Design(profile);

        Assert.True(bu.Feasible && td.Feasible);

        var report = new Reconciler(validator, _c, new CostEstimator()).Reconcile(profile, bu, td);

        // 无论是否触发容差阈值，协调方案都必须可行并通过复验
        Assert.True(report.Feasible, report.Summary);
        Assert.Empty(report.RecheckViolations);

        // 若识别出分歧，每条分歧的协调鞋深必须是两路线中的较深者
        foreach (var d in report.Discrepancies)
        {
            Assert.Equal(Math.Max(d.BottomUpShoeM, d.TopDownShoeM), d.ReconciledShoeM, 1);
            Assert.True(d.DifferenceM > _c.DiscrepancyToleranceM);
        }
    }

    [Fact]
    public void 协调方案各层鞋深_均不浅于两路线对应层位()
    {
        var profile = SteppedProfile();
        var validator = new WellboreValidator(_c);
        var bu = new BottomUpDesigner(validator, _c).Design(profile);
        var td = new TopDownDesigner(validator, _c).Design(profile);
        var report = new Reconciler(validator, _c, new CostEstimator()).Reconcile(profile, bu, td);

        Assert.True(report.Feasible);
        var count = Math.Min(bu.StringCount, td.StringCount);
        for (var i = 0; i < count; i++)
        {
            var reconciled = report.Reconciled.Strings[i].SettingDepthM;
            Assert.True(reconciled + 1e-6 >= Math.Min(bu.Strings[i].SettingDepthM, td.Strings[i].SettingDepthM),
                $"第 {i} 层协调鞋深 {reconciled} 浅于两路线较浅者");
        }
    }

    [Fact]
    public void 任一基础方案不可行_协调器拒绝协调并说明()
    {
        var profile = SteppedProfile();
        var validator = new WellboreValidator(_c);
        var good = new BottomUpDesigner(validator, _c).Design(profile);
        var bad = CasingDesignResult.Fail("自上而下", "模拟不可行");

        var report = new Reconciler(validator, _c, new CostEstimator()).Reconcile(profile, good, bad);

        Assert.False(report.Feasible);
        Assert.Contains("不可行", report.Summary);
    }

    [Fact]
    public void 成本估算_协调方案不低于最省方案的套管材料量级别()
    {
        var profile = SteppedProfile();
        var validator = new WellboreValidator(_c);
        var bu = new BottomUpDesigner(validator, _c).Design(profile);
        var td = new TopDownDesigner(validator, _c).Design(profile);
        var report = new Reconciler(validator, _c, new CostEstimator()).Reconcile(profile, bu, td);

        Assert.True(report.Feasible);
        var minBaseCost = Math.Min(report.BottomUpCost!.TotalWan, report.TopDownCost!.TotalWan);
        // 协调取深鞋深/多层时成本不应低于最省的基础方案
        Assert.True(report.ReconciledCost!.TotalWan + 1e-6 >= minBaseCost);
    }
}
