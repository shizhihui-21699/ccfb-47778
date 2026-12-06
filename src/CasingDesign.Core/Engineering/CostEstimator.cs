using CasingDesign.Core.Domain;

namespace CasingDesign.Core.Engineering;

/// <summary>
/// 方案成本估算。真实项目成本与钢级、扣型、地区定额相关，
/// 这里采用可配置的单位长度综合单价（套管材料+下入作业，万元/米），
/// 另给一个仅与层数相关的辅助费（固井、动员、井口装置等），
/// 用于在两个可行方案之间做相对比较，而非报价。
/// </summary>
public sealed class CostEstimator
{
    /// <summary>各层（由外到内序号）综合单价 万元/米；越外层管径越大、单价越高。</summary>
    private static readonly double[] UnitPriceWanPerM = [3.2, 2.4, 1.7, 1.2, 0.9, 0.7];

    /// <summary>每多一层套管的辅助费用（万元）：固井、井口装置、作业动员等。</summary>
    public double PerStringAuxiliaryWan { get; init; } = 120.0;

    public CostReport Estimate(CasingDesignResult design)
    {
        if (!design.Feasible)
            return new CostReport(0, 0, Array.Empty<double>(), "方案不可行，未估算成本");

        var perString = new List<double>();
        var prevShoe = 0.0;
        for (var i = 0; i < design.Strings.Count; i++)
        {
            var s = design.Strings[i];
            var length = s.SettingDepthM - prevShoe; // 尾管按全段长度保守计列
            var price = UnitPriceWanPerM[Math.Min(i, UnitPriceWanPerM.Length - 1)];
            perString.Add(Math.Round(length * price, 1));
            prevShoe = s.SettingDepthM;
        }

        var casingCost = perString.Sum();
        var total = casingCost + design.StringCount * PerStringAuxiliaryWan;
        return new CostReport(
            Math.Round(total, 1),
            Math.Round(casingCost, 1),
            perString,
            $"套管材料及下入 {casingCost:F1} 万元 + {design.StringCount} 层辅助费 {design.StringCount * PerStringAuxiliaryWan:F1} 万元");
    }
}

/// <summary>成本估算结果（金额单位：万元）。</summary>
public sealed record CostReport(
    double TotalWan,
    double CasingCostWan,
    IReadOnlyList<double> PerStringWan,
    string Breakdown);
