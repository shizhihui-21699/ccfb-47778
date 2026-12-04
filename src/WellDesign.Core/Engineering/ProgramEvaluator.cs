using System.Globalization;
using WellDesign.Core.Domain;

namespace WellDesign.Core.Engineering;

/// <summary>
/// 把一组套管鞋深度(升序, 首层为导管鞋、末层为总深)评估为完整 <see cref="CasingProgram"/>:
/// 逐段做泥浆窗口、压差粘卡、关井承压校核, 生成违约清单、成本与余量汇总。
/// 两个方向的贪心设计器、穷举搜索和 DP 优化都走这同一个评估口径, 保证结果可比。
/// </summary>
public sealed class ProgramEvaluator
{
    private readonly DesignOptions _o;
    private readonly SectionEvaluator _sections;

    public ProgramEvaluator(DesignOptions options)
    {
        _o = options ?? throw new ArgumentNullException(nameof(options));
        _sections = new SectionEvaluator(_o);
    }

    public SectionEvaluator SectionEvaluator => _sections;

    public CasingProgram Evaluate(IReadOnlyList<double> seatDepthsM, string strategy, PressureProfile profile)
    {
        ArgumentNullException.ThrowIfNull(seatDepthsM);
        ArgumentNullException.ThrowIfNull(profile);

        var seats = seatDepthsM.ToList();
        if (seats.Count < 2)
        {
            throw new ArgumentException("套管方案至少包含导管鞋和完钻井深两个深度", nameof(seatDepthsM));
        }

        for (var i = 0; i < seats.Count; i++)
        {
            if (seats[i] <= 0)
            {
                throw new ArgumentException($"第 {i + 1} 个套管鞋深度必须大于 0: {seats[i]}");
            }
            if (i > 0 && seats[i] <= seats[i - 1] + _o.Tolerance)
            {
                throw new ArgumentException("套管鞋深度必须严格递增");
            }
        }

        if (Math.Abs(seats[^1] - profile.TotalDepthM) > 1e-6)
        {
            throw new ArgumentException(
                $"末层套管鞋 {seats[^1]}m 必须等于井总深 {profile.TotalDepthM}m");
        }

        if (seats.Count > _o.CasingSizes.Count)
        {
            throw new ArgumentException(
                $"方案有 {seats.Count} 层套管, 超过尺寸目录规格数 {_o.CasingSizes.Count}; 请扩充目录或减少候选界面");
        }

        var sections = new List<SectionDesign>(seats.Count);
        var violations = new List<ConstraintViolation>();

        var minWindowMargin = double.PositiveInfinity;
        var maxDifferential = 0.0;
        var minKickMargin = double.PositiveInfinity;

        for (var i = 0; i < seats.Count; i++)
        {
            var top = i == 0 ? 0.0 : seats[i - 1];
            var bottom = seats[i];

            var section = _sections.EvaluateSection(profile, i, top, bottom);

            IReadOnlyList<KickScenario> kicks = Array.Empty<KickScenario>();
            KickScenario? worstKick = null;
            if (i >= 1)
            {
                // 第 i 段的顶部就是第 i 层套管(序号 i)的鞋, 该鞋负责封隔这一段。
                kicks = _sections.EvaluateKickScenarios(profile, top, section);
                worstKick = kicks.MinBy(k => k.SafetyMarginMpa);
                if (worstKick is not null)
                {
                    minKickMargin = Math.Min(minKickMargin, worstKick.SafetyMarginMpa);
                }
            }

            section = section with { KickScenarios = kicks, WorstKick = worstKick };
            sections.Add(section);

            minWindowMargin = Math.Min(minWindowMargin, section.WindowMarginEmw);
            maxDifferential = Math.Max(maxDifferential, section.MaxDifferentialPressureMpa);

            if (!section.WindowConstraintPassed)
            {
                var binding = section.Pieces
                    .Select(p => new { p, Margin = p.FractureEmw - (section.PlannedMudEmw + _o.SurgeMarginEmw) })
                    .MinBy(x => x.Margin)!.p;
                violations.Add(new ConstraintViolation(
                    Code: "MudWindowFracture",
                    Severity: "blocking",
                    DepthM: binding.BottomDepthM,
                    LayerName: binding.LayerName,
                    Message: string.Create(CultureInfo.InvariantCulture,
                        $"井段 {top:F0}-{bottom:F0}m 泥浆密度 {section.PlannedMudEmw:F2}(含抽吸余量) 加激动余量 {_o.SurgeMarginEmw:F2} 后为 {section.PlannedMudEmw + _o.SurgeMarginEmw:F2} g/cm3, " +
                        $"超过“{binding.LayerName}”破裂当量密度 {binding.FractureEmw:F2}, 窗口余量 {section.WindowMarginEmw:+0.000;-0.000} g/cm3, 存在压裂地层风险"),
                    ActualValue: section.PlannedMudEmw + _o.SurgeMarginEmw,
                    LimitValue: binding.FractureEmw,
                    Unit: "g/cm3"));
            }

            if (!section.DifferentialConstraintPassed)
            {
                violations.Add(new ConstraintViolation(
                    Code: "DifferentialSticking",
                    Severity: "blocking",
                    DepthM: section.DifferentialAtDepthM,
                    LayerName: section.DifferentialLayerName,
                    Message: string.Create(CultureInfo.InvariantCulture,
                        $"井段 {top:F0}-{bottom:F0}m 在 {section.DifferentialAtDepthM:F0}m“{section.DifferentialLayerName}”处裸眼压差 " +
                        $"{section.MaxDifferentialPressureMpa:F2}MPa 超过允许值 {_o.MaxDifferentialPressureMpa:F1}MPa, 压差过大易粘卡钻具, 需在该压力体系之间加套管封隔"),
                    ActualValue: section.MaxDifferentialPressureMpa,
                    LimitValue: _o.MaxDifferentialPressureMpa,
                    Unit: "MPa"));
            }

            if (worstKick is { Passed: false })
            {
                violations.Add(new ConstraintViolation(
                    Code: "KickContainment",
                    Severity: "blocking",
                    DepthM: worstKick.KickDepthM,
                    LayerName: worstKick.KickLayerName,
                    Message: string.Create(CultureInfo.InvariantCulture,
                        $"套管鞋 {worstKick.ShoeDepthM:F0}m(破裂当量 {worstKick.ConservativeFractureEmwAtShoe:F2})对 {worstKick.KickDepthM:F0}m“{worstKick.KickLayerName}”" +
                        $"溢流的关井承压余量仅 {worstKick.SafetyMarginMpa:F2}MPa(鞋处破裂压力 {worstKick.ShoeFracturePressureMpa:F1}MPa, 计算鞋压 {worstKick.TransmittedShoePressureMpa:F1}MPa, " +
                        $"含 {_o.KickSafetyMarginMpa:F1}MPa 余量), 上一层套管必须下得更深或在其间增加套管层"),
                    ActualValue: worstKick.SafetyMarginMpa,
                    LimitValue: 0.0,
                    Unit: "MPa"));
            }
        }

        var strings = seats.Select((depth, i) =>
        {
            var size = _o.CasingSizes[i];
            var cost = size.CostPerMeterYuan * depth + size.FixedCostYuan;
            return new CasingString(Ordinal: i + 1, Size: size, ShoeDepthM: depth, LengthM: depth, StringCostYuan: cost);
        }).ToList();

        var totalCost = strings.Sum(s => s.StringCostYuan);
        var hardFeasible = violations.All(v => v.Severity != "blocking");
        var meetsTargets = hardFeasible
                           && minWindowMargin >= _o.TargetWindowMarginEmw - _o.Tolerance
                           && minKickMargin >= _o.TargetKickMarginMpa - _o.Tolerance;

        return new CasingProgram(
            Strategy: strategy,
            SeatDepthsM: seats,
            Strings: strings,
            Sections: sections,
            TotalCostYuan: totalCost,
            MinWindowMarginEmw: minWindowMargin,
            MaxDifferentialPressureMpa: maxDifferential,
            MinKickMarginMpa: minKickMargin,
            HardFeasible: hardFeasible,
            MeetsTargetMargins: meetsTargets,
            Violations: violations);
    }
}
