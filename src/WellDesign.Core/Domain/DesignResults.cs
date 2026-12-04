namespace WellDesign.Core.Domain;

/// <summary>一个裸眼设计段与地质层段的交集切片(约束按切片逐段校核)。</summary>
public sealed record SegmentPiece(
    double TopDepthM,
    double BottomDepthM,
    double PoreEmw,
    double FractureEmw,
    string LayerName);

/// <summary>
/// 溢流关井承压校核的一个场景: 假设在 KickDepthM 处的层位发生溢流,
/// 关井后压力经鞋深 ShoeDepthM 的上一层套管鞋传递, 校核鞋处地层破裂压力能否包住。
/// 简化 U 型管口径: P_shoe = P_pore(kick) - rho_mud * g * (kick - shoe);
/// 再扣除附加安全余量后与鞋处保守破裂压力比较。
/// </summary>
public sealed record KickScenario(
    double ShoeDepthM,
    double KickDepthM,
    string KickLayerName,
    double MudEmw,
    double PorePressureAtKickMpa,
    double TransmittedShoePressureMpa,
    double ConservativeFractureEmwAtShoe,
    double ShoeFracturePressureMpa,
    double SafetyMarginMpa,
    bool Passed);

/// <summary>
/// 一个井段(相邻两个套管鞋之间, 首段从地表到第一层鞋)的泥浆与约束校核结果。
/// 泥浆密度按“本段最高孔隙当量密度 + 起钻抽吸余量”取设计下限(也是最省、压差最小的选择)。
/// </summary>
public sealed record SectionDesign(
    int Index,
    double TopDepthM,
    double BottomDepthM,
    IReadOnlyList<SegmentPiece> Pieces,
    double PoreMaxEmw,
    double PlannedMudEmw,
    double FractureMinEmw,
    double WindowMarginEmw,
    bool WindowConstraintPassed,
    double MaxDifferentialPressureMpa,
    double DifferentialAtDepthM,
    string DifferentialLayerName,
    bool DifferentialConstraintPassed,
    IReadOnlyList<KickScenario> KickScenarios,
    KickScenario? WorstKick)
{
    /// <summary>本段泥浆密度对应的静液柱压力在段底处的值(MPa)。</summary>
    public double MudHydrostaticAtBottomMpa =>
        Engineering.PressureMath.HydrostaticMpa(PlannedMudEmw, BottomDepthM);
}

/// <summary>一层套管: 序号、尺寸规格、鞋深与该串成本。</summary>
public sealed record CasingString(
    int Ordinal,
    CasingSizeSpec Size,
    double ShoeDepthM,
    double LengthM,
    double StringCostYuan)
{
    public double CostWanYuan => StringCostYuan / 10_000.0;
}

/// <summary>一条约束违约(或告警)记录。</summary>
public sealed record ConstraintViolation(
    string Code,
    string Severity,
    double DepthM,
    string LayerName,
    string Message,
    double ActualValue,
    double LimitValue,
    string Unit);

/// <summary>一套完整套管方案: 鞋深序列(升序, 首层导管、末层到总深)与逐段校核。</summary>
public sealed record CasingProgram(
    string Strategy,
    IReadOnlyList<double> SeatDepthsM,
    IReadOnlyList<CasingString> Strings,
    IReadOnlyList<SectionDesign> Sections,
    double TotalCostYuan,
    double MinWindowMarginEmw,
    double MaxDifferentialPressureMpa,
    double MinKickMarginMpa,
    bool HardFeasible,
    bool MeetsTargetMargins,
    IReadOnlyList<ConstraintViolation> Violations)
{
    public int StringCount => SeatDepthsM.Count;

    public double TotalCostWanYuan => TotalCostYuan / 10_000.0;

    public CasingProgram WithStrategy(string strategy) => this with { Strategy = strategy };
}

/// <summary>自下而上与自上而下两套方案在同一序号套管上的鞋深分歧。</summary>
public sealed record SeatDifference(
    int Ordinal,
    string Kind,
    double? BottomUpDepthM,
    double? TopDownDepthM,
    double DeltaM,
    string Reason);

/// <summary>设计工具的完整输出: 两个方向的方案、成本最优、余量推荐、可行方案前沿与分歧说明。</summary>
public sealed record CasingDesignResult(
    PressureProfile Profile,
    DesignOptions Options,
    CasingProgram BottomUp,
    CasingProgram TopDown,
    CasingProgram CostOptimal,
    CasingProgram Recommended,
    IReadOnlyList<CasingProgram> FeasiblePrograms,
    IReadOnlyList<SeatDifference> Differences,
    string ReconciliationNote);
