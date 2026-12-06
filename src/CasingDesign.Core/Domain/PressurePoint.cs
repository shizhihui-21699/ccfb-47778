namespace CasingDesign.Core.Domain;

/// <summary>
/// 某一深度处的三个压力剖面控制点，全部以当量泥浆密度 g/cm³ 表达。
/// 坍塌压力为可选项——邻井资料未提供时不参与校核。
/// </summary>
/// <param name="DepthM">深度（米，垂直井深）</param>
/// <param name="PoreDensity">孔隙压力当量密度 g/cm³</param>
/// <param name="FractureDensity">破裂压力当量密度 g/cm³</param>
/// <param name="CollapseDensity">坍塌压力当量密度 g/cm³（可选）</param>
public sealed record PressurePoint(
    double DepthM,
    double PoreDensity,
    double FractureDensity,
    double? CollapseDensity = null);
