using CasingDesign.Core.Domain;

namespace CasingDesign.Core.Tests;

/// <summary>测试用压力剖面构造工厂。</summary>
internal static class TestProfiles
{
    /// <summary>
    /// 典型高压过渡带剖面（3500 m）：孔隙压力从 1.05 阶梯抬升至 1.75，
    /// 破裂窗口同步收窄，深部窗口接近 0.2 g/cm³，能触发关井鞋部承压约束。
    /// </summary>
    public static PressureProfile HighPressureTransition() => new(new[]
    {
        new PressurePoint(0,     1.02, 1.85),
        new PressurePoint(300,   1.05, 1.80),
        new PressurePoint(1000,  1.10, 1.75),
        new PressurePoint(2000,  1.30, 1.85),
        new PressurePoint(2500,  1.55, 1.95),
        new PressurePoint(3000,  1.75, 2.00),
        new PressurePoint(3500,  1.75, 1.95),
    });

    /// <summary>温和剖面：全井窗口宽裕，一套技术套管即可到 TD。</summary>
    public static PressureProfile Gentle() => new(new[]
    {
        new PressurePoint(0,    1.02, 1.90),
        new PressurePoint(500,  1.05, 1.88),
        new PressurePoint(1500, 1.12, 1.85),
        new PressurePoint(2500, 1.20, 1.85),
    });

    /// <summary>带坍塌压力的剖面。</summary>
    public static PressureProfile WithCollapse() => new(new[]
    {
        new PressurePoint(0,    1.02, 1.85, 1.00),
        new PressurePoint(1000, 1.10, 1.80, 1.25),
        new PressurePoint(2000, 1.25, 1.85, 1.45),
        new PressurePoint(3000, 1.40, 1.90, 1.50),
    });

    /// <summary>非法剖面：破裂低于孔隙，无可行窗口。</summary>
    public static PressurePoint[] InvertedWindow() =>
    [
        new(0, 1.20, 1.10),
        new(1000, 1.30, 1.20),
    ];
}
