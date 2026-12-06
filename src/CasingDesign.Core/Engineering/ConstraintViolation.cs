namespace CasingDesign.Core.Engineering;

/// <summary>约束类型，与工程师口头描述的五个难点一一对应。</summary>
public enum ConstraintKind
{
    /// <summary>泥浆密度压不住孔隙压力（未考虑抽吸即已欠平衡）。</summary>
    PoreKick,

    /// <summary>计入抽吸余量后仍压不住孔隙压力，起钻抽汲会诱发溢流。</summary>
    SwabKick,

    /// <summary>计入激动余量后超过破裂密度，下钻激动会压裂地层、发生井漏。</summary>
    FractureSurge,

    /// <summary>裸眼压差超过允许值，存在压差卡钻（粘卡）风险。</summary>
    DifferentialSticking,

    /// <summary>泥浆密度低于坍塌压力加余量，井壁失稳。</summary>
    Collapse,

    /// <summary>溢流关井后套管鞋处承压不足，需要把上一层套管下得更深。</summary>
    KickAtShoe,
}

/// <summary>
/// 一次约束违反的完整明细：在哪个深度、用什么泥浆密度、违反了哪条约束、
/// 实际值与限制值各是多少（均以当量密度 g/cm³ 表达，压差类另给 MPa）。
/// </summary>
public sealed record ConstraintViolation(
    ConstraintKind Kind,
    double DepthM,
    double? ShoeDepthM,
    double MudWeightGcc,
    double ActualGcc,
    double LimitGcc,
    double? ActualMPa,
    double? LimitMPa,
    string Message)
{
    public static ConstraintViolation Pore(double depth, double mw, double pore) =>
        new(ConstraintKind.PoreKick, depth, null, mw, pore, mw, null, null,
            $"深度 {depth:F0}m：泥浆密度 {mw:F3} 低于孔隙压力 {pore:F3} g/cm³，欠平衡");

    public static ConstraintViolation Swab(double depth, double mw, double required) =>
        new(ConstraintKind.SwabKick, depth, null, mw, mw, required, null, null,
            $"深度 {depth:F0}m：计入抽吸余量后泥浆密度 {mw:F3} 低于要求 {required:F3} g/cm³，起钻可能溢流");

    public static ConstraintViolation Surge(double depth, double mw, double fracture) =>
        new(ConstraintKind.FractureSurge, depth, null, mw, mw, fracture, null, null,
            $"深度 {depth:F0}m：计入激动余量后当量密度 {mw:F3} 超过破裂密度 {fracture:F3} g/cm³，可能压裂井漏");

    public static ConstraintViolation Sticking(double depth, double mw, double pore, double actualMPa, double limitMPa) =>
        new(ConstraintKind.DifferentialSticking, depth, null, mw, mw - pore, mw - pore, actualMPa, limitMPa,
            $"深度 {depth:F0}m：裸眼压差 {actualMPa:F1} MPa 超过允许值 {limitMPa:F1} MPa，存在粘卡风险");

    public static ConstraintViolation Collapse(double depth, double mw, double required) =>
        new(ConstraintKind.Collapse, depth, null, mw, mw, required, null, null,
            $"深度 {depth:F0}m：泥浆密度 {mw:F3} 低于防坍塌要求 {required:F3} g/cm³");

    public static ConstraintViolation KickAtShoe(double shoeDepth, double wellDepth, double mw, double actual, double fracture) =>
        new(ConstraintKind.KickAtShoe, wellDepth, shoeDepth, mw, actual, fracture, null, null,
            $"鞋深 {shoeDepth:F0}m：钻至 {wellDepth:F0}m 发生溢流关井时，鞋部承压当量 {actual:F3} 超过破裂密度 {fracture:F3} g/cm³，上一层套管需加深");
}
