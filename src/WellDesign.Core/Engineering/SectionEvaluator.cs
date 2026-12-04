using WellDesign.Core.Domain;

namespace WellDesign.Core.Engineering;

/// <summary>
/// 单井段工程校核。所有公式口径见 PressureMath 与 DesignOptions 注释。
/// 一个井段 (top, bottom) 会与压力剖面的层段切片, 约束按切片逐段计算:
/// 1. 泥浆窗口: 设计密度 rho = 段内最高孔隙当量密度 + 起钻抽吸余量;
///    要求 rho + 下钻激动余量 &lt;= 段内最弱破裂当量密度。
/// 2. 压差粘卡: 任意深度 D 的裸眼压差 dP = (rho - PoreEmw) * g * D / 1000,
///    梯度在层段内恒定, 故最大值出现在切片底端(地质界面)。
/// 3. 溢流关井: 段内每个层段底端都作为一个可能溢流点, 做鞋处承压校核, 取最不利场景。
/// </summary>
public sealed class SectionEvaluator
{
    private readonly DesignOptions _o;

    public SectionEvaluator(DesignOptions options)
    {
        _o = options ?? throw new ArgumentNullException(nameof(options));
    }

    public IReadOnlyList<SegmentPiece> Slice(PressureProfile profile, double topDepthM, double bottomDepthM)
    {
        if (bottomDepthM <= topDepthM + _o.Tolerance)
        {
            throw new ArgumentException($"井段深度区间无效: ({topDepthM}, {bottomDepthM})");
        }

        var pieces = new List<SegmentPiece>();
        foreach (var s in profile.Segments)
        {
            var lo = Math.Max(topDepthM, s.TopDepthM);
            var hi = Math.Min(bottomDepthM, s.BottomDepthM);
            if (hi > lo + _o.Tolerance)
            {
                pieces.Add(new SegmentPiece(
                    lo, hi, s.PorePressureEmw, s.FracturePressureEmw, s.Name));
            }
        }

        if (pieces.Count == 0)
        {
            throw new InvalidOperationException(
                $"井段 ({topDepthM}m, {bottomDepthM}m) 与压力剖面“{profile.WellName}”没有交集");
        }

        return pieces;
    }

    /// <summary>计算一个井段的泥浆密度、窗口余量与最大压差(不含关井校核)。</summary>
    public SectionDesign EvaluateSection(PressureProfile profile, int index, double topDepthM, double bottomDepthM)
    {
        var pieces = Slice(profile, topDepthM, bottomDepthM);

        var poreMax = pieces.Max(p => p.PoreEmw);
        var plannedMud = poreMax + _o.SwabMarginEmw;

        // 窗口余量: 最弱破裂梯度减去(设计密度 + 激动当量增量)。
        var windowMargin = double.PositiveInfinity;
        foreach (var p in pieces)
        {
            var margin = p.FractureEmw - (plannedMud + _o.SurgeMarginEmw);
            if (margin < windowMargin)
            {
                windowMargin = margin;
            }
        }

        // 压差最大值在各切片底端取得。
        var maxDp = 0.0;
        var dpDepth = bottomDepthM;
        var dpLayer = pieces[^1].LayerName;
        foreach (var p in pieces)
        {
            var dp = PressureMath.HydrostaticMpa(plannedMud - p.PoreEmw, p.BottomDepthM, _o.Gravity);
            if (dp > maxDp)
            {
                maxDp = dp;
                dpDepth = p.BottomDepthM;
                dpLayer = p.LayerName;
            }
        }

        return new SectionDesign(
            Index: index,
            TopDepthM: topDepthM,
            BottomDepthM: bottomDepthM,
            Pieces: pieces,
            PoreMaxEmw: poreMax,
            PlannedMudEmw: plannedMud,
            FractureMinEmw: pieces.Min(p => p.FractureEmw),
            WindowMarginEmw: windowMargin,
            WindowConstraintPassed: windowMargin >= -_o.Tolerance,
            MaxDifferentialPressureMpa: maxDp,
            DifferentialAtDepthM: dpDepth,
            DifferentialLayerName: dpLayer,
            DifferentialConstraintPassed: maxDp <= _o.MaxDifferentialPressureMpa + _o.Tolerance,
            KickScenarios: Array.Empty<KickScenario>(),
            WorstKick: null);
    }

    /// <summary>
    /// 关井承压校核。鞋深 shoeDepthM 是本井段顶部的上一层套管鞋;
    /// 对段内每个切片底端(可能的溢流层位)计算鞋处压力余量, 返回全部场景。
    /// </summary>
    public IReadOnlyList<KickScenario> EvaluateKickScenarios(PressureProfile profile, double shoeDepthM, SectionDesign section)
    {
        if (shoeDepthM <= _o.Tolerance)
        {
            return Array.Empty<KickScenario>();
        }

        // 套管鞋恰好落在地质界面上时, 上下相邻层段的破裂梯度都要考虑, 取最弱值(保守)。
        var touching = profile.TouchingSegments(shoeDepthM, _o.Tolerance).ToList();
        if (touching.Count == 0)
        {
            throw new InvalidOperationException($"套管鞋深度 {shoeDepthM}m 不在压力剖面覆盖范围内");
        }

        var conservativeFracEmw = touching.Min(s => s.FracturePressureEmw);
        var shoeFracturePressure = PressureMath.HydrostaticMpa(conservativeFracEmw, shoeDepthM, _o.Gravity);

        var scenarios = new List<KickScenario>();
        foreach (var p in section.Pieces)
        {
            var kickDepth = p.BottomDepthM;
            var poreAtKick = PressureMath.HydrostaticMpa(p.PoreEmw, kickDepth, _o.Gravity);

            // 鞋到溢流点之间按本段设计泥浆柱计压(简化 U 型管平衡)。
            var mudColumnBetween = PressureMath.HydrostaticMpa(
                section.PlannedMudEmw, kickDepth - shoeDepthM, _o.Gravity);
            var transmittedToShoe = poreAtKick - mudColumnBetween;

            var margin = shoeFracturePressure - transmittedToShoe - _o.KickSafetyMarginMpa;
            scenarios.Add(new KickScenario(
                ShoeDepthM: shoeDepthM,
                KickDepthM: kickDepth,
                KickLayerName: p.LayerName,
                MudEmw: section.PlannedMudEmw,
                PorePressureAtKickMpa: poreAtKick,
                TransmittedShoePressureMpa: transmittedToShoe,
                ConservativeFractureEmwAtShoe: conservativeFracEmw,
                ShoeFracturePressureMpa: shoeFracturePressure,
                SafetyMarginMpa: margin,
                Passed: margin >= -_o.Tolerance));
        }

        return scenarios;
    }
}
