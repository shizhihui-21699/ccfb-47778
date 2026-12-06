using CasingDesign.Core.Domain;
using CasingDesign.Core.Engineering;
using Xunit;

namespace CasingDesign.Core.Tests.Engineering;

/// <summary>约束收紧到无可行解时的失败路径测试。</summary>
public class InfeasibleDesignTests
{
    private static PressureProfile NarrowWindowProfile() => new(new[]
    {
        new PressurePoint(0,    1.02, 1.85),
        new PressurePoint(1000, 1.30, 1.42),  // 窗口仅 0.12
        new PressurePoint(2000, 1.60, 1.70),  // 窗口仅 0.10
        new PressurePoint(3000, 1.75, 1.82),  // 窗口仅 0.07
    });

    [Fact]
    public void 抽吸加激动余量吃掉全部窗口_两路线均判不可行()
    {
        var profile = NarrowWindowProfile();
        // 窗口 0.07 < 抽吸 0.05 + 激动 0.05 = 0.10，深部无可行泥浆
        var c = new DesignConstraints { SwabMargin = 0.05, SurgeMargin = 0.05 };
        var validator = new WellboreValidator(c);

        var bu = new BottomUpDesigner(validator, c).Design(profile);
        var td = new TopDownDesigner(validator, c).Design(profile);

        Assert.False(bu.Feasible);
        Assert.False(td.Feasible);
        Assert.All(bu.Messages, m => Assert.False(string.IsNullOrWhiteSpace(m)));
    }

    [Fact]
    public void 放宽余量_同一剖面恢复可行()
    {
        var profile = NarrowWindowProfile();
        var loose = new DesignConstraints { SwabMargin = 0.02, SurgeMargin = 0.02 };
        var validator = new WellboreValidator(loose);

        var bu = new BottomUpDesigner(validator, loose).Design(profile);
        Assert.True(bu.Feasible, string.Join("；", bu.Messages));
    }

    [Fact]
    public void 防粘卡压差上限收紧_触发DifferentialSticking约束()
    {
        // 泥浆 1.50、孔隙 1.05、2500m → Δp = 0.00981·0.45·2500 ≈ 11.0 MPa
        var profile = new PressureProfile(new[]
        {
            new PressurePoint(0, 1.05, 2.10),
            new PressurePoint(2500, 1.05, 2.10),
        });
        var tight = new DesignConstraints { MaxDifferentialPressureMPa = 8.0 };
        var validator = new WellboreValidator(tight);

        var violations = validator.CheckInterval(profile, 2000, 2500, 1.50);
        Assert.Contains(violations, x => x.Kind == ConstraintKind.DifferentialSticking);
    }

    [Fact]
    public void 控制点不足_构造剖面即拒绝()
    {
        Assert.Throws<ArgumentException>(() => new PressureProfile(new[]
        {
            new PressurePoint(1000, 1.1, 1.8)
        }));
    }
}
