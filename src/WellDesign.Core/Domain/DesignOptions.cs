namespace WellDesign.Core.Domain;

/// <summary>套管尺寸规格与成本参数。成本模型: 单根套管串成本 = 每米单价 * 鞋深 + 单串固定费用(附件/固井/井口)。</summary>
/// <param name="Name">规格名称(含外径与常用代号)。</param>
/// <param name="OuterDiameterMm">外径(mm)。</param>
/// <param name="CostPerMeterYuan">每米套管综合成本(元/m, 含管材与下井作业摊销)。</param>
/// <param name="FixedCostYuan">每下一层套管的固定费用(元, 套管附件、固井、井口装置等)。</param>
public sealed record CasingSizeSpec(
    string Name,
    double OuterDiameterMm,
    double CostPerMeterYuan,
    double FixedCostYuan);

/// <summary>
/// 设计参数与安全余量口径。默认值取自钻井设计常用经验区间,
/// 并在内置的“邻井 A-1”演示剖面上标定, 使各条约束都真实参与方案抉择。
/// </summary>
public sealed class DesignOptions
{
    /// <summary>重力加速度(m/s2), 压力换算用。</summary>
    public double Gravity { get; init; } = Engineering.PressureMath.DefaultGravity;

    /// <summary>起钻抽汲余量(当量密度 g/cm3): 静泥浆密度至少为 最高孔隙当量密度 + 该值。</summary>
    public double SwabMarginEmw { get; init; } = 0.08;

    /// <summary>下钻激动余量(当量密度 g/cm3): 泥浆密度 + 该值不得超过最弱地层破裂当量密度。</summary>
    public double SurgeMarginEmw { get; init; } = 0.10;

    /// <summary>裸眼段允许的最大压差(MPa): 泥浆静液柱压力减孔隙压力, 超过则粘卡风险不可接受。</summary>
    public double MaxDifferentialPressureMpa { get; init; } = 12.0;

    /// <summary>溢流关井校核的附加安全余量(MPa): 套管鞋处破裂压力需高出计算鞋压该值。</summary>
    public double KickSafetyMarginMpa { get; init; } = 0.5;

    /// <summary>推荐方案要求的最小泥浆窗口余量(g/cm3), 低于此值视为“卡着下限”的薄余量方案。</summary>
    public double TargetWindowMarginEmw { get; init; } = 0.05;

    /// <summary>推荐方案要求的最小关井承压余量(MPa)。</summary>
    public double TargetKickMarginMpa { get; init; } = 0.8;

    /// <summary>导管(第一层套管)鞋深的允许区间(m), 取区间内最浅的地质界面。</summary>
    public double ConductorMinDepthM { get; init; } = 30.0;
    public double ConductorMaxDepthM { get; init; } = 500.0;

    /// <summary>最多套管层数(受尺寸目录限制)。</summary>
    public int MaxCasingStrings { get; init; } = 6;

    /// <summary>数值比较容差。</summary>
    public double Tolerance { get; init; } = 1e-9;

    /// <summary>套管尺寸目录, 按从大到小、从浅到深的下入顺序使用。</summary>
    public IReadOnlyList<CasingSizeSpec> CasingSizes { get; init; } = CasingCatalog.Default;

    public static DesignOptions Default { get; } = new();
}

/// <summary>国内陆相深井常见的六层套管尺寸与成本量级(演示用标定数据, 非真实报价)。</summary>
public static class CasingCatalog
{
    public static IReadOnlyList<CasingSizeSpec> Default { get; } = new List<CasingSizeSpec>
    {
        new("导管 508.0mm (20\")",        508.0, 2200, 150_000),
        new("表层套管 339.7mm (13-3/8\")", 339.7, 1600, 110_000),
        new("技术套管 244.5mm (9-5/8\")",  244.5, 1250,  90_000),
        new("技术套管 193.7mm (7-5/8\")",  193.7, 1000,  80_000),
        new("生产套管 177.8mm (7\")",      177.8,  880,  75_000),
        new("生产尾管 139.7mm (5-1/2\")",  139.7,  700,  60_000),
    };
}
