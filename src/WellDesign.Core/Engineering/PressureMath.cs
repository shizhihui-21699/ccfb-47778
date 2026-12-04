namespace WellDesign.Core.Engineering;

/// <summary>
/// 压力换算的统一口径。全工程使用公制:
/// 深度 D 单位 m; 压力当量密度 rho 单位 g/cm^3(即 EMW); 压力 P 单位 MPa。
/// 静液柱压力: P(MPa) = rho(g/cm3) * g(m/s2) * D(m) / 1000。
/// 取 g = 9.81 时系数为 0.00981, 与钻井行业常用的 0.00981 一致。
/// </summary>
public static class PressureMath
{
    public const double DefaultGravity = 9.81;

    /// <summary>当量密度在指定深度处的静液柱压力(MPa)。</summary>
    public static double HydrostaticMpa(double equivalentDensityGcm3, double depthM, double gravity = DefaultGravity)
        => equivalentDensityGcm3 * gravity * depthM / 1000.0;

    /// <summary>由压力(MPa)和深度(m)反算当量密度(g/cm3)。</summary>
    public static double EquivalentDensityGcm3(double pressureMpa, double depthM, double gravity = DefaultGravity)
        => pressureMpa * 1000.0 / (gravity * depthM);

    public static bool NearlyEqual(double a, double b, double tolerance = 1e-9)
        => Math.Abs(a - b) <= tolerance;

    public static double Round2(double value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
