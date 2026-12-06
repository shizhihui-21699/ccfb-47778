namespace CasingDesign.Core.Domain;

/// <summary>
/// 井身结构设计的全部工程约束参数，均带行业常用默认值，可被调用方覆盖。
/// 密度类余量单位均为 g/cm³。
/// </summary>
public sealed record DesignConstraints
{
    /// <summary>起钻抽吸余量：泥浆密度必须高于孔隙压力该数值，防止抽汲诱发溢流。默认 0.05 g/cm³。</summary>
    public double SwabMargin { get; init; } = 0.05;

    /// <summary>下钻激动余量：泥浆密度加该值后仍不得超过破裂密度，防止压力激动压裂地层。默认 0.05 g/cm³。</summary>
    public double SurgeMargin { get; init; } = 0.05;

    /// <summary>防坍塌余量（仅有坍塌压力资料时生效）。默认 0.02 g/cm³。</summary>
    public double CollapseMargin { get; init; } = 0.02;

    /// <summary>裸眼段最大允许压差 MPa，超过则粘卡风险不可接受。默认 15 MPa。</summary>
    public double MaxDifferentialPressureMPa { get; init; } = 15.0;

    /// <summary>最小裸眼段长度（米），短于该值不下入一层套管，避免层次浪费。默认 50 m。</summary>
    public double MinSectionLengthM { get; init; } = 50.0;

    /// <summary>鞋深扫描步长（米），越小越精细、计算量越大。默认 10 m。</summary>
    public double ScanStepM { get; init; } = 10.0;

    /// <summary>导管默认下深（米）。默认 50 m。</summary>
    public double DefaultConductorDepthM { get; init; } = 50.0;

    /// <summary>表层套管默认下深（米），自上而下设计时作为第一层的扫描上限。默认 300 m。</summary>
    public double DefaultSurfaceDepthM { get; init; } = 300.0;

    /// <summary>重力加速度 m/s²，压差 MPa 换算用。</summary>
    public double Gravity { get; init; } = 9.81;

    /// <summary>两路线鞋深差异超过该阈值（米）即列入分歧清单。默认 20 m。</summary>
    public double DiscrepancyToleranceM { get; init; } = 20.0;
}
