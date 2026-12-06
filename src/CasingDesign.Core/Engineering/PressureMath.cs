namespace CasingDesign.Core.Engineering;

/// <summary>压力单位换算辅助：压差（当量密度差 g/cm³ × 垂深 m）⇄ MPa。</summary>
public static class PressureMath
{
    /// <summary>由当量密度差（g/cm³）与垂深（m）计算液柱压差 MPa：Δp = 0.00981·Δρ·D。</summary>
    public static double DifferentialPressureMPa(double densityDiffGcc, double depthM, double gravity = 9.81)
        => 0.001 * gravity * densityDiffGcc * depthM;

    /// <summary>给定孔隙压力与破裂压力，返回同时满足防喷（含抽吸）与防漏（含激动）的泥浆密度窗口。</summary>
    public static (double Min, double Max) MudWindow(double poreGcc, double fractureGcc, double swabMargin, double surgeMargin)
        => (poreGcc + swabMargin, fractureGcc - surgeMargin);
}
