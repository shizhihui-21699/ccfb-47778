using WellDesign.Core.Domain;
using WellDesign.Core.Engineering;
using WellDesign.Core.Modeling;
using Xunit;

namespace WellDesign.Core.Tests;

/// <summary>
/// 内置“邻井A-1”演示剖面的端到端数字契约。这些期望值由独立 Python 原型
/// (/tmp/well-tune/proto3.py, 与 C# 同一公式口径) 标定, 并在测试里用 PressureMath 独立复算关键值,
/// 防止“引擎和测试调用同一个函数所以全过”的自证问题。
/// </summary>
public class CanonicalWellDesignTests
{
    private static readonly PressureProfile Profile = DemoScenario.CanonicalProfile;
    private static readonly DesignOptions Options = DesignOptions.Default;
    private readonly CasingDesignEngine _engine = new(Options);

    private static double[] Depths(CasingProgram p) => p.SeatDepthsM.ToArray();

    [Fact]
    public void BottomUp_MatchesCalibratedSeatsAndCost()
    {
        var bu = _engine.DesignBottomUp(Profile);

        Assert.True(bu.HardFeasible);
        Assert.Equal(new[] { 250.0, 900.0, 3400.0, 4200.0, 5000.0 }, Depths(bu));
        Assert.Equal(5, bu.StringCount);
        Assert.Equal(15_345_000, bu.TotalCostYuan);
        Assert.False(bu.MeetsTargetMargins); // 900-3400 段窗口余量卡到约 0
        Assert.Equal(0.0, bu.MinWindowMarginEmw, 9);
    }

    [Fact]
    public void TopDown_MatchesCalibratedSeatsAndCost()
    {
        var td = _engine.DesignTopDown(Profile);

        Assert.True(td.HardFeasible);
        Assert.Equal(new[] { 250.0, 2600.0, 3400.0, 4200.0, 5000.0 }, Depths(td));
        Assert.Equal(18_065_000, td.TotalCostYuan);
        Assert.True(td.MeetsTargetMargins);
        Assert.Equal(0.10, td.MinWindowMarginEmw, 9);
        // 最不利场景: 250m 导管鞋对 2600m 过渡带溢流:
        // Pf=1.42*0.00981*250=3.48255; Pshoe=1.28*0.00981*2600 - 1.36*0.00981*2350 = 1.29492;
        // margin = 3.48255 - 1.29492 - 0.5 = 1.68763
        Assert.Equal(1.68763, td.MinKickMarginMpa, 4);
    }

    [Fact]
    public void Search_FindsSixFeasiblePrograms_AndCostOptimalIsBottomUp()
    {
        var all = _engine.SearchPrograms(Profile);
        var feasible = all.Where(p => p.HardFeasible).ToList();

        Assert.Equal(31, all.Count);                 // 32 个子集减去 7 层超出目录的那一个
        Assert.Equal(6, feasible.Count);
        Assert.Equal(15_345_000, feasible.Min(p => p.TotalCostYuan));

        var comparison = _engine.DesignComparison(Profile);
        Assert.Equal(Depths(comparison.BottomUp), Depths(comparison.CostOptimal));
        Assert.Equal(15_345_000, comparison.CostOptimal.TotalCostYuan);
    }

    [Fact]
    public void Reconciler_RecommendsSixStringMarginRobustPlan()
    {
        var r = _engine.DesignComparison(Profile);

        Assert.Equal(new[] { 250.0, 900.0, 2600.0, 3400.0, 4200.0, 5000.0 }, Depths(r.Recommended));
        Assert.Equal(16_401_000, r.Recommended.TotalCostYuan);
        Assert.True(r.Recommended.MeetsTargetMargins);
        Assert.Equal(0.10, r.Recommended.MinWindowMarginEmw, 9);

        // 推荐方案必须是“满足目标余量”的方案里最便宜的
        var cheapestQualified = r.FeasiblePrograms
            .Where(p => p.MeetsTargetMargins)
            .MinBy(p => p.TotalCostYuan)!;
        Assert.Equal(r.Recommended.SeatDepthsM, cheapestQualified.SeatDepthsM);
    }

    [Fact]
    public void Differences_LocateThe900Vs2600SurfaceShoeDisagreement()
    {
        var r = _engine.DesignComparison(Profile);

        var moved = r.Differences.Single(d => d.Kind == "moved");
        Assert.Equal(2, moved.Ordinal);
        Assert.Equal(900.0, moved.BottomUpDepthM);
        Assert.Equal(2600.0, moved.TopDownDepthM);
        Assert.Equal(1700.0, moved.DeltaM);
    }

    [Fact]
    public void Section_3400_4200_HasHandComputedMudWindowAndDifferential()
    {
        // 独立手算: 该段只有异常高压气层 (孔压1.74, 破裂2.02)
        var evaluator = new SectionEvaluator(Options);
        var section = evaluator.EvaluateSection(Profile, 3, 3400, 4200);

        Assert.Equal(1.82, section.PlannedMudEmw, 12);          // 1.74 + 0.08 抽吸
        Assert.Equal(0.10, section.WindowMarginEmw, 9);         // 2.02 - (1.82 + 0.10)
        Assert.Equal(3.29616, section.MaxDifferentialPressureMpa, 5); // 0.08*9.81*4200/1000
        Assert.True(section.WindowConstraintPassed);
        Assert.True(section.DifferentialConstraintPassed);
    }

    [Fact]
    public void KickCheck_At3400Shoe_Against4200GasLayer_MatchesHandCalc()
    {
        var evaluator = new SectionEvaluator(Options);
        var section = evaluator.EvaluateSection(Profile, 3, 3400, 4200);
        var scenarios = evaluator.EvaluateKickScenarios(Profile, 3400, section);
        var worst = scenarios.Single();

        // Pf(3400) 保守取相邻两层最弱破裂 1.86: 1.86*9.81*3400/1000 = 62.03844
        Assert.Equal(62.03844, worst.ShoeFracturePressureMpa, 5);
        // P_shoe = 1.74*9.81*4200/1000 - 1.82*9.81*800/1000 = 57.40812
        Assert.Equal(57.40812, worst.TransmittedShoePressureMpa, 5);
        // margin = 62.03844 - 57.40812 - 0.5 = 4.13032
        Assert.Equal(4.13032, worst.SafetyMarginMpa, 4);
        Assert.True(worst.Passed);
    }

    [Fact]
    public void NaiveTwoStringPlan_FailsWindowAndDifferentialSticking()
    {
        var program = new ProgramEvaluator(Options).Evaluate(
            new[] { 250.0, 5000.0 }, "naive", Profile);

        Assert.False(program.HardFeasible);
        var codes = program.Violations.Select(v => v.Code).ToList();
        Assert.Contains("MudWindowFracture", codes);
        Assert.Contains("DifferentialSticking", codes);

        var dp = program.Sections.Single(s => s.TopDepthM == 250 && s.BottomDepthM == 5000);
        Assert.Equal(21.582, dp.MaxDifferentialPressureMpa, 3); // (1.82-1.38)*9.81*5000/1000
    }

    [Fact]
    public void NaivePlanWith2600Shoe_FailsKickContainment_AtHighPressureGasLayer()
    {
        // 题眼: 2600m 鞋在压力过渡带(破裂当量1.70), 包不住 4200m 高压气层溢流
        var program = new ProgramEvaluator(Options).Evaluate(
            new[] { 250.0, 2600.0, 5000.0 }, "naive-kick", Profile);

        var kickViolation = program.Violations.Single(v => v.Code == "KickContainment");
        Assert.Equal(4200.0, kickViolation.DepthM);
        Assert.Equal("异常高压气层", kickViolation.LayerName);
        Assert.Equal(-0.26456, kickViolation.ActualValue, 3); // 余量为负约 -0.26MPa
    }

    [Fact]
    public void ExtraSeatAt3400_RepairsThe2600KickFailure()
    {
        // [250,2600,4200,5000] 仍失败(缺 3400 屏障); 插入 3400 后整条链可行
        var missing3400 = new ProgramEvaluator(Options).Evaluate(
            new[] { 250.0, 2600.0, 4200.0, 5000.0 }, "missing-3400", Profile);
        Assert.False(missing3400.HardFeasible);
        Assert.Contains(missing3400.Violations, v => v.Code == "KickContainment");

        var repaired = _engine.DesignComparison(Profile).Recommended;
        Assert.Contains(3400.0, repaired.SeatDepthsM);
        Assert.True(repaired.HardFeasible);
    }
}
