using CasingDesign.Core.Domain;
using CasingDesign.Core.Engineering;
using Xunit;

namespace CasingDesign.Core.Tests.Engineering;

public class WellboreValidatorTests
{
    private static WellboreValidator NewValidator(DesignConstraints? c = null) => new(c ?? new DesignConstraints());

    [Fact]
    public void MudWindow_包含抽吸与激动余量()
    {
        var v = NewValidator();
        var profile = TestProfiles.Gentle();
        var (min, max) = v.MudWindowAt(profile, 1500);

        Assert.Equal(1.12 + 0.05, min, 3); // 孔隙 + 抽吸余量
        Assert.Equal(1.85 - 0.05, max, 3); // 破裂 − 激动余量
    }

    [Fact]
    public void 泥浆低于孔隙加抽吸余量_报SwabKick()
    {
        var v = NewValidator();
        var profile = TestProfiles.Gentle();
        var violations = v.CheckInterval(profile, 1000, 1500, 1.13); // 需 1.17

        Assert.Contains(violations, x => x.Kind == ConstraintKind.SwabKick);
    }

    [Fact]
    public void 泥浆加激动超过破裂_报FractureSurge()
    {
        var v = NewValidator();
        var profile = TestProfiles.Gentle();
        var violations = v.CheckInterval(profile, 1000, 1500, 1.82); // 1.82+0.05 > 1.85

        Assert.Contains(violations, x => x.Kind == ConstraintKind.FractureSurge);
    }

    [Fact]
    public void 裸眼压差超限_报DifferentialSticking()
    {
        // 手动构造：泥浆 1.60、孔隙 1.05、井深 3000 m → Δp = 0.00981·0.55·3000 ≈ 16.2 MPa > 15
        var profile = new PressureProfile(new[]
        {
            new PressurePoint(0, 1.05, 2.20),
            new PressurePoint(3000, 1.05, 2.20),
        });
        var v = NewValidator();

        var violations = v.CheckInterval(profile, 2800, 3000, 1.60);

        var sticking = Assert.Single(violations.Where(x => x.Kind == ConstraintKind.DifferentialSticking));
        Assert.True(sticking.ActualMPa > 15.0);
    }

    [Fact]
    public void 压差在允许范围内_不报粘卡()
    {
        var profile = new PressureProfile(new[]
        {
            new PressurePoint(0, 1.05, 2.20),
            new PressurePoint(3000, 1.05, 2.20),
        });
        var v = NewValidator();

        var violations = v.CheckInterval(profile, 1000, 1500, 1.30);
        // Δp = 0.00981·0.25·1500 ≈ 3.68 MPa，远低于 15
        Assert.DoesNotContain(violations, x => x.Kind == ConstraintKind.DifferentialSticking);
    }

    [Fact]
    public void 低于坍塌压力加余量_报Collapse()
    {
        var v = NewValidator();
        var profile = TestProfiles.WithCollapse();
        // 2000m 坍塌 1.45 + 余量 0.02 = 1.47；用 1.30 必违反（同时也会触发其它约束，只检查包含关系）
        var violations = v.CheckInterval(profile, 1800, 2000, 1.30);

        Assert.Contains(violations, x => x.Kind == ConstraintKind.Collapse);
    }

    [Fact]
    public void 关井鞋部承压_浅鞋违反深鞋通过()
    {
        var v = NewValidator();
        var profile = TestProfiles.HighPressureTransition();
        const double mud = 1.80; // 钻 3500m 所需泥浆（孔隙 1.75 + 0.05）

        // 鞋 1000m：ρ_shoe = 1.80 + (1.80−1.75)·3500/1000 = 1.975 > 破裂 1.75 → 违反
        var shallow = v.CheckKickAtShoe(profile, mud, 1000, 3500);
        Assert.NotNull(shallow);
        Assert.Equal(ConstraintKind.KickAtShoe, shallow!.Kind);

        // 鞋 3000m：ρ_shoe = 1.80 + 0.05·3500/3000 ≈ 1.858 < 破裂 2.00 → 通过
        var deep = v.CheckKickAtShoe(profile, mud, 3000, 3500);
        Assert.Null(deep);
    }

    [Fact]
    public void 合法窗口内泥浆_无任何违反()
    {
        var v = NewValidator();
        var profile = TestProfiles.Gentle();
        var violations = v.CheckInterval(profile, 500, 1500, 1.30);

        Assert.Empty(violations);
    }

    [Fact]
    public void 每类约束只返回最严重的一条()
    {
        var v = NewValidator();
        var profile = TestProfiles.Gentle();
        var violations = v.CheckInterval(profile, 500, 2000, 1.0); // 全程欠平衡

        Assert.Single(violations.Where(x => x.Kind == ConstraintKind.SwabKick));
    }

    [Fact]
    public void 表层套管鞋作为第一承压面_深于导管时通过校核()
    {
        var v = NewValidator();
        var profile = TestProfiles.HighPressureTransition();
        const double mud = 1.35; // 技术段泥浆，高于表层孔隙压力

        // 表层鞋 300m、钻至 2160m：ρ_shoe = 1.35 + (1.35−1.346)·2160/300 ≈ 1.379 < 破裂 1.80 → 通过
        var surfaceShoe = v.CheckKickAtShoe(profile, mud, 300, 2160);
        Assert.Null(surfaceShoe);

        // 同一泥浆若错误地用导管鞋 50m 校核：ρ_shoe = 1.35 + 0.30·300/50 = 3.15 ≫ 破裂 → 必违反，
        // 证明导管不能作为承压面、设计器必须跳过它
        var conductorShoe = v.CheckKickAtShoe(profile, mud, 50, 300);
        Assert.NotNull(conductorShoe);
        Assert.Equal(ConstraintKind.KickAtShoe, conductorShoe!.Kind);
    }
}
