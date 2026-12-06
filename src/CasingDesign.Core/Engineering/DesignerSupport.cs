using CasingDesign.Core.Domain;

namespace CasingDesign.Core.Engineering;

/// <summary>两条设计路线共用的扫描与泥浆窗口辅助方法。</summary>
internal static class DesignerSupport
{
    /// <summary>
    /// 求整段裸眼 [from, to] 上同时满足防喷（含抽吸）与防漏（含激动）的可行恒定泥浆密度。
    /// 取窗口下界（ρ_p,max + 抽吸余量）——密度最低则压差最小，对防粘卡与鞋部承压都最有利；
    /// 同时再取整段坍塌要求的下界。窗口反转（下界 &gt; 上界）时返回 null。
    /// </summary>
    public static double? FeasibleMudWeight(
        WellboreValidator validator, PressureProfile profile,
        DesignConstraints c, double from, double to)
    {
        var steps = Math.Max(1, (int)Math.Ceiling((to - from) / c.ScanStepM));
        double lower = double.NegativeInfinity, upper = double.PositiveInfinity;

        for (var i = 0; i <= steps; i++)
        {
            var d = Math.Min(to, from + i * c.ScanStepM);
            var (min, max) = validator.MudWindowAt(profile, d);
            lower = Math.Max(lower, min);
            upper = Math.Min(upper, max);

            var col = profile.CollapseAt(d);
            if (col is { } cv)
                lower = Math.Max(lower, cv + c.CollapseMargin);
        }

        return lower <= upper ? lower : null;
    }

    /// <summary>按固定步长枚举 [from, to] 上的扫描深度（含两端）。</summary>
    public static IEnumerable<double> ScanDepths(double from, double to, double step)
    {
        var steps = Math.Max(1, (int)Math.Ceiling((to - from) / step));
        for (var i = 0; i <= steps; i++)
            yield return Math.Round(Math.Min(to, from + i * step), 3);
    }

    /// <summary>给一组从外到内的 (鞋深, 泥浆密度) 区段配上标准尺寸与层名，组装套管程序。</summary>
    public static List<CasingString> BuildStrings(IReadOnlyList<(double ShoeDepth, double MudWeight)> sections)
    {
        var total = sections.Count;
        var result = new List<CasingString>(total);
        for (var i = 0; i < total; i++)
        {
            var (shoe, mudWeight) = sections[i];
            var size = CasingSizeCatalog.Get(i);
            result.Add(new CasingString(
                CasingSizeCatalog.NameFor(i, total),
                shoe, mudWeight, size.CasingOdIn, size.HoleDiameterIn,
                IsLiner: i == total - 1 && total > 2));
        }
        return result;
    }
}
